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
public static partial class SyncEngine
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

    /// <summary>The error code and stored sentence of a run that could not reach the service (the status indicator's *Offline*).</summary>
    public const string OfflineCode = "offline";

    public const string OfflineMessage = "The sync service could not be reached; changes stay on this computer until the next sync.";

    public const string PendingBatchKey = "PendingBatch";
    public const string FoundingKey = "FoundingUpload";
    public const string JoinedKey = "Joined";
    public const string JoinPendingKey = "JoinPending";
    public const string CatalogueVersionKey = "CatalogueVersion";

    /// <summary>The service's restore marker last seen in <c>hello</c> (D213).</summary>
    public const string RestoreIdKey = "ServiceRestoreId";

    /// <summary>The service identity this installation joined (D229): stored by the founding upload, by joining, or by the first <c>hello</c> that carries one.</summary>
    public const string ServiceIdKey = "ServiceId";

    /// <summary>The error code of a run that met another service than the one this installation joined (D229).</summary>
    public const string WrongServiceCode = "wrong_service";

    public const string WrongServiceMessage = "This computer is connected to a different sync service than the one it joined. Disconnect and join again.";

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

            applier.SettlePulled();   // of a run that stopped between its pull and its settle (D361)
            var hello = await client.HelloAsync(cancel).ConfigureAwait(false);
            if (!ServiceIdentityMatches(context, hello)) return Stop(context, WrongServiceCode, WrongServiceMessage);
            if (IsBelow(context.AppVersion, hello.MinimumAppVersion))
                return Stop(context, "upgrade_required", $"Update Olympus to {hello.MinimumAppVersion} or later to sync; work on this computer goes on.");
            var offset = hello.ServerTime - context.Time.GetUtcNow();
            SetState(context, ClockOffsetKey, ((long)offset.TotalMilliseconds).ToString(CultureInfo.InvariantCulture));
            CheckRestoreMarker(context, hello, offset);

            // Before anything else of this run: the notes of leave the account now signed in may not read leave this computer.
            PrivateRowReader.Begin(context, applier, hello);
            PassedRows.Begin(context, hello);

            // Files first (§9 item 2): a record waits in the outbox until the files it names are on the service.
            HashFiles(context, cancel);
            await SyncFiles.UploadAsync(context, client, cancel).ConfigureAwait(false);
            OlderData.ReleaseHeld(context);
            await PassedRows.PullAllAsync(context, hello, applier, () => PullAllAsync(context, client, applier, cancel, from: 0)).ConfigureAwait(false);
            (pushed, conflicts) = await PushAllAsync(context, client, applier, offset, cancel).ConfigureAwait(false);
            // A scope reset runs only for a client account on this installation, whatever the flag says (§6.5): a physicist
            // installation holds everything and never removes records for it.
            if (context.LocalAccessLevel == AccessLevels.Client && (hello.ScopeResetRequired || GetState(context, ScopeResetPendingKey) == "1"))
                await ScopeResetAsync(context, client, applier, hello.UserUid, cancel).ConfigureAwait(false);
            else
                await PullAllAsync(context, client, applier, cancel).ConfigureAwait(false);
            await PrivateRowReader.PullAgainAsync(context, client, applier, hello, cancel).ConfigureAwait(false);
            applier.ReconsiderKept();
            applier.SettlePulled();
            // The files pulled records name (§9 item 3; image series wait until opened), then those deletes left behind (item 7).
            await SyncFiles.DownloadAsync(context, client, cancel).ConfigureAwait(false);
            SyncFiles.RemoveOrphans(context);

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
                ? OfflineMessage
                : "Sync stopped with an error; the details are in the log.";
            return Stop(context, e is System.Net.Http.HttpRequestException or TimeoutException ? OfflineCode : "error", message, pushed,
                applier.Applied, conflicts);
        }
    }

    /// <summary>
    /// A pass of the file registry before uploading, so a record saved a moment ago need not wait for the background pass:
    /// one batch, or with <paramref name="all"/> every file (the founding upload).
    /// </summary>
    private static void HashFiles(SyncContext context, CancellationToken cancel, bool all = false)
    {
        using var connection = Db.Open(context.ConnectionString);
        while (Olympus_2.Services.SyncAttachmentHasher.RunPass(connection, context.AssetsRoot, cancel) > 0 && all)
            cancel.ThrowIfCancellationRequested();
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

    // ------------------------------------------------------------------ service identity (D229)

    /// <summary>
    /// False when the service answering at the address is not the one this installation joined: its <c>hello</c> carries another
    /// service identity than the stored one. Then the run stops before anything is pushed or pulled. The first identity an
    /// installation sees is stored when <paramref name="store"/> (trust on first use: installations connected before the pin);
    /// once one is stored, a service that sends none is refused too. Changing the address does not clear it, so a new server
    /// restored from the backups (same id) just works; joining (a new database) starts without one. It guards against a
    /// configuration mistake (another service at the address), not a hostile server: TLS is that control.
    /// </summary>
    private static bool ServiceIdentityMatches(SyncContext context, SyncHello hello, bool store = true)
    {
        var known = GetState(context, ServiceIdKey);
        if (known is null)
        {
            if (store && !string.IsNullOrEmpty(hello.ServiceId))
            {
                SetState(context, ServiceIdKey, hello.ServiceId);
                context.Log.Info("stored the service identity");
            }

            return true;
        }

        if (string.Equals(known, hello.ServiceId, StringComparison.OrdinalIgnoreCase)) return true;
        context.Log.Warn("the service at this address has another identity than the one this computer joined; nothing is sent or fetched");
        return false;
    }

    // ------------------------------------------------------------------ restore marker (D213)

    /// <summary>
    /// The service was restored when its <c>hello</c> carries another restore marker than the one stored here (D213,
    /// architecture §12). Everything the service numbered above <see cref="SyncHello.RestoredSeq"/> is gone from it, so in one
    /// transaction this installation: puts back in the outbox each record whose version here it sent itself above that point
    /// (under the account that sent it, with its change time, on no base: last write wins against a newer edit); sends again
    /// its accepted deletes above it; marks its own files not uploaded, so <c>/files/check</c> says what the service lacks
    /// (not on a client installation, which never uploads); drops inbox entries above it; and pulls from 0, because the service
    /// numbers new changes again from the restored point. The first marker an installation sees (an upgrade, a join, a
    /// founding upload, an older service without one) is only stored. A delete accepted in the last seconds before the
    /// restored point whose marker the pull had already passed is not known here any more: that record comes back.
    /// </summary>
    private static void CheckRestoreMarker(SyncContext context, SyncHello hello, TimeSpan offset)
    {
        if (string.IsNullOrEmpty(hello.RestoreId)) return;   // a service from before D213
        var known = GetState(context, RestoreIdKey);
        if (known == hello.RestoreId) return;

        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        if (known is not null)
        {
            var restored = hello.RestoredSeq;
            var sent = Db.Query(transaction, """
                                             SELECT s.TableName, s.RowUid, s.UpdatedAt, s.SentAccount FROM SyncRowState s
                                             WHERE s.SentHere = 1 AND s.Seq > $r
                                               AND NOT EXISTS (SELECT 1 FROM SyncDeleteMarkers m WHERE m.TableName = s.TableName AND m.RowUid = s.RowUid)
                                             """,
                r => (Table: r.GetString(0), Uid: r.GetString(1), At: r.IsDBNull(2) ? null : r.GetString(2), Account: r.IsDBNull(3) ? null : r.GetString(3)),
                ("$r", restored));
            foreach (var row in sent)
            {
                // Back on this computer's clock: the packer adds the offset again.
                var at = row.At is not null && DateTimeOffset.TryParse(row.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var serverAt)
                    ? serverAt - offset
                    : context.Time.GetUtcNow();
                Db.Execute(transaction, """
                                        INSERT INTO SyncOutbox (TableName, RowUid, ChangedAt, LocalVersion, BaseSeq, State, Account)
                                        VALUES ($t, $u, $at, 1, NULL, 'Pending', $a)
                                        ON CONFLICT (TableName, RowUid) DO NOTHING
                                        """,
                    ("$t", row.Table), ("$u", row.Uid), ("$at", at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)),
                    ("$a", row.Account));
                // No longer "already accepted" for the packer's no-op filter: the service has lost it.
                Db.Execute(transaction, "UPDATE SyncRowState SET AcceptedHash = NULL WHERE TableName = $t AND RowUid = $u", ("$t", row.Table), ("$u", row.Uid));
            }

            var deletes = Db.Execute(transaction, "UPDATE SyncDeleteMarkers SET PushedSeq = NULL WHERE PushedSeq > $r", ("$r", restored));
            if (context.LocalAccessLevel != AccessLevels.Client)
                Db.Execute(transaction, "UPDATE SyncAttachments SET UploadedSha256 = NULL WHERE State = 'Present'");
            Db.Execute(transaction, "DELETE FROM SyncInbox WHERE Seq > $r", ("$r", restored));
            SyncStore.SetState(transaction, LastPulledSeqKey, "0");
            SyncStore.SetState(transaction, PendingBatchKey, null);
            context.Log.Info($"The sync service was restored to Seq {restored}: sending {sent.Count} records and {deletes} deletes again, " +
                             "re-checking files and pulling everything");
        }

        SyncStore.SetState(transaction, RestoreIdKey, hello.RestoreId);
        transaction.Commit();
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

            PushResponse response;
            try
            {
                response = await client.PushAsync(batch.Request with { Founding = GetState(context, FoundingKey) == "1" }, cancel).ConfigureAwait(false);
            }
            catch (SyncRefusedException e) when (e.Code is "batch_too_large" or "invalid_batch" or "invalid_request" or "too_large")
            {
                // The service will never take this batch: replaying it would stop every run here (review, finding 1).
                SetState(context, PendingBatchKey, null);
                throw;
            }

            var (accepted, lost, progress) = HandlePushResponse(context, applier, batch, response);
            applier.RetryInbox();   // a restored group's rows can arrive child first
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
        var batch = SyncPacker.Pack(transaction, $"{deviceUid}:{SyncUid.New()}", offset, context.AssetsRoot, context.CatalogueVersion, context.Account, OlderData.PulledWith(context));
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
        var answers = new BatchAnswers(batch.Request.Changes!);
        var upserts = batch.Request.Changes!.Where(c => c.Op == SyncOp.Upsert).ToList();   // a delete of the same record can be in the batch too
        var tables = upserts.ToDictionary(c => c.Uid!, c => c.Table!, StringComparer.Ordinal);
        var changedAt = upserts.ToDictionary(c => c.Uid!, c => c.ChangedAt, StringComparer.Ordinal);
        // Edits of a record the service has: such a row is never dropped as a duplicate (a holiday given another one's name).
        var sentBefore = upserts.Where(c => c.BaseSeq is not null).Select(c => c.Uid!).ToHashSet(StringComparer.Ordinal);
        applier.Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            var merges = new MergeRefusals(transaction, translator);
            foreach (var result in response.Results)
            {
                var op = answers.Next(result.Uid);
                if (op == SyncOp.Delete && deletes.TryGetValue(result.Uid, out var marker))
                {
                    if (result.Status != ChangeStatus.Retry) progress = true;
                    Db.Execute(transaction, "SAVEPOINT push_result");
                    try
                    {
                        HandleDelete(result, marker);
                        Db.Execute(transaction, "RELEASE push_result");
                    }
                    catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or InvalidCastException
                                               or SqliteException { SqliteErrorCode: 19 })
                    {
                        Db.Execute(transaction, "ROLLBACK TO push_result");
                        Db.Execute(transaction, "RELEASE push_result");
                        translator.Unresolved.Clear();
                        context.Log.Warn($"Skipped a delete answer that could not be read: {marker.Table} {result.Uid}", e);
                    }

                    continue;
                }

                if (op != SyncOp.Upsert || !tables.TryGetValue(result.Uid, out var tableName) || !packed.TryGetValue((tableName, result.Uid), out var sent)) continue;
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
                catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or InvalidCastException
                                               or SqliteException { SqliteErrorCode: 19 })
                {
                    Db.Execute(transaction, "ROLLBACK TO push_result");
                    Db.Execute(transaction, "RELEASE push_result");
                    translator.Unresolved.Clear();
                    context.Log.Warn($"Skipped a push answer that could not be read: {tableName} {result.Uid}", e);
                }
            }

            merges.SendKeptAgain();
            SyncStore.SetState(transaction, PendingBatchKey, null);

            // §8.4 on the deleting installation: an accepted delete keeps its marker until the pull passes it; a refused group
            // comes back at once from the answer (its old Seq values can be below the pull cursor) and is listed as a conflict.
            void HandleDelete(ChangeResult result, PackedDelete marker)
            {
                var here = BatchAnswers.IsHereAgain(translator, marker.Table, marker.Uid);   // made again since the delete: the one here stays
                var waits = here && BatchAnswers.Waits(transaction, marker.Table, marker.Uid);
                switch (result.Status)
                {
                    case ChangeStatus.Accepted:
                        accepted++;
                        if (here && result.Seq is { } gone) BatchAnswers.SendAgain(transaction, marker.Table, marker.Uid, gone, context.Account);
                        else if (result.Seq is { } seq)
                            Db.Execute(transaction, "UPDATE SyncDeleteMarkers SET PushedSeq = $s WHERE TableName = $t AND RowUid = $u",
                                ("$s", seq), ("$t", marker.Table), ("$u", marker.Uid));
                        else   // the service never held it: nothing to confirm
                            Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", marker.Table), ("$u", marker.Uid));
                        Db.Execute(transaction, "DELETE FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", marker.Table), ("$u", marker.Uid));
                        break;

                    case ChangeStatus.Rejected when !here && tables.ContainsKey(marker.Uid) && BatchAnswers.IsDeletedSince(transaction, result, marker):
                        break;

                    case ChangeStatus.Rejected:
                        BatchAnswers.RemoveMarker(transaction, marker.Table, marker.Uid);
                        if (result.Uid == marker.Top)
                        {
                            if (!here)
                            {
                                lost++;
                                AddConflict(transaction, context, marker.Table, marker.Uid, result.Status, result.Reason, null, result.Payload, result.Seq, null);
                            }
                            foreach (var back in result.Restored ?? [])
                            {
                                if (waits && back.Uid == marker.Uid) continue;   // an edit here that has not gone yet
                                if (SyncSchema.Find(back.Table) is not { IsRecord: true } table || !translator.Exists(table.Name) || back.Op != SyncOp.Upsert) continue;
                                Restore(table, back.Uid, back.Row ?? new JsonObject(), back.Children, back.Seq, back);
                            }
                        }

                        // Any member the service still holds and the restored group did not bring back (the top deleted there, a
                        // member moved under another record, a refusal without a group): its current version, so nothing that is
                        // live on the service stays deleted here (review, findings 4 and 7).
                        if (result.Payload is { } current && result.Seq is { } currentSeq && SyncSchema.Find(marker.Table) is { IsRecord: true } own
                            && translator.Exists(own.Name) && (translator.LocalId(own, marker.Uid) is null || (here && !waits)))
                            Restore(own, marker.Uid, SyncPayload.Row(current), SyncPayload.Children(current), currentSeq,
                                new PulledChange(own.Name, marker.Uid, currentSeq, SyncOp.Upsert, context.Time.GetUtcNow(), null, SyncPayload.Row(current), SyncPayload.Children(current)));
                        break;
                }

                void Restore(TableDef table, string uid, JsonObject row, JsonObject? children, long seq, PulledChange asPulled)
                {
                    Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid));
                    if (applier.Upsert(transaction, translator, table, uid, row, children, seq, asPulled.ChangedAt, asPulled.ChangedBy) == WriteOutcome.MissingParent)
                        SyncApplier.ToInbox(transaction, asPulled, translator.MissingUid);
                    else if (table.Name == "TestSessions") SyncApplier.RecomputeUnitOf(transaction, uid);   // its delete here took the unit's last test date along
                }
            }

            void Handle(ChangeResult result, string tableName, TableDef table, PackedChange sent, bool moved)
            {
                var merge = merges.TakeBack(tableName, result, sent.Payload, moved);   // a refused merge or undo (D361)
                switch (result.Status)
                {
                    case ChangeStatus.Rejected when merge && (moved || result.Payload is null || tableName == "HealthSystems"):   // sent again in this run
                        lost++;
                        if (result.Seq is { } held && tableName != "HealthSystems") Rebase(transaction, tableName, result.Uid, held);   // a group: by its time, or an old name goes over a later rename
                        if (!moved) AddConflict(transaction, context, tableName, result.Uid, result.Status, result.Reason, sent.Payload, result.Payload, result.Seq, null);
                        break;

                    case ChangeStatus.Accepted when result.Seq is null:
                        break;   // a malformed answer: the change stays pending

                    case ChangeStatus.Accepted:
                        accepted++;
                        if (translator.LocalId(table, result.Uid) is null)
                        {
                            // Deleted here while its push was out (or before a replay): the service now holds the record at this
                            // Seq, so the delete goes out on it; a delete of a never-accepted record wrote no marker (review, finding 3).
                            Drop(transaction, tableName, result.Uid);
                            var parent = table.ParentLink is { } link ? SyncPayload.LinkUid(SyncPayload.Row(sent.Payload), link.Name) : null;
                            Db.Execute(transaction,
                                "INSERT INTO SyncDeleteMarkers (TableName, RowUid, ParentTable, ParentUid, DeletedAt, BaseSeq) VALUES ($t, $u, $pt, $pu, $at, $s) " +
                                "ON CONFLICT (TableName, RowUid) DO UPDATE SET BaseSeq = excluded.BaseSeq WHERE PushedSeq IS NULL",
                                ("$t", tableName), ("$u", result.Uid), ("$pt", parent is null ? null : table.ParentLink!.Target), ("$pu", parent),
                                ("$at", context.Time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)),
                                ("$s", result.Seq!.Value));
                            break;
                        }

                        var from = KeptValues.Settle(transaction, translator, table, result, sent.Payload);   // with the values and the place the service kept
                        if (moved) Rebase(transaction, tableName, result.Uid, from); else Drop(transaction, tableName, result.Uid);
                        SyncApplier.SetRowState(transaction, tableName, result.Uid, from, null, null, result.Payload is { } kept ? SyncPayload.Hash(kept) : sent.Hash);
                        // Sent from here (D213): its change time on the service's clock and the run's account, to send it again
                        // if the service is restored to a point before this Seq.
                        Db.Execute(transaction,
                            "UPDATE SyncRowState SET SentHere = 1, SentAccount = $a, UpdatedAt = $at WHERE TableName = $t AND RowUid = $u",
                            ("$a", context.Account), ("$at", changedAt.TryGetValue(result.Uid, out var at) ? at.ToString("O", CultureInfo.InvariantCulture) : null),
                            ("$t", tableName), ("$u", result.Uid));
                        break;

                    case ChangeStatus.Rejected when result.Reason == ChangeReason.Forbidden
                                                    && AdministratorTables.Covers(table, result.Uid):
                        // An administrator-only setting sent from another account's run (D297): a built-in seed or a version
                        // update written on this computer. The administrator's computer sends the same; nothing to resolve here.
                        // The service's version, when it sends one, replaces the copy here, so it is not left stale.
                        Drop(transaction, tableName, result.Uid);
                        if (result.Payload is { } adminVersion && result.Seq is { } adminSeq)
                            applier.Upsert(transaction, translator, table, result.Uid, SyncPayload.Row(adminVersion), SyncPayload.Children(adminVersion),
                                adminSeq, context.Time.GetUtcNow(), null);
                        context.Log.Info($"Not sent: {tableName} {result.Uid} is changed by administrators only");
                        break;

                    case ChangeStatus.Lost or ChangeStatus.Rejected when result.Payload is { } winner && result.Seq is { } seq:
                        lost++;
                        if (moved)
                        {
                            // The newer local edit is not overwritten: it is pushed again on the winner's Seq (§6.2), with any
                            // shared input page the winner had at a higher revision merged in (P5, D168).
                            Rebase(transaction, tableName, result.Uid, seq = KeptValues.Settle(transaction, translator, table, result, sent.Payload));
                            if (translator.Read(table, result.Uid) is { } local && SharedPages.Merge(table, local, winner) is { } merged)
                                translator.Write(table, result.Uid, SyncPayload.Row(merged), SyncPayload.Children(merged), out _);
                            SyncApplier.SetRowState(transaction, tableName, result.Uid, seq, null, null, SyncPayload.Hash(winner));
                            AddConflict(transaction, context, tableName, result.Uid, result.Status, result.Reason, sent.Payload, winner, seq, null);
                        }
                        else
                        {
                            Drop(transaction, tableName, result.Uid);
                            Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u AND PushedSeq IS NULL",
                                ("$t", tableName), ("$u", result.Uid));
                            applier.Upsert(transaction, translator, table, result.Uid, SyncPayload.Row(winner), SyncPayload.Children(winner), seq,
                                context.Time.GetUtcNow(), null);
                            AddConflict(transaction, context, tableName, result.Uid, result.Status, result.Reason, sent.Payload, winner, seq, null);
                        }

                        break;

                    case ChangeStatus.Rejected when result.Reason == ChangeReason.Duplicate && (tableName == PrivateRowReader.NotesTable || tableName is "SafetyNoticeUnits" or "LogbookEntries" or SiteGroupImageRules.Table) && result.OtherUid is { } noteUid:
                        // Two computers wrote the note of one time off (Q14), or pressed Find Units for one notice, or signed the same test (QoL D4), or gave one site group a picture (D378): the copy here becomes the service's row and is sent
                        // again in this run, so the later text wins as for any record.
                        PrivateRowReader.Adopt(transaction, translator, table, result.Uid, noteUid);
                        context.Log.Info($"{tableName} {result.Uid} is {noteUid} on the sync service: sent again as that row");
                        break;

                    case ChangeStatus.Rejected when result.Reason == ChangeReason.Duplicate && DuplicatesDropped.Contains(tableName)
                                                    && !sentBefore.Contains(result.Uid):
                        // The service already holds the same pair (a CBT item saved, pinned or linked on two computers, D321): the copy
                        // made here goes; the service's row comes with the next pull. Nothing to resolve.
                        Drop(transaction, tableName, result.Uid);
                        SyncApplier.RemoveLocal(transaction, translator, table, result.Uid);
                        context.Log.Info($"Not sent: {tableName} {result.Uid} is already on the sync service as {result.OtherUid}");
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

            if (lost > 0) SyncApplier.SettleMerges(transaction);   // a version put back names its own site and unit (Q72)
        });
        return (accepted, lost, progress);
    }

    /// <summary>
    /// Tables whose rows are only a pair of things (an account's saved CBT item, a pinned or hidden related item, a CBT item to read
    /// before a test) or a fact both computers loaded (a public holiday, Q14): a new copy the service refuses as a duplicate of its
    /// natural key is removed here, not listed as a conflict (D321).
    /// </summary>
    internal static readonly IReadOnlySet<string> DuplicatesDropped =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CbtSaved", "CbtRelatedLinks", "CbtTestLinks", "PublicHolidays" };

    private static void Drop(SqliteTransaction transaction, string table, string uid) =>
        Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));

    private static void Rebase(SqliteTransaction transaction, string table, string uid, long seq) =>
        Db.Execute(transaction, "UPDATE SyncOutbox SET BaseSeq = $s WHERE TableName = $t AND RowUid = $u", ("$s", seq), ("$t", table), ("$u", uid));

    private static void AddConflict(SqliteTransaction transaction, SyncContext context, string table, string uid, string kind, string? reason,
        JsonObject? local, JsonObject? server, long? seq, string? otherUid) =>
        Db.Execute(transaction, """
                                INSERT INTO SyncConflicts (Uid, TableName, RowUid, Kind, Reason, LocalPayload, ServerPayload, ServerSeq, OtherUid, CreatedAt, Account)
                                VALUES ($id, $t, $u, $k, $r, $lp, $sp, $s, $o, $at, $a)
                                """,
            ("$id", SyncUid.New()), ("$t", table), ("$u", uid), ("$k", kind), ("$r", reason), ("$lp", local?.ToJsonString()),
            ("$sp", server?.ToJsonString()), ("$s", seq), ("$o", otherUid), ("$at", context.Time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)),
            ("$a", context.Account));

    // ------------------------------------------------------------------ pull (§6.3)

    private static async Task PullAllAsync(SyncContext context, SyncClient client, SyncApplier applier, CancellationToken cancel, long? from = null,
        HashSet<string>? seen = null)
    {
        // A newer catalogue than the last pull's (§6.6): the tables it adds were skipped by earlier pulls, whose cursor has moved
        // past them, so this pull starts from 0. Records this installation already holds unchanged hash the same: nothing echoes.
        var pulledWith = OlderData.PulledWith(context);
        // So does one whose first pull stopped on the way before an update.
        if (from is null && pulledWith is { } older && older < context.CatalogueVersion)
        {
            context.Log.Info($"Catalogue {older} → {context.CatalogueVersion}: pulling everything again for the new tables and columns");
            from = 0;
        }

        // The first pull: what it began with is known when it stops on the way and the app is updated before it goes on.
        if (pulledWith is null) SetState(context, CatalogueVersionKey, context.CatalogueVersion.ToString(CultureInfo.InvariantCulture));
        var after = from ?? long.Parse(GetState(context, LastPulledSeqKey) ?? "0", CultureInfo.InvariantCulture);
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            var page = await client.PullAsync(after, context.PullPageSize, cancel, reset: seen is not null).ConfigureAwait(false);
            if (seen is not null)
                foreach (var change in page.Changes.Where(c => c.Op == SyncOp.Upsert)) seen.Add(change.Uid);
            if (page.Changes.Count > 0) await applier.ApplyAsync(page.Changes, cancel).ConfigureAwait(false);
            var moved = page.LastSeq > after;
            if (moved)
            {
                after = page.LastSeq;
                SetState(context, LastPulledSeqKey, after.ToString(CultureInfo.InvariantCulture));
                PruneMarkers(context, after);
            }

            if (!page.More || !moved) break;   // an empty page with more after it is no end: its rows were not for this account
        }

        applier.SettlePulled();
        if (pulledWith != context.CatalogueVersion) OlderData.PulledEverything(context, pulledWith);

        // A joining database's first full pull is done (§14.2, D166): from now on its seeders may run, and what they make
        // already has the Uids the server sent.
        if (GetState(context, JoinPendingKey) == "1")
        {
            SetState(context, JoinPendingKey, null);
            context.Log.Info("Joined: the first full pull is done; seeding may run");
        }
    }

    // ------------------------------------------------------------------ founding upload (§14.1)

    /// <summary>
    /// The founding upload (design OLY-19 §14.1, D166): the installation with the real data puts every syncable record into
    /// its outbox (a snapshot in catalogue order, not just its unsent changes) and pushes until the outbox is empty. Batch ids
    /// make it safe to repeat: an interrupted upload is simply run again, and it carries on. Then the pull cursor moves to the
    /// server's <c>Seq</c>, so nothing comes back, and the database counts as joined (it never seeds <c>Admin</c> again).
    /// Refused when the server already holds records and this installation did not start the upload.
    /// </summary>
    public static async Task<SyncRunResult> FoundingUploadAsync(SyncContext context, CancellationToken cancel = default)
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
            if (!ServiceIdentityMatches(context, hello, store: false)) return Stop(context, WrongServiceCode, WrongServiceMessage);
            if (IsBelow(context.AppVersion, hello.MinimumAppVersion))
                return Stop(context, "upgrade_required", $"Update Olympus to {hello.MinimumAppVersion} or later to sync; work on this computer goes on.");
            if (GetState(context, FoundingKey) != "1")
            {
                if (hello.Seq > 0)
                    return Stop(context, "already_founded", "The sync server already holds records: join it from an empty database instead of uploading.");
                QueueEverything(context);
            }

            var offset = hello.ServerTime - context.Time.GetUtcNow();
            // Every file first, hashed to the end (a run hashes a batch at a time), so no record waits for its files (D200).
            HashFiles(context, cancel, all: true);
            await SyncFiles.UploadAsync(context, client, cancel).ConfigureAwait(false);
            // The founding upload sends the whole database as its founder, whoever made each change (D192).
            var everything = context with { Account = null };
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                var (p, c) = await PushAllAsync(everything, client, applier, offset, cancel).ConfigureAwait(false);
                pushed += p;
                conflicts += c;
                if (PendingCount(everything) == 0 || p + c == 0) break;   // done, or only blocked or retrying changes are left
            }

            if (PendingCount(everything) > 0)
                return Stop(context, "founding_incomplete", "Some records could not be uploaded yet; run the founding upload again.", pushed, 0, conflicts);

            var done = await client.HelloAsync(cancel).ConfigureAwait(false);
            if (!ServiceIdentityMatches(context, done, store: false)) return Stop(context, WrongServiceCode, WrongServiceMessage, pushed, 0, conflicts);
            using (var connection = Db.Open(context.ConnectionString))
            using (var transaction = Db.BeginWrite(connection))
            {
                SyncStore.SetState(transaction, LastPulledSeqKey, done.Seq.ToString(CultureInfo.InvariantCulture));
                SyncStore.SetState(transaction, CatalogueVersionKey, context.CatalogueVersion.ToString(CultureInfo.InvariantCulture));   // else its next pull starts from 0
                if (!string.IsNullOrEmpty(done.RestoreId)) SyncStore.SetState(transaction, RestoreIdKey, done.RestoreId);
                if (!string.IsNullOrEmpty(done.ServiceId)) SyncStore.SetState(transaction, ServiceIdKey, done.ServiceId);
                SyncStore.SetState(transaction, FoundingKey, null);
                SyncStore.SetState(transaction, JoinedKey, "1");
                SyncStore.SetState(transaction, LastRunKey, context.Time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
                SyncStore.SetState(transaction, LastErrorKey, null);
                transaction.Commit();
            }

            context.Log.Info($"Founding upload done: {pushed} records");
            return new SyncRunResult(pushed, 0, conflicts);
        }
        catch (SyncRefusedException e)
        {
            return Stop(context, e.Code, e.Message, pushed, 0, conflicts);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            context.Log.Warn("Founding upload stopped", e);
            var offline = e is System.Net.Http.HttpRequestException or TimeoutException;
            return Stop(context, offline ? "offline" : "error",
                offline ? "The sync service could not be reached; run the founding upload again." : "The founding upload stopped with an error; the details are in the log.",
                pushed, 0, conflicts);
        }
    }

    /// <summary>
    /// The rows of <paramref name="table"/> that sync (a Uid, not a local-only row, a synced key of a keyed table), as a
    /// <c>WHERE</c> clause and its parameters; null when the table is missing here or none of its rows sync. The founding upload
    /// queues these; the sync check (D236) lists them.
    /// </summary>
    internal static (string Where, (string, object?)[] Parameters)? SyncedRows(SqliteTransaction transaction, TableDef table)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $t", ("$t", table.Name)) == 0) return null;
        if (table.Group == SyncGroup.LocalWithSyncedKeys && table.SyncedKeys is not { Count: > 0 }) return null;
        var filters = new List<string> { $"{SyncSchema.UidColumn} IS NOT NULL" };
        if (table.LocalOnlyRows is { } localOnly) filters.Add($"NOT ({localOnly})");
        var parameters = new List<(string, object?)>();
        if (table.SyncedKeys is { Count: > 0 } keys && table.LocalKeyColumn is { } keyColumn)
        {
            filters.Add($"{keyColumn} IN ({string.Join(", ", keys.Select((_, i) => "$k" + i.ToString(CultureInfo.InvariantCulture)))})");
            parameters.AddRange(keys.Select((k, i) => ("$k" + i.ToString(CultureInfo.InvariantCulture), (object?)k)));
        }

        return (string.Join(" AND ", filters), parameters.ToArray());
    }

    /// <summary>Every syncable record into the outbox, as never accepted (BaseSeq NULL), and the founding flag, in one transaction.</summary>
    private static void QueueEverything(SyncContext context)
    {
        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        foreach (var table in SyncPacker.PushOrder)
        {
            if (SyncedRows(transaction, table) is not { } synced) continue;
            Db.Execute(transaction,
                "INSERT INTO SyncOutbox (TableName, RowUid, ChangedAt, LocalVersion, BaseSeq, State) " +
                $"SELECT $t, {SyncSchema.UidColumn}, strftime('%Y-%m-%dT%H:%M:%fZ','now'), 1, NULL, 'Pending' FROM {table.Name} " +
                $"WHERE {synced.Where} ON CONFLICT (TableName, RowUid) DO NOTHING", [("$t", table.Name), .. synced.Parameters]);
        }

        SyncStore.SetState(transaction, FoundingKey, "1");
        transaction.Commit();
    }

    private static long PendingCount(SyncContext context)
    {
        using var connection = Db.Open(context.ConnectionString);
        return Db.ScalarLong(connection, "SELECT COUNT(*) FROM SyncOutbox WHERE State = 'Pending'" + SyncPacker.OwnRows(context.Account),
            ("$a", context.Account));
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

    internal static void SetState(SyncContext context, string key, string? value)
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
