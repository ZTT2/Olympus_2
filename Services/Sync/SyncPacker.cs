using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>One packed upsert: what was sent, and the outbox <c>LocalVersion</c> it was packed at (§6.2).</summary>
public sealed record PackedChange(string Table, string Uid, long LocalVersion, string Hash, JsonObject Payload);

/// <summary>One packed delete marker (§8.4): the record and the top of its delete group.</summary>
public sealed record PackedDelete(string Table, string Uid, string Top);

/// <summary>A push batch and what each change was packed from; kept in <c>SyncState</c> until its answer is handled.</summary>
public sealed record PackedBatch(PushRequest Request, IReadOnlyList<PackedChange> Changes, IReadOnlyList<PackedDelete>? Deletes = null);

/// <summary>
/// Turns the outbox into push batches (design OLY-19 §6.2): pending records only (not <c>Blocked</c>), parents before
/// children, at most <see cref="PushRequest.MaxUpserts"/> upserts, each with its <c>BaseSeq</c> and its change time on the
/// server's clock. A record whose payload hashes to its <c>AcceptedHash</c> is dropped from the outbox unsent (the no-op
/// filter: a save that changed nothing, or a pulled value saved again). Delete markers go after the upserts, a whole delete
/// group at a time (§8.4): the markers whose <c>ParentUid</c> chain leads to the same top record, never split across batches.
/// </summary>
internal static class SyncPacker
{
    /// <summary>Record tables in push order: every table after the tables its required links point at.</summary>
    public static IReadOnlyList<TableDef> PushOrder { get; } = Order();

    private static readonly Dictionary<string, int> Rank =
        PushOrder.Select((t, i) => (t.Name, i)).ToDictionary(x => x.Name, x => x.i, StringComparer.OrdinalIgnoreCase);

    public static int RankOf(string table) => Rank.GetValueOrDefault(table, int.MaxValue);

    /// <summary>Packs the next batch, or null when nothing is pending. Runs inside <paramref name="transaction"/>.</summary>
    public static PackedBatch? Pack(SqliteTransaction transaction, string batchId, TimeSpan clockOffset, string assetsRoot,
        int catalogueVersion = SyncSchema.Version, string? account = null, int? pulledWith = null)
    {
        // An app updated since its last full pull (§6.6): what it holds is as complete as that older catalogue. A change that waited past
        // that pull keeps the version in its outbox row (OlderData.PulledEverything), because the pull left the changed record as it was.
        var olderData = pulledWith < catalogueVersion ? pulledWith : null;
        // A trainee's CBT questions, private notes and saved items go like any change: the service takes its own (D338).
        // A client account's audit entries stay on its computer: the service takes the audit trail from staff only, so they are not
        // sent to be refused (no Blocked entry, no conflict). Its client writes themselves still go (D305).
        if (AccessLevelOf(transaction, account) == AccessLevels.Client) KeepClientAuditHere(transaction, account!);

        var merged = Db.Query(transaction, "SELECT Uid FROM Sites WHERE MergedIntoID IS NOT NULL UNION SELECT Uid FROM Units WHERE MergedIntoID IS NOT NULL",
            r => r.Str(0)).ToHashSet(StringComparer.Ordinal);

        // Only this run's account's changes, and those nobody is named on (from before D192, or made with nobody signed in):
        // another account's wait for that account's own run, so the service judges and records each change as its maker's.
        var pending = Db.Query(transaction,
                "SELECT TableName, RowUid, ChangedAt, LocalVersion, BaseSeq, DataVersion, HiddenFrom FROM SyncOutbox WHERE State = 'Pending'" + OwnRows(account),
                r => (Table: r.GetString(0), Uid: r.GetString(1), ChangedAt: r.GetString(2), Version: r.GetInt64(3),
                    BaseSeq: r.IsDBNull(4) ? (long?)null : r.GetInt64(4), DataVersion: r.IsDBNull(5) ? (int?)null : r.GetInt32(5), HiddenFrom: r.Str(6)), ("$a", account))
            // A duplicate that was merged goes before other sites or units: it gives up its name or serial number first (Q72).
            .OrderBy(p => RankOf(p.Table)).ThenBy(p => merged.Contains(p.Uid) ? 0 : 1).ThenBy(p => p.ChangedAt, StringComparer.Ordinal).ThenBy(p => p.Uid, StringComparer.Ordinal)
            .ToList();

        var translator = new SyncTranslator(transaction, assetsRoot);
        var asClient = IsClientAccount(transaction, account);
        var changes = new List<PushChange>();
        var packed = new List<PackedChange>();
        var sentUids = new HashSet<string>(StringComparer.Ordinal);
        var cut = false;
        long bytes = 0;
        foreach (var p in pending)
        {
            if (changes.Count >= PushRequest.MaxUpserts)
            {
                cut = true;
                break;
            }
            // A file the hasher has not read yet, or one not yet on the sync service, holds its record back: it would go without
            // its hash, or name a file nobody can download (§9 step 2, D165, D200).
            if (HasUnsentFiles(transaction, p.Uid)) continue;
            if (SyncSchema.Find(p.Table) is not { IsRecord: true } table || translator.Read(table, p.Uid) is not { } payload)
            {
                // The record is gone (its delete left a marker, or it was never synced) or its table is not ours: nothing to send.
                Drop(transaction, p.Table, p.Uid);
                continue;
            }

            // A record whose link must go first waits while that record is still unsent and not in this batch (SentFirst).
            if (WaitsForLinked(transaction, table, payload, sentUids)) continue;

            // An attachment saved before the 10 MB limit (or by another tool) would be refused; it waits, listed once (D203).
            if (SyncPayload.LargestBlobBytes(SyncPayload.Row(payload), SyncPayload.Children(payload)) > SyncPayload.MaxBlobColumnBytes)
            {
                TooLarge(transaction, p.Table, p.Uid, "An attachment in this record is over 10 MB, the most the sync service takes.", account);
                continue;
            }

            var hash = SyncPayload.Hash(payload);
            if (hash == AcceptedHash(transaction, p.Table, p.Uid))
            {
                Drop(transaction, p.Table, p.Uid);
                continue;
            }

            // A batch stays under the service's body limit: the record that would take it over waits for the next batch (D211).
            // One record bigger than a whole batch (a task with several large attachments) could never go: it waits, listed once.
            var size = payload.ToJsonString().Length;
            if (size > PushRequest.MaxBatchBytes)
            {
                TooLarge(transaction, p.Table, p.Uid, "This record's attachments together are over 20 MB, the most one sync sends at once.", account);
                continue;
            }
            if (changes.Count > 0 && bytes + size > PushRequest.MaxBatchBytes)
            {
                cut = true;
                break;
            }
            bytes += size;

            // The server's view of "when": the device's clock moved by the offset hello measured (§8.1).
            var changedAt = DateTimeOffset.Parse(p.ChangedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) + clockOffset;
            var dataVersion = p.DataVersion ?? olderData;
            PassedRows.LeaveOutHidden(transaction, table, p.Uid, payload, p.HiddenFrom, dataVersion, account);
            var row = ClientRow(table, payload, asClient && p.BaseSeq is not null);
            if (dataVersion is { } older) NewerColumns.LeaveOutUnknown(table, row, older);
            changes.Add(new PushChange(p.Table, p.Uid, SyncOp.Upsert, p.BaseSeq, changedAt, row,
                SyncPayload.Children(payload)?.DeepClone().AsObject(), DataVersion: dataVersion, Ended: MergedLinks.EndedOf(transaction, p.Table, p.Uid, row)));
            packed.Add(new PackedChange(p.Table, p.Uid, p.Version, hash, payload));
            sentUids.Add(p.Uid);
        }

        // Deletes go once every upsert has gone: a delete's own clean-up (links cleared, rows reassigned) reaches the service first.
        var deletes = cut ? [] : PackDeletes(transaction, translator, changes, clockOffset, account);
        return changes.Count == 0 ? null : new PackedBatch(new PushRequest(batchId, catalogueVersion, changes), packed, deletes);
    }

    /// <summary>True when the run's account is a client account here (access level 2): its changes go as client writes (D305).</summary>
    private static bool IsClientAccount(SqliteTransaction transaction, string? account) => AccessLevelOf(transaction, account) == AccessLevels.Client;

    /// <summary>The run's account's access level here; null when no account is given or it is not here.</summary>
    private static int? AccessLevelOf(SqliteTransaction transaction, string? account) =>
        account is null ? null : Db.Query(transaction, "SELECT AccessLevel FROM Users WHERE Username = $a", r => r.Int(0), ("$a", account)).FirstOrDefault();

    /// <summary>Removes a client account's own unsent audit entries from the outbox: they stay local.</summary>
    private static void KeepClientAuditHere(SqliteTransaction transaction, string account) =>
        Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE State = 'Pending' AND TableName = 'AuditLog' AND Account = $a", ("$a", account));

    /// <summary>
    /// Optional links whose record must reach the service first (the push order follows required links only): a requested
    /// document names the file sent for it, which the service checks on the same push (MSG.04).
    /// </summary>
    private static readonly (string Table, string Column)[] SentFirst = [("RequestedDocuments", "AttachmentID")];

    /// <summary>
    /// True when a <see cref="SentFirst"/> link of the record names a record still waiting in the outbox that is not in this batch:
    /// the service would refuse the record without it, so it waits for the next run.
    /// </summary>
    private static bool WaitsForLinked(SqliteTransaction transaction, TableDef table, JsonObject payload, HashSet<string> sentUids)
    {
        foreach (var (name, column) in SentFirst)
        {
            if (!string.Equals(name, table.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (SyncPayload.LinkUid(SyncPayload.Row(payload), column) is not { } first || sentUids.Contains(first)) continue;
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncOutbox WHERE RowUid = $u AND State = 'Pending'", ("$u", first)) > 0) return true;
        }
        return false;
    }

    /// <summary>
    /// The row a change sends. A client account's change to a record the service already holds sends only the columns its
    /// <see cref="ClientWrites"/> update rule allows (D305): the service merges them over its own copy, so the client's older or
    /// hidden copies of the other columns are never sent back.
    /// </summary>
    private static JsonObject ClientRow(TableDef table, JsonObject payload, bool clientUpdate)
    {
        var row = SyncPayload.Row(payload).DeepClone().AsObject();
        if (!clientUpdate || ClientWrites.Find(table.Name, ClientWriteKind.Update) is not { } rule) return row;
        foreach (var column in row.Select(p => p.Key).Where(c => !rule.Allows(c)).ToList()) row.Remove(column);
        return row;
    }

    /// <summary>
    /// The outbox filter for <paramref name="account"/> (D192): its rows and the unnamed ones; every row when no account is given
    /// (the founding upload, which sends the whole database as its founder, and tests that don't care).
    /// </summary>
    internal static string OwnRows(string? account) => account is null ? string.Empty : " AND (Account IS NULL OR Account = $a)";

    /// <summary>
    /// Adds whole delete groups to <paramref name="changes"/> while they fit under <see cref="PushRequest.MaxDeleteMarkers"/>
    /// (the first group always goes, however large: a group is never split).
    /// </summary>
    private static List<PackedDelete> PackDeletes(SqliteTransaction transaction, SyncTranslator translator, List<PushChange> changes, TimeSpan clockOffset, string? account)
    {
        var markers = Db.Query(transaction, "SELECT TableName, RowUid, ParentUid, BaseSeq, DeletedAt, Account FROM SyncDeleteMarkers WHERE PushedSeq IS NULL",
                r => (Table: r.GetString(0), Uid: r.GetString(1), Parent: r.IsDBNull(2) ? null : r.GetString(2),
                    BaseSeq: r.IsDBNull(3) ? (long?)null : r.GetInt64(3), DeletedAt: r.GetString(4), Account: r.IsDBNull(5) ? null : r.GetString(5)))
            .Where(m => SyncSchema.Find(m.Table) is { IsRecord: true })
            .ToDictionary(m => m.Uid, StringComparer.Ordinal);
        // A record that is here again is not deleted any more: its marker would take the new version away from everybody.
        foreach (var again in markers.Values.Where(m => BatchAnswers.IsHereAgain(translator, m.Table, m.Uid)).ToList())
        {
            BatchAnswers.RemoveMarker(transaction, again.Table, again.Uid);
            markers.Remove(again.Uid);
        }

        var result = new List<PackedDelete>();
        if (markers.Count == 0) return result;

        string Top(string uid)
        {
            var at = uid;
            var seen = new HashSet<string>(StringComparer.Ordinal) { at };
            while (markers[at].Parent is { } parent && markers.ContainsKey(parent) && seen.Add(parent)) at = parent;
            return at;
        }

        var groups = markers.Values.GroupBy(m => Top(m.Uid), StringComparer.Ordinal)
            .OrderBy(g => g.Min(m => m.DeletedAt), StringComparer.Ordinal).ThenBy(g => g.Key, StringComparer.Ordinal);
        var sent = 0;
        foreach (var group in groups)
        {
            var members = group.ToList();
            // A group with another account's delete in it waits for that account's run whole (a group is never split; D192).
            if (account is not null && members.Any(m => m.Account is not null && m.Account != account)) continue;
            if (members.Count > PushRequest.MaxDeleteMarkers)
            {
                // The service refuses a batch this large and a group is never split: it stays here, listed once (§6.2).
                TooLarge(transaction, markers[group.Key].Table, group.Key,
                    $"This delete covers {members.Count} records; the service takes at most {PushRequest.MaxDeleteMarkers} at once.", account);
                continue;
            }

            if (sent > 0 && sent + members.Count > PushRequest.MaxDeleteMarkers) break;
            // Top first, then by depth, so the service reads the group the way it was deleted.
            foreach (var m in members.OrderBy(m => m.Uid == group.Key ? 0 : 1).ThenBy(m => m.DeletedAt, StringComparer.Ordinal))
            {
                var deletedAt = DateTimeOffset.Parse(m.DeletedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) + clockOffset;
                changes.Add(new PushChange(m.Table, m.Uid, SyncOp.Delete, m.BaseSeq, deletedAt, ParentUid: m.Parent));
                result.Add(new PackedDelete(m.Table, m.Uid, group.Key));
            }

            sent += members.Count;
        }

        return result;
    }

    /// <summary>
    /// A record or delete the service would refuse for its size stays in the outbox, listed once as <i>too large</i> in the
    /// conflicts (§6.2, §9 item 5).
    /// </summary>
    internal static void TooLarge(SqliteTransaction transaction, string table, string uid, string reason, string? account)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'too large' AND RowUid = $u AND Dismissed = 0", ("$u", uid)) != 0)
            return;
        Db.Execute(transaction,
            "INSERT INTO SyncConflicts (Uid, TableName, RowUid, Kind, Reason, CreatedAt, Account) VALUES ($id, $t, $u, 'too large', $r, strftime('%Y-%m-%dT%H:%M:%fZ','now'), $a)",
            ("$id", SyncUid.New()), ("$t", table), ("$u", uid), ("$r", reason), ("$a", account));
    }

    private static bool HasUnsentFiles(SqliteTransaction transaction, string uid) =>
        Db.ScalarLong(transaction, """
            SELECT EXISTS (SELECT 1 FROM SyncAttachments WHERE OwnerUid = $u AND State = 'Present'
                           AND (Sha256 IS NULL OR UploadedSha256 IS NULL OR UploadedSha256 <> Sha256))
            """, ("$u", uid)) != 0;

    private static string? AcceptedHash(SqliteTransaction transaction, string table, string uid) =>
        Db.Query(transaction, "SELECT AcceptedHash FROM SyncRowState WHERE TableName = $t AND RowUid = $u",
            r => r.IsDBNull(0) ? null : r.GetString(0), ("$t", table), ("$u", uid)).FirstOrDefault();

    private static void Drop(SqliteTransaction transaction, string table, string uid) =>
        Db.Execute(transaction, "DELETE FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));

    /// <summary>A topological order of the record tables by their required links (self-links and cycles fall back to catalogue order).</summary>
    private static List<TableDef> Order()
    {
        var records = SyncSchema.Tables.Where(t => t.IsRecord).ToList();
        var byName = records.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var result = new List<TableDef>();
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // 1 visiting, 2 done

        void Visit(TableDef table)
        {
            if (state.TryGetValue(table.Name, out var s) && s != 0) return;
            state[table.Name] = 1;
            foreach (var link in table.Columns.Where(c => c is { Kind: ColumnKind.Link, Optional: false }))
                if (byName.TryGetValue(link.Target!, out var target) && !string.Equals(target.Name, table.Name, StringComparison.OrdinalIgnoreCase)
                                                                       && state.GetValueOrDefault(target.Name) == 0)
                    Visit(target);
            // An aggregate's children link to records too (a result to its test, a pin to its release): those go first.
            foreach (var child in SyncSchema.ChildrenOf(table.Name))
            foreach (var link in child.Columns.Where(c => c is { Kind: ColumnKind.Link, Optional: false }))
                if (byName.TryGetValue(link.Target!, out var target) && !string.Equals(target.Name, table.Name, StringComparison.OrdinalIgnoreCase)
                                                                       && state.GetValueOrDefault(target.Name) == 0)
                    Visit(target);
            state[table.Name] = 2;
            result.Add(table);
        }

        foreach (var table in records) Visit(table);
        return result;
    }
}
