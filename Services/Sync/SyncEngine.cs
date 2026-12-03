using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>What one run did; <see cref="Error"/> is the sentence for the status indicator when it stopped early.</summary>
public sealed record SyncRunResult(int Pushed, int Pulled, int Conflicts, string? Error = null, string? ErrorCode = null)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// The sync engine (design OLY-19 §6.4, §11): one run is <c>hello</c> → push until the outbox holds only blocked or
/// retrying changes → pull until the server has nothing newer. It runs on the thread pool, reads only its
/// <see cref="SyncContext"/> and writes only through the applier and the packer. Errors end the run and come back in the
/// result; they never reach the UI as exceptions (§11.1).
/// </summary>
public static class SyncEngine
{
    /// <summary>Changes per pull page (§6.3).</summary>
    public const int PullLimit = 500;

    /// <summary>Push rounds per run before the engine stops and leaves the rest for the next run.</summary>
    private const int MaxPushRounds = 100;

    // SyncState keys (§4.3).
    public const string DeviceUidKey = "DeviceUid";
    public const string LastPulledSeqKey = "LastPulledSeq";
    public const string ClockOffsetKey = "ClockOffsetMs";
    public const string LastRunKey = "LastRun";
    public const string LastErrorKey = "LastError";
    public const string PendingBatchKey = "PendingBatch";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Signs this installation in (Admin › Multi-user sync, 3b; the harness): keeps the refresh token in the context.</summary>
    public static async Task SignInAsync(SyncContext context, string username, string password, string deviceName, CancellationToken cancel)
    {
        var client = new SyncClient(context);
        await client.SignInAsync(username, password, deviceName, cancel).ConfigureAwait(false);
        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        SyncStore.SetState(transaction, DeviceUidKey, client.DeviceUid);
        transaction.Commit();
    }

    /// <summary>One run. Cancellation ends it between transactions: each batch is one transaction, so nothing is left half done.</summary>
    public static async Task<SyncRunResult> RunAsync(SyncContext context, CancellationToken cancel = default)
    {
        var client = new SyncClient(context);
        var applier = new SyncApplier(context);
        var pushed = 0;
        var conflicts = 0;
        try
        {
            if (DemonstrationDataPresent(context))
                return Stop(context, "demo_data", "Remove the demonstration data first: it must never reach the sync service.");

            var hello = await client.HelloAsync(cancel).ConfigureAwait(false);
            if (IsBelow(context.AppVersion, hello.MinimumAppVersion))
                return Stop(context, "upgrade_required", $"Update Olympus to {hello.MinimumAppVersion} or later to sync; work on this computer goes on.");
            var offset = hello.ServerTime - context.Time.GetUtcNow();
            SetState(context, ClockOffsetKey, ((long)offset.TotalMilliseconds).ToString(CultureInfo.InvariantCulture));

            (pushed, conflicts) = await PushAllAsync(context, client, applier, offset, cancel).ConfigureAwait(false);
            // A scope reset runs only for a client account on this installation, whatever the flag says (§6.5): a physicist
            // installation holds everything and never removes records for it.
            if (hello.ScopeResetRequired && context.LocalAccessLevel == AccessLevels.Client)
                await ScopeResetAsync(context, client, applier, hello.UserUid, cancel).ConfigureAwait(false);
            else
                await PullAllAsync(context, client, applier, cancel).ConfigureAwait(false);

            SetState(context, LastRunKey, context.Time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
            SetState(context, LastErrorKey, null);
            return new SyncRunResult(pushed, applier.Applied, conflicts);
        }
        catch (SyncRefusedException e)
        {
            return Stop(context, e.Code, e.Message, pushed, applier.Applied, conflicts);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            // Every other failure ends the run with a status, never as a UI or crash error (§11.1); the next run starts over.
            context.Log.Warn("Sync run stopped", e);
            var message = e is System.Net.Http.HttpRequestException or TimeoutException
                ? "The sync service could not be reached; changes stay on this computer until the next sync."
                : "Sync stopped with an error; the details are in the log.";
            return Stop(context, e is System.Net.Http.HttpRequestException or TimeoutException ? "offline" : "error", message, pushed,
                applier.Applied, conflicts);
        }
    }

    private static SyncRunResult Stop(SyncContext context, string code, string message, int pushed = 0, int pulled = 0, int conflicts = 0)
    {
        context.Log.Info($"Sync run stopped: {code}");
        try
        {
            SetState(context, LastErrorKey, message);
        }
        catch (SqliteException e)
        {
            context.Log.Warn("Could not record the sync error", e);
        }

        return new SyncRunResult(pushed, pulled, conflicts, message, code);
    }

    // ------------------------------------------------------------------ push (§6.2)

    private static async Task<(int Pushed, int Conflicts)> PushAllAsync(SyncContext context, SyncClient client, SyncApplier applier,
        TimeSpan offset, CancellationToken cancel)
    {
        var pushed = 0;
        var conflicts = 0;
        for (var round = 0; round < MaxPushRounds; round++)
        {
            cancel.ThrowIfCancellationRequested();
            // A batch sent before a lost answer is sent again with its own id: the service answers it from its record (§6.2).
            var batch = PendingBatch(context) ?? PackNext(context, client.DeviceUid ?? GetState(context, DeviceUidKey) ?? "device", offset);
            if (batch is null) break;

            var response = await client.PushAsync(batch.Request, cancel).ConfigureAwait(false);
            var (accepted, lost, progress) = HandlePushResponse(context, applier, batch, response);
            pushed += accepted;
            conflicts += lost;
            if (!progress) break;   // only retries left: their parents are blocked or out of reach this run
        }

        return (pushed, conflicts);
    }

    private static PackedBatch? PackNext(SyncContext context, string deviceUid, TimeSpan offset)
    {
        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        // A random id, never a counter: a restored backup would roll a counter back, and the service answers a repeated id
        // from its record, so an edit would be marked accepted without reaching it (security review of 3 Dec). A lost
        // answer is retried with the same id, from PendingBatch.
        var batch = SyncPacker.Pack(transaction, $"{deviceUid}:{SyncUid.New()}", offset, context.AssetsRoot);
        if (batch is not null) SyncStore.SetState(transaction, PendingBatchKey, JsonSerializer.Serialize(batch, Json));

        transaction.Commit();
        return batch;
    }

    private static PackedBatch? PendingBatch(SyncContext context) =>
        GetState(context, PendingBatchKey) is { } json ? JsonSerializer.Deserialize<PackedBatch>(json, Json) : null;

    /// <summary>
    /// Handles every answer of one batch in one transaction (§6.2 table) and clears the pending batch. Returns how many were
    /// accepted, how many lost or were rejected, and whether anything but a retry came back.
    /// </summary>
    private static (int Accepted, int Lost, bool Progress) HandlePushResponse(SyncContext context, SyncApplier applier, PackedBatch batch,
        PushResponse response)
    {
        var accepted = 0;
        var lost = 0;
        var progress = false;
        var packed = batch.Changes.ToDictionary(c => (c.Table, c.Uid));
        var deletes = (batch.Deletes ?? []).ToDictionary(d => d.Uid, StringComparer.Ordinal);
        var tables = batch.Request.Changes!.ToDictionary(c => c.Uid!, c => c.Table!, StringComparer.Ordinal);
        applier.Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            foreach (var result in response.Results)
            {
                if (deletes.TryGetValue(result.Uid, out var marker))
                {
                    if (result.Status != ChangeStatus.Retry) progress = true;
                    Db.Execute(transaction, "SAVEPOINT push_result");
                    try
                    {
                        HandleDelete(result, marker);
                        Db.Execute(transaction, "RELEASE push_result");
                    }
                    catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or InvalidCastException)
                    {
                        Db.Execute(transaction, "ROLLBACK TO push_result");
                        Db.Execute(transaction, "RELEASE push_result");
                        translator.Unresolved.Clear();
                        context.Log.Warn($"Skipped a delete answer that could not be read: {marker.Table} {result.Uid}", e);
                    }

                    continue;
                }

                if (!tables.TryGetValue(result.Uid, out var tableName) || !packed.TryGetValue((tableName, result.Uid), out var sent)) continue;
                var table = SyncSchema.Find(tableName)!;
                var version = Db.Query(transaction, "SELECT LocalVersion FROM SyncOutbox WHERE TableName = $t AND RowUid = $u",
                    r => (long?)r.GetInt64(0), ("$t", tableName), ("$u", result.Uid)).FirstOrDefault();
                var moved = version is not null && version != sent.LocalVersion;   // saved again while the push was out
                if (result.Status != ChangeStatus.Retry) progress = true;

                // One malformed answer (a winner payload of the wrong shape) is undone and skipped; the change stays pending.
                Db.Execute(transaction, "SAVEPOINT push_result");
                try
                {
                    Handle(result, tableName, table, sent, moved);
                    Db.Execute(transaction, "RELEASE push_result");
                }
                catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or InvalidCastException)
                {
                    Db.Execute(transaction, "ROLLBACK TO push_result");
                    Db.Execute(transaction, "RELEASE push_result");
                    translator.Unresolved.Clear();
                    context.Log.Warn($"Skipped a push answer that could not be read: {tableName} {result.Uid}", e);
                }
            }

            SyncStore.SetState(transaction, PendingBatchKey, null);

            // §8.4 on the deleting installation: an accepted delete keeps its marker until the pull passes it; a refused group
            // comes back at once from the answer (its old Seq values can be below the pull cursor) and is listed as a conflict.
            void HandleDelete(ChangeResult result, PackedDelete marker)
            {
                switch (result.Status)
                {
                    case ChangeStatus.Accepted:
                        accepted++;
                        if (result.Seq is { } seq)
                            Db.Execute(transaction, "UPDATE SyncDeleteMarkers SET PushedSeq = $s WHERE TableName = $t AND RowUid = $u",
                                ("$s", seq), ("$t", marker.Table), ("$u", marker.Uid));
                        else   // the service never held it: nothing to confirm
                            Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", marker.Table), ("$u", marker.Uid));
                        Db.Execute(transaction, "DELETE FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", marker.Table), ("$u", marker.Uid));
                        break;

                    case ChangeStatus.Rejected:
                        Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", marker.Table), ("$u", marker.Uid));
                        if (result.Uid != marker.Top) break;
                        lost++;
                        AddConflict(transaction, context, marker.Table, marker.Uid, result.Status, result.Reason, null, result.Payload, result.Seq, null);
                        foreach (var back in result.Restored ?? [])
                        {
                            if (SyncSchema.Find(back.Table) is not { IsRecord: true } table || !translator.Exists(table.Name) || back.Op != SyncOp.Upsert) continue;
                            Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", back.Uid));
                            if (applier.Upsert(transaction, translator, table, back.Uid, back.Row ?? new JsonObject(), back.Children, back.Seq, back.ChangedAt,
                                    back.ChangedBy) == WriteOutcome.MissingParent)
                                SyncApplier.ToInbox(transaction, back, translator.MissingUid);
                        }

                        break;
                }
            }

            void Handle(ChangeResult result, string tableName, TableDef table, PackedChange sent, bool moved)
            {
                switch (result.Status)
                {
                    case ChangeStatus.Accepted when result.Seq is null:
                        break;   // a malformed answer: the change stays pending

                    case ChangeStatus.Accepted:
                        accepted++;
                        if (moved) Rebase(transaction, tableName, result.Uid, result.Seq!.Value);
                        else Drop(transaction, tableName, result.Uid);
                        SyncApplier.SetRowState(transaction, tableName, result.Uid, result.Seq!.Value, null, null, sent.Hash);
                        break;

                    case ChangeStatus.Lost or ChangeStatus.Rejected when result.Payload is { } winner && result.Seq is { } seq:
                        lost++;
                        if (moved)
                        {
                            // The newer local edit is not overwritten: it is pushed again on the winner's Seq (§6.2).
                            Rebase(transaction, tableName, result.Uid, seq);
                            SyncApplier.SetRowState(transaction, tableName, result.Uid, seq, null, null, SyncPayload.Hash(winner));
                            AddConflict(transaction, context, tableName, result.Uid, result.Status, result.Reason, sent.Payload, winner, seq, null);
                        }
                        else
                        {
                            Drop(transaction, tableName, result.Uid);
                            applier.Upsert(transaction, translator, table, result.Uid, SyncPayload.Row(winner), SyncPayload.Children(winner), seq,
                                context.Time.GetUtcNow(), null);
                            AddConflict(transaction, context, tableName, result.Uid, result.Status, result.Reason, sent.Payload, winner, seq, null);
                        }

                        break;

                    case ChangeStatus.Rejected:
                        lost++;
                        Db.Execute(transaction, "UPDATE SyncOutbox SET State = 'Blocked', BlockReason = $r WHERE TableName = $t AND RowUid = $u",
                            ("$r", result.Reason), ("$t", tableName), ("$u", result.Uid));
                        AddConflict(transaction, context, tableName, result.Uid, result.Status, result.Reason, sent.Payload, null, result.Seq, result.OtherUid);
                        break;

                    case ChangeStatus.Skipped:
                        Drop(transaction, tableName, result.Uid);
                        break;

                    case ChangeStatus.Retry:
                        break;   // stays pending: its parent is in a later batch of this run
                }
            }
        });
        return (accepted, lost, progress);
    }

    private static void Drop(SqliteTransaction transaction, string table, string uid) =>
        Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));

    private static void Rebase(SqliteTransaction transaction, string table, string uid, long seq) =>
        Db.Execute(transaction, "UPDATE SyncOutbox SET BaseSeq = $s WHERE TableName = $t AND RowUid = $u", ("$s", seq), ("$t", table), ("$u", uid));

    private static void AddConflict(SqliteTransaction transaction, SyncContext context, string table, string uid, string kind, string? reason,
        JsonObject? local, JsonObject? server, long? seq, string? otherUid) =>
        Db.Execute(transaction, """
                                INSERT INTO SyncConflicts (Uid, TableName, RowUid, Kind, Reason, LocalPayload, ServerPayload, ServerSeq, OtherUid, CreatedAt)
                                VALUES ($id, $t, $u, $k, $r, $lp, $sp, $s, $o, $at)
                                """,
            ("$id", SyncUid.New()), ("$t", table), ("$u", uid), ("$k", kind), ("$r", reason), ("$lp", local?.ToJsonString()),
            ("$sp", server?.ToJsonString()), ("$s", seq), ("$o", otherUid), ("$at", context.Time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)));

    // ------------------------------------------------------------------ pull (§6.3)

    /// <summary>
    /// A client account's scope reset (§6.5): pull the whole scope from <c>after=0</c>, then remove every local record the
    /// pull did not name (its children and files' registry entries with it), under <c>SyncApplying</c>. Records with an
    /// unsent change, local-only rows and the signed-in account's own row stay.
    /// </summary>
    private static async Task ScopeResetAsync(SyncContext context, SyncClient client, SyncApplier applier, string? ownUserUid, CancellationToken cancel)
    {
        context.Log.Info("Scope reset: pulling this account's whole scope");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        await PullAllAsync(context, client, applier, cancel, from: 0, seen).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        var removed = applier.RemoveOutsideScope(seen, ownUserUid);
        context.Log.Info($"Scope reset: {removed} records outside the scope removed");
    }

    private static async Task PullAllAsync(SyncContext context, SyncClient client, SyncApplier applier, CancellationToken cancel, long? from = null,
        HashSet<string>? seen = null)
    {
        var after = from ?? long.Parse(GetState(context, LastPulledSeqKey) ?? "0", CultureInfo.InvariantCulture);
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            var page = await client.PullAsync(after, context.PullPageSize, cancel).ConfigureAwait(false);
            if (seen is not null)
                foreach (var change in page.Changes.Where(c => c.Op == SyncOp.Upsert)) seen.Add(change.Uid);
            if (page.Changes.Count > 0) await applier.ApplyAsync(page.Changes, cancel).ConfigureAwait(false);
            if (page.LastSeq > after)
            {
                after = page.LastSeq;
                SetState(context, LastPulledSeqKey, after.ToString(CultureInfo.InvariantCulture));
                PruneMarkers(context, after);
            }

            if (!page.More || page.Changes.Count == 0) break;
        }
    }

    /// <summary>Delete markers the server has confirmed and this installation has pulled past are no longer needed (§6.3 step 4).</summary>
    private static void PruneMarkers(SyncContext context, long lastPulled)
    {
        using var connection = Db.Open(context.ConnectionString);
        Db.Execute(connection, "DELETE FROM SyncDeleteMarkers WHERE PushedSeq IS NOT NULL AND PushedSeq <= $s", ("$s", lastPulled));
    }

    // ------------------------------------------------------------------ state

    public static string? GetState(SyncContext context, string key)
    {
        using var connection = Db.Open(context.ConnectionString);
        return SyncStore.GetState(connection, key);
    }

    private static void SetState(SyncContext context, string key, string? value)
    {
        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        SyncStore.SetState(transaction, key, value);
        transaction.Commit();
    }

    /// <summary>Sync refuses to run while demonstration data is present (§11.2): it must never reach the master database.</summary>
    private static bool DemonstrationDataPresent(SyncContext context)
    {
        using var connection = Db.Open(context.ConnectionString);
        return Db.ScalarLong(connection, "SELECT EXISTS (SELECT 1 FROM Units WHERE SerialNumber LIKE $p)",
            ("$p", DemoDataService.SerialPrefix + "%")) != 0;
    }

    private static bool IsBelow(string version, string? minimum) =>
        minimum is not null && Version.TryParse(version, out var v) && Version.TryParse(minimum, out var m) && v < m;
}
