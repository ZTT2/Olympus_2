using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Writes pulled changes and the payloads that came back with a lost or rejected push into the local database (design
/// OLY-19 §6.2, §6.3). It never calls managers (§11.1): it writes with SQL from the catalogue, under <c>SyncApplying</c>, so
/// the triggers queue nothing and no access guard runs. Work is split into transactions of at most
/// <see cref="MaxChangesPerTransaction"/> changes or <see cref="MaxTransactionTime"/>, with
/// <see cref="SyncContext.ApplyPause"/> between them, so a physicist's save is never kept waiting (architecture §12, D154).
/// </summary>
internal sealed class SyncApplier(SyncContext context)
{
    public const int MaxChangesPerTransaction = 100;
    public static readonly TimeSpan MaxTransactionTime = TimeSpan.FromSeconds(1);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Changes applied so far by this applier (a record kept local because of a pending change does not count).</summary>
    public int Applied { get; private set; }

    /// <summary>When set, the pulled versions of the records that keep their local version because a change waits (<see cref="PassedRows"/>).</summary>
    public List<PulledChange>? Waiting { get; set; }

    /// <summary>Applies one pull page, in as many transactions as it takes; returns when all are committed.</summary>
    public async Task ApplyAsync(IReadOnlyList<PulledChange> changes, CancellationToken cancel)
    {
        var next = 0;
        while (next < changes.Count)
        {
            cancel.ThrowIfCancellationRequested();
            if (next > 0) await PauseAsync(cancel).ConfigureAwait(false);
            next = ApplyOneTransaction(changes, next);
        }

        // The inbox is retried after each page: a parent can arrive on a later page than its child (§6.3 step 3).
        if (HasInbox()) RetryInbox();
    }

    private Task PauseAsync(CancellationToken cancel) =>
        context.ApplyPause > TimeSpan.Zero ? Task.Delay(context.ApplyPause, cancel) : Task.CompletedTask;

    /// <summary>Applies changes from <paramref name="start"/> until the cap; returns the index of the first change not applied.</summary>
    private int ApplyOneTransaction(IReadOnlyList<PulledChange> changes, int start)
    {
        var clock = Stopwatch.StartNew();
        var touched = new Touched();
        var index = start;
        Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            for (; index < changes.Count && index - start < MaxChangesPerTransaction; index++)
            {
                if (index > start && clock.Elapsed >= MaxTransactionTime) break;
                ApplyGuarded(transaction, translator, changes[index], touched);
            }
        });
        Notify(touched);
        return index;
    }

    /// <summary>
    /// Runs <paramref name="work"/> in one immediate transaction with <c>SyncApplying</c> set (§5.1, §6.3 step 1). With <paramref name="pulled"/>
    /// it writes records from the service, so the merges are settled at the end of the pull (<see cref="SettlePulled"/>).
    /// </summary>
    public void Run(Action<SqliteTransaction> work, bool pulled = true)
    {
        using var connection = Db.Open(context.ConnectionString);
        SyncStore.Untracked(connection, transaction =>
        {
            work(transaction);
            if (pulled && SyncStore.GetState(connection, UnsettledKey) is null) SyncStore.SetState(transaction, UnsettledKey, "1");
            return 0;
        });
    }

    /// <summary>Set with the first pulled record of a run and cleared with the settle: a run that stops between the two leaves it for the next one.</summary>
    private const string UnsettledKey = "MergesUnsettled";
    private const string UnitsRepairedKey = "UnitStatusRepaired";

    /// <summary>
    /// Settles the merges once for everything pulled since the last time (Q72, D361): at the end of a pull, and at the start of a run for one
    /// that stopped before that. It reads every link to every merged record, so it is not done for each transaction.
    /// </summary>
    public void SettlePulled()
    {
        using var connection = Db.Open(context.ConnectionString);
        if (SyncStore.GetState(connection, UnsettledKey) is null) return;
        var touched = new Touched();
        SyncStore.Untracked(connection, transaction =>
        {
            foreach (var unit in SettleMerges(transaction))
                foreach (var uid in Db.Query(transaction, "SELECT Uid FROM Units WHERE ID = $id AND Uid IS NOT NULL", r => r.GetString(0), ("$id", unit))) touched.Add("Units", uid);
            // A unit that another computer moved without its duplicates (an older app, or before it heard of the merge): staff send the repair.
            if (context.LocalAccessLevel is Models.AccessLevels.Administrator or Models.AccessLevels.Physicist)
                MergedLinks.Tracked(transaction, () => Models.RecordMerges.MoveMergedUnits(transaction));
            RepairUnits(transaction);
            SyncStore.SetState(transaction, UnsettledKey, null);
            return 0;
        });
        if (touched.Uids.Count == 0) return;
        touched.Tables.UnionWith(["Sites", "TestSessions"]);
        Notify(touched);   // a page that read them during the pull reads them again
    }

    /// <summary>
    /// Once on each computer: before 2.101.0 a pulled test left the last test and status of its unit as they were, so a unit tested on another
    /// computer could stay due here. Every unit with a test that counts is computed again.
    /// </summary>
    private static void RepairUnits(SqliteTransaction transaction)
    {
        if (SyncStore.GetState(transaction.Connection!, UnitsRepairedKey) is not null) return;
        foreach (var unit in Db.Query(transaction, "SELECT DISTINCT UnitID FROM TestSessions WHERE UnitID IS NOT NULL AND Status IN ('Complete', 'Imported')", r => r.GetInt32(0)))
            TestManager.UpdateUnitStatus(transaction, unit);
        SyncStore.SetState(transaction, UnitsRepairedKey, "1");
    }

    /// <summary>
    /// After a write of pulled records: links to a merged site or unit move to the one it was merged into (Q72), so work another
    /// computer saved under the duplicate stands under the kept record here; the tested status of those units is computed again.
    /// </summary>
    internal static IReadOnlyCollection<int> SettleMerges(SqliteTransaction transaction)
    {
        var units = MergedLinks.Settle(transaction);
        foreach (var unit in units) TestManager.UpdateUnitStatus(transaction, unit);
        return units;
    }

    // ------------------------------------------------------------------ one pulled change

    /// <summary>
    /// Applies one change inside a savepoint; a change whose values have the wrong shape (a link that is not a Uid, a bad
    /// BLOB) is undone, kept as an <c>invalid</c> conflict and skipped, so one bad row never stops sync for good (security
    /// review of 3 Dec).
    /// </summary>
    private void ApplyGuarded(SqliteTransaction transaction, SyncTranslator translator, PulledChange change, Touched touched)
    {
        Db.Execute(transaction, "SAVEPOINT pulled_change");
        try
        {
            ApplyPulled(transaction, translator, change, touched);
            Db.Execute(transaction, "RELEASE pulled_change");
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or InvalidCastException
                                       or SqliteException { SqliteErrorCode: 19 })
        {
            Db.Execute(transaction, "ROLLBACK TO pulled_change");
            Db.Execute(transaction, "RELEASE pulled_change");
            translator.Unresolved.Clear();
            context.Log.Warn($"Skipped a pulled change that could not be read: {change.Table} {change.Uid}", e);
            Db.Execute(transaction, """
                                    INSERT INTO SyncConflicts (Uid, TableName, RowUid, Kind, Reason, ServerPayload, ServerSeq, CreatedAt)
                                    VALUES ($id, $t, $u, 'invalid', $r, $p, $s, $at)
                                    """,
                ("$id", SyncUid.New()), ("$t", change.Table), ("$u", change.Uid), ("$r", e.GetType().Name),
                ("$p", JsonSerializer.Serialize(change, Json)), ("$s", change.Seq), ("$at", context.Time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)));
        }
    }

    private void ApplyPulled(SqliteTransaction transaction, SyncTranslator translator, PulledChange change, Touched touched)
    {
        if (SyncSchema.Find(change.Table) is not { IsRecord: true } table || !translator.Exists(table.Name)) return;   // a newer catalogue's table (§6.6)

        // A record with a pending local change keeps its local version: the server decides at the next push (§6.3 step 2).
        if (HasPendingChange(transaction, table.Name, change.Uid))
        {
            if (change.Op == SyncOp.Delete && translator.LocalId(table, change.Uid) is not null)
                Keep(transaction, table, change.Uid, change.Seq, table.Name, change.Uid);
            if (change.Op == SyncOp.Upsert)
            {
                Waiting?.Add(change);
                SiteGroupRefusals.Moved(transaction, change);
            }

            return;
        }

        var marker = Marker(transaction, table.Name, change.Uid);
        if (change.Op == SyncOp.Upsert && marker is { } m)
        {
            if (m.PushedSeq is null) return;                 // an unpushed delete is a pending change
            if (change.Seq <= m.PushedSeq) return;           // older than our delete: ignored (§8.4)
            Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", change.Uid));
        }

        if (change.Op == SyncOp.Delete)
        {
            DeleteLocal(transaction, translator, table, change.Uid, change.Seq, touched);
            touched.Add(table.Name, change.Uid);
            Applied++;
            return;
        }

        var outcome = Upsert(transaction, translator, table, change.Uid, change.Row ?? new JsonObject(), change.Children, change.Seq,
            change.ChangedAt, change.ChangedBy);
        if (outcome == WriteOutcome.MissingParent)
        {
            ToInbox(transaction, change, translator.MissingUid);
            return;
        }

        touched.Add(table.Name, change.Uid);
        Applied++;
    }

    /// <summary>
    /// Writes a payload (pulled, or the winner that came back with a push) and records the server version: <c>Seq</c> and
    /// the hash of the record as it now reads, so an unchanged record is never pushed back (§6.2).
    /// </summary>
    public WriteOutcome Upsert(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid, JsonObject row,
        JsonObject? children, long seq, DateTimeOffset changedAt, string? changedBy)
    {
        // The local version before the write, for the shared input pages of a draft session (P5, D168).
        var before = table.Name == "TestSessions" ? translator.Read(table, uid) : null;
        var unitBefore = CountedUnit(transaction, table, uid);
        var outcome = translator.Write(table, uid, row, children, out var localId);
        if (outcome == WriteOutcome.MissingParent) return outcome;

        RecordUnresolved(transaction, translator, table, uid);
        Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid));

        ResolveLinksTo(transaction, table, uid, localId);
        RecomputeDerived(transaction, table, localId);
        RecomputeUnits(transaction, unitBefore, CountedUnit(transaction, table, uid));
        var hash = Hash(translator, table, uid);
        SetRowState(transaction, table.Name, uid, seq, changedAt, changedBy, hash);
        if (before is not null && translator.Read(table, uid) is { } written && SharedPages.Merge(table, written, before) is { } merged)
        {
            // A page this installation had at a higher revision (or a different page at the same one) is kept, and the merged
            // session goes back to the service on this version's Seq, so every installation ends with it.
            translator.Write(table, uid, SyncPayload.Row(merged), SyncPayload.Children(merged), out _);
            Queue(transaction, table.Name, uid, seq);
        }

        return outcome;
    }

    /// <summary>
    /// After a write: the optional links of the record whose target is not here yet are kept in <c>SyncUnresolvedLinks</c>, to be
    /// filled when the target arrives (§7); the record's earlier ones are replaced.
    /// </summary>
    internal static void RecordUnresolved(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid)
    {
        Db.Execute(transaction, "DELETE FROM SyncUnresolvedLinks WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid));
        foreach (var (column, targetTable, targetUid) in translator.Unresolved)
            Db.Execute(transaction, """
                                    INSERT INTO SyncUnresolvedLinks (TableName, RowUid, ColumnName, TargetTable, TargetUid)
                                    VALUES ($t, $u, $c, $tt, $tu) ON CONFLICT (TableName, RowUid, ColumnName) DO UPDATE SET TargetTable = excluded.TargetTable, TargetUid = excluded.TargetUid
                                    """, ("$t", table.Name), ("$u", uid), ("$c", column), ("$tt", targetTable), ("$tu", targetUid));
        translator.Unresolved.Clear();
    }

    /// <summary>Optional root links that pointed at this record before it arrived now get its local ID (§7).</summary>
    internal static void ResolveLinksTo(SqliteTransaction transaction, TableDef target, string uid, object? localId)
    {
        if (localId is null) return;
        var waiting = Db.Query(transaction, "SELECT TableName, RowUid, ColumnName FROM SyncUnresolvedLinks WHERE TargetTable = $t AND TargetUid = $u",
            r => (Table: r.GetString(0), Uid: r.GetString(1), Column: r.GetString(2)), ("$t", target.Name), ("$u", uid));
        foreach (var (tableName, rowUid, storedColumn) in waiting)
        {
            var column = storedColumn;
            // Children's links ("Child[i].Column") are put right when their root is next pulled or saved whole.
            if (column.Contains('[', StringComparison.Ordinal) || SyncSchema.Find(tableName) is not { } owner
                || owner.Column(column) is not { Kind: ColumnKind.Link or ColumnKind.EmbeddedLink } link) continue;
            column = link.Name;   // the catalogue's name, never the stored text, goes into the SQL
            if (link.Kind == ColumnKind.Link)
                Db.Execute(transaction, $"UPDATE {owner.Name} SET {column} = $id WHERE {SyncSchema.UidColumn} = $u", ("$id", localId), ("$u", rowUid));
            else if (SyncTranslator.EmbeddedPattern.Parse(link.Rule) is { InValue: false, Table: not null })
                Db.Execute(transaction, $"UPDATE {owner.Name} SET {column} = $id WHERE {SyncSchema.UidColumn} = $u",
                    ("$id", Convert.ToString(localId, CultureInfo.InvariantCulture)), ("$u", rowUid));   // a keyed value (DefaultReleaseID)
            else if (SyncTranslator.EmbeddedPrefix(link) is { } prefix)
                Db.Execute(transaction, $"UPDATE {owner.Name} SET {column} = replace({column}, $from, $to) WHERE {SyncSchema.UidColumn} = $u",
                    ("$from", prefix + uid), ("$to", prefix + Convert.ToString(localId, CultureInfo.InvariantCulture)), ("$u", rowUid));
            Db.Execute(transaction, "DELETE FROM SyncUnresolvedLinks WHERE TableName = $t AND RowUid = $u AND ColumnName = $c",
                ("$t", tableName), ("$u", rowUid), ("$c", storedColumn));
        }
    }

    /// <summary>Derived columns are recomputed on every installation after a pull (§5.3): a unit's last test and status.</summary>
    internal static void RecomputeDerived(SqliteTransaction transaction, TableDef table, object? localId)
    {
        if (table.Name == "Units" && localId is not null)
            TestManager.UpdateUnitStatus(transaction, Convert.ToInt32(localId, CultureInfo.InvariantCulture));
    }

    /// <summary>The last test and status of a test's unit again, when the test counts for them (one that came back after a refused delete).</summary>
    internal static void RecomputeUnitOf(SqliteTransaction transaction, string sessionUid)
    {
        foreach (var unit in CountedUnits(transaction, sessionUid)) TestManager.UpdateUnitStatus(transaction, unit);
    }

    private static List<int> CountedUnits(SqliteTransaction transaction, string sessionUid) =>
        Db.Query(transaction, "SELECT UnitID FROM TestSessions WHERE Uid = $u AND UnitID IS NOT NULL AND Status IN ('Complete', 'Imported')", r => r.GetInt32(0), ("$u", sessionUid));

    /// <summary>The unit a test counts for, when the record is a test that counts (complete or imported).</summary>
    internal static int? CountedUnit(SqliteTransaction transaction, TableDef table, string uid) =>
        table.Name == "TestSessions" && CountedUnits(transaction, uid) is [var unit, ..] ? unit : null;

    /// <summary>A test that arrives, moves, opens again or goes changes the last test and status of the unit it counted for and of the one it counts for now.</summary>
    internal static void RecomputeUnits(SqliteTransaction transaction, int? before, int? now)
    {
        if (before is { } old && before != now) TestManager.UpdateUnitStatus(transaction, old);
        if (now is { } unit) TestManager.UpdateUnitStatus(transaction, unit);
    }

    /// <summary>
    /// A pulled delete (§6.3 step 1, §8.4). The record goes with its children and its local descendants (the records whose
    /// parent link leads to it), deepest first. While any descendant has a change waiting to be pushed (pending or blocked),
    /// nothing is deleted: the record and its chain stay, the push of that change restores the group on the server, and a
    /// <c>kept</c> conflict names the descendant.
    /// </summary>
    private void DeleteLocal(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid, long deleteSeq, Touched touched)
    {
        MergedLinks.Release(transaction, table.Name, uid);   // records that name another unit stay with that one (Q72)
        if (translator.LocalId(table, uid) is { } localId)
        {
            var descendants = Descendants(transaction, translator, table, localId);
            if (descendants.FirstOrDefault(d => HasPendingChange(transaction, d.Table.Name, d.Uid)) is { Table: not null } held)
            {
                Keep(transaction, table, uid, deleteSeq, held.Table.Name, held.Uid);
                return;
            }

            for (var i = descendants.Count - 1; i >= 0; i--)
            {
                var d = descendants[i];
                RemoveRow(transaction, translator, d.Table, d.Uid, d.LocalId);
                touched.Add(d.Table.Name, d.Uid);
            }

            RemoveRow(transaction, translator, table, uid, localId);
        }

        Forget(transaction, table.Name, uid);
    }

    /// <summary>
    /// A pulled delete of a record that is kept for an unsent change (§6.3 step 1, §8.4): the change must reach the service
    /// to restore the group, so its no-op hash is cleared (an unchanged save is pushed, not dropped), and a <c>kept</c>
    /// conflict records the server's delete <c>Seq</c>, so the delete can be applied later if the change never restores it
    /// (<see cref="ReconsiderKept"/>; delete review of 3 Dec, findings 2 and 6).
    /// </summary>
    private void Keep(SqliteTransaction transaction, TableDef table, string uid, long deleteSeq, string heldTable, string heldUid)
    {
        Db.Execute(transaction, "UPDATE SyncRowState SET AcceptedHash = NULL WHERE TableName = $t AND RowUid = $u", ("$t", heldTable), ("$u", heldUid));
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'kept' AND TableName = $t AND RowUid = $u AND Dismissed = 0",
                ("$t", table.Name), ("$u", uid)) > 0)
        {
            Db.Execute(transaction, "UPDATE SyncConflicts SET ServerSeq = max(ServerSeq, $s) WHERE Kind = 'kept' AND TableName = $t AND RowUid = $u AND Dismissed = 0",
                ("$s", deleteSeq), ("$t", table.Name), ("$u", uid));
            return;
        }

        Db.Execute(transaction,
            "INSERT INTO SyncConflicts (Uid, TableName, RowUid, Kind, Reason, ServerSeq, OtherUid, CreatedAt, Account) VALUES ($id, $t, $u, 'kept', $r, $s, $o, $at, $a)",
            ("$id", SyncUid.New()), ("$t", table.Name), ("$u", uid), ("$r", "deleted elsewhere; kept for an unsent change of " + heldTable),
            ("$s", deleteSeq), ("$o", heldUid), ("$at", context.Time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)), ("$a", context.Account));
    }

    /// <summary>
    /// After a run: a record kept over a pulled delete either came back (a newer version was pulled: the push restored the
    /// group) or, once nothing under it waits to be sent, takes the delete after all. Either way its <c>kept</c> entry is
    /// settled, so no installation keeps a record the service deleted for good.
    /// </summary>
    public void ReconsiderKept()
    {
        using (var connection = Db.Open(context.ConnectionString))
            if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'kept' AND Dismissed = 0") == 0) return;
        var touched = new Touched();
        Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            var kept = Db.Query(transaction, "SELECT Uid, TableName, RowUid, ServerSeq FROM SyncConflicts WHERE Kind = 'kept' AND Dismissed = 0",
                r => (Id: r.GetString(0), Table: r.GetString(1), Uid: r.GetString(2), Seq: r.IsDBNull(3) ? 0L : r.GetInt64(3)));
            foreach (var k in kept)
            {
                var seq = Db.Query(transaction, "SELECT Seq FROM SyncRowState WHERE TableName = $t AND RowUid = $u", r => (long?)r.GetInt64(0),
                    ("$t", k.Table), ("$u", k.Uid)).FirstOrDefault();
                if (SyncSchema.Find(k.Table) is not { } table || translator.LocalId(table, k.Uid) is not { } localId || seq > k.Seq)
                {
                    Db.Execute(transaction, "UPDATE SyncConflicts SET Kind = 'kept, restored' WHERE Uid = $id", ("$id", k.Id));
                    continue;
                }

                if (HasPendingChange(transaction, table.Name, k.Uid)
                    || Descendants(transaction, translator, table, localId).Any(d => HasPendingChange(transaction, d.Table.Name, d.Uid))) continue;
                DeleteLocal(transaction, translator, table, k.Uid, k.Seq, touched);
                Db.Execute(transaction, "UPDATE SyncConflicts SET Kind = 'kept, then deleted' WHERE Uid = $id", ("$id", k.Id));
                touched.Add(table.Name, k.Uid);
            }
        });
        Notify(touched);
    }

    /// <summary>The live records under a record (parents before children), through each table's parent link (§8.4).</summary>
    private static List<(TableDef Table, string Uid, object LocalId)> Descendants(SqliteTransaction transaction, SyncTranslator translator, TableDef table,
        object localId)
    {
        var result = new List<(TableDef Table, string Uid, object LocalId)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<(TableDef Table, object LocalId)>([(table, localId)]);
        while (queue.TryDequeue(out var at))
            foreach (var child in SyncSchema.Tables.Where(t => t.IsRecord && t.ParentLink is { } link
                                                               && string.Equals(link.Target, at.Table.Name, StringComparison.OrdinalIgnoreCase)))
            {
                if (!translator.Exists(child.Name)) continue;
                var key = SyncTranslator.KeyColumn(child);
                var rows = Db.Query(transaction, $"SELECT {SyncSchema.UidColumn}, {key} FROM {child.Name} WHERE {child.ParentLink!.Name} = $id AND {SyncSchema.UidColumn} IS NOT NULL",
                    r => (Uid: r.GetString(0), Id: r.GetValue(1)), ("$id", at.LocalId));
                foreach (var (rowUid, rowId) in rows)
                {
                    if (!seen.Add(rowUid)) continue;
                    result.Add((child, rowUid, rowId));
                    queue.Enqueue((child, rowId));
                }
            }

        return result;
    }

    /// <summary>
    /// Removes one local record the service will never hold (a duplicate of a row it has, D321), with its bookkeeping, inside the
    /// caller's <c>SyncApplying</c> transaction: no delete marker is written.
    /// </summary>
    internal static void RemoveLocal(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid)
    {
        if (translator.LocalId(table, uid) is { } localId) RemoveRow(transaction, translator, table, uid, localId);
    }

    private static void RemoveRow(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid, object localId)
    {
        SiteGroupRefusals.MoveUp(transaction, table.Name, localId);
        var counted = CountedUnit(transaction, table, uid);
        foreach (var child in SyncSchema.ChildrenOf(table.Name))
            if (translator.Exists(child.Name) && child.ParentColumn is { } fk)
                Db.Execute(transaction, $"DELETE FROM {child.Name} WHERE {fk} = $id", ("$id", localId));
        Db.Execute(transaction, $"DELETE FROM {table.Name} WHERE {SyncSchema.UidColumn} = $u", ("$u", uid));
        RecomputeUnits(transaction, counted, null);
        Forget(transaction, table.Name, uid);
    }

    /// <summary>
    /// Drops the installation's bookkeeping for a record that is gone. Its files are listed for removal after the run
    /// (<see cref="SyncFiles.RemoveOrphans"/>), which removes each one only when no other record names it (§9 item 7).
    /// </summary>
    private static void Forget(SqliteTransaction transaction, string table, string uid)
    {
        Db.Execute(transaction, "DELETE FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));
        Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));
        Db.Execute(transaction, "DELETE FROM SyncUnresolvedLinks WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));
        Db.Execute(transaction, """
            INSERT INTO SyncFileRemovals (LocalPath) SELECT DISTINCT LocalPath FROM SyncAttachments WHERE OwnerUid = $u
            ON CONFLICT (LocalPath) DO NOTHING
            """, ("$u", uid));
        Db.Execute(transaction, "DELETE FROM SyncMergedLinks WHERE RowUid = $u", ("$u", uid));
        Db.Execute(transaction, "DELETE FROM SyncAttachments WHERE OwnerUid = $u", ("$u", uid));
        Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));
    }

    /// <summary>
    /// The end of a scope reset (§6.5): removes every local record that the full pull did not name, children first, except
    /// records with an unsent change, local-only rows and <paramref name="ownUserUid"/>'s account. Returns how many went.
    /// </summary>
    public int RemoveOutsideScope(IReadOnlySet<string> seen, string? ownUserUid)
    {
        var removed = 0;
        var touched = new Touched();
        Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            foreach (var table in SyncPacker.PushOrder.Reverse())
            {
                if (!translator.Exists(table.Name)) continue;
                var localOnly = table.LocalOnlyRows is { } rows ? $" AND NOT ({rows})" : "";
                var candidates = Db.Query(transaction,
                    $"SELECT {SyncSchema.UidColumn}, {SyncTranslator.KeyColumn(table)} FROM {table.Name} WHERE {SyncSchema.UidColumn} IS NOT NULL{localOnly}",
                    r => (Uid: r.GetString(0), Id: r.GetValue(1)));
                foreach (var (uid, id) in candidates)
                {
                    if (seen.Contains(uid) || uid == ownUserUid || HasPendingChange(transaction, table.Name, uid)) continue;
                    RemoveRow(transaction, translator, table, uid, id);
                    touched.Add(table.Name, uid);
                    removed++;
                }
            }
        });
        Notify(touched);
        return removed;
    }

    // ------------------------------------------------------------------ inbox (§6.3 step 3)

    internal static void ToInbox(SqliteTransaction transaction, PulledChange change, string? missingUid) =>
        Db.Execute(transaction, """
                                INSERT INTO SyncInbox (TableName, RowUid, Seq, Payload, Reason, ReceivedAt) VALUES ($t, $u, $s, $p, $r, $at)
                                ON CONFLICT (TableName, RowUid) DO UPDATE SET Seq = excluded.Seq, Payload = excluded.Payload, Reason = excluded.Reason
                                    WHERE excluded.Seq >= SyncInbox.Seq
                                """,
            ("$t", change.Table), ("$u", change.Uid), ("$s", change.Seq), ("$p", JsonSerializer.Serialize(change, Json)),
            ("$r", missingUid is null ? "missing parent" : "missing parent " + missingUid), ("$at", change.ChangedAt.ToString("O", CultureInfo.InvariantCulture)));

    private bool HasInbox()
    {
        using var connection = Db.Open(context.ConnectionString);
        return Db.ScalarLong(connection, "SELECT COUNT(*) FROM SyncInbox") > 0;
    }

    /// <summary>Applies waiting changes whose parent has arrived, in <c>Seq</c> order, until a pass applies none.</summary>
    public void RetryInbox()
    {
        var touched = new Touched();
        Run(transaction =>
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            for (var progress = true; progress;)
            {
                progress = false;
                var waiting = Db.Query(transaction, "SELECT Payload FROM SyncInbox ORDER BY Seq", r => r.GetString(0));
                foreach (var payload in waiting)
                {
                    var change = JsonSerializer.Deserialize<PulledChange>(payload, Json)!;
                    if (SyncSchema.Find(change.Table) is not { } table) continue;
                    if (HasPendingChange(transaction, table.Name, change.Uid))
                    {
                        Db.Execute(transaction, "DELETE FROM SyncInbox WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", change.Uid));
                        continue;
                    }

                    if (Upsert(transaction, translator, table, change.Uid, change.Row ?? new JsonObject(), change.Children, change.Seq,
                            change.ChangedAt, change.ChangedBy) != WriteOutcome.Written) continue;
                    touched.Add(table.Name, change.Uid);
                    Applied++;
                    progress = true;
                }
            }
        });
        Notify(touched);
    }

    // ------------------------------------------------------------------ bookkeeping

    /// <summary>Puts a record the applier changed for sync's own reasons (merged pages) into the outbox, based on <paramref name="baseSeq"/>.</summary>
    public static void Queue(SqliteTransaction transaction, string table, string uid, long baseSeq) =>
        Db.Execute(transaction,
            "INSERT INTO SyncOutbox (TableName, RowUid, ChangedAt, LocalVersion, BaseSeq, State) VALUES ($t, $u, strftime('%Y-%m-%dT%H:%M:%fZ','now'), 1, $s, 'Pending') " +
            "ON CONFLICT (TableName, RowUid) DO UPDATE SET ChangedAt = excluded.ChangedAt, LocalVersion = SyncOutbox.LocalVersion + 1, BaseSeq = excluded.BaseSeq",
            ("$t", table), ("$u", uid), ("$s", baseSeq));

    public static bool HasPendingChange(SqliteTransaction transaction, string table, string uid) =>
        Db.ScalarLong(transaction, """
                                   SELECT EXISTS (SELECT 1 FROM SyncOutbox WHERE TableName = $t AND RowUid = $u)
                                       OR EXISTS (SELECT 1 FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u AND PushedSeq IS NULL)
                                   """, ("$t", table), ("$u", uid)) != 0;

    private static (long? PushedSeq, long? BaseSeq)? Marker(SqliteTransaction transaction, string table, string uid) =>
        Db.Query(transaction, "SELECT PushedSeq, BaseSeq FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u",
                r => ((long?, long?)?)(r.IsDBNull(0) ? null : r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1)), ("$t", table), ("$u", uid))
            .FirstOrDefault();

    public static void SetRowState(SqliteTransaction transaction, string table, string uid, long seq, DateTimeOffset? changedAt, string? changedBy, string? hash) =>
        Db.Execute(transaction, """
                                INSERT INTO SyncRowState (TableName, RowUid, Seq, UpdatedAt, UpdatedBy, AcceptedHash) VALUES ($t, $u, $s, $at, $by, $h)
                                ON CONFLICT (TableName, RowUid) DO UPDATE SET Seq = excluded.Seq, UpdatedAt = excluded.UpdatedAt,
                                    UpdatedBy = excluded.UpdatedBy, AcceptedHash = excluded.AcceptedHash,
                                    SentHere = CASE WHEN SyncRowState.Seq = excluded.Seq THEN SyncRowState.SentHere ELSE 0 END,
                                    SentAccount = CASE WHEN SyncRowState.Seq = excluded.Seq THEN SyncRowState.SentAccount END
                                """,
            ("$t", table), ("$u", uid), ("$s", seq), ("$at", changedAt?.ToString("O", CultureInfo.InvariantCulture)), ("$by", changedBy), ("$h", hash));

    public static string? Hash(SyncTranslator translator, TableDef table, string uid) =>
        translator.Read(table, uid) is { } payload ? SyncPayload.Hash(payload) : null;

    private void Notify(Touched touched)
    {
        if (touched.Uids.Count > 0) context.Notifier.RecordsChanged(touched.Tables, touched.Uids);
    }

    private sealed class Touched
    {
        public HashSet<string> Tables { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Uids { get; } = new(StringComparer.Ordinal);

        public void Add(string table, string uid)
        {
            Tables.Add(table);
            Uids.Add(uid);
        }
    }
}
