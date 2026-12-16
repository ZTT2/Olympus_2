using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;

namespace Olympus_2.Data;

/// <summary>A catalogue column that holds a link to a site or unit: of a record (<paramref name="Root"/> is null) or of a child table of <paramref name="Root"/>.</summary>
public sealed record MergeLink(string Table, string Column, string Target, string? Root, string? ParentColumn)
{
    public override string ToString() => $"{Table}.{Column}";
}

/// <summary>A pair of columns that names any record by kind and Uid (tags, comments, attachments, time, reminders).</summary>
public sealed record MergeTextLink(string Table, string KindColumn, string UidColumn, string? IdColumn);

/// <summary>
/// The links of a merged duplicate (Q72). A site or unit merged into another keeps its row with <c>MergedIntoID</c>; every record
/// that names it is read here as a record of the one it was merged into, while the record itself is not changed: what a signed
/// test was signed on, its hash and what the sync service holds stay exactly as they were.
/// <para>
/// So each installation moves its <b>local</b> link columns (<see cref="Settle"/>, untracked) and writes the Uid the record names in
/// <c>SyncMergedLinks</c>; <c>SyncTranslator</c> puts that Uid back when it reads a record for the service. The linked columns come
/// from the sync catalogue, so a new table that links to Sites or Units is moved without a list to keep.
/// </para>
/// </summary>
public static class MergedLinks
{
    public const string MergedColumn = "MergedIntoID";

    public const string CreateTableSql =
        """
        CREATE TABLE IF NOT EXISTS SyncMergedLinks (
            TableName TEXT NOT NULL, RowUid TEXT NOT NULL, ColumnName TEXT NOT NULL, TargetTable TEXT NOT NULL, OriginalUid TEXT NOT NULL,
            KeptUid TEXT NOT NULL, PRIMARY KEY (TableName, RowUid, ColumnName, OriginalUid))
        """;

    /// <summary>
    /// The merges and archives of sites and units that ended here, undone on this computer or pulled, each by the value that said when it was
    /// done. They are sent with the record (<see cref="EndedState"/>) and kept: after a restore of the service the undo is sent again.
    /// </summary>
    public const string CreateEndedSql =
        """
        CREATE TABLE IF NOT EXISTS SyncEndedStates (TableName TEXT NOT NULL, RowUid TEXT NOT NULL, ColumnName TEXT NOT NULL, Value TEXT NOT NULL,
            PRIMARY KEY (TableName, RowUid, ColumnName, Value))
        """;

    /// <summary>Notes each state that ends, whoever writes it: the person's undo here or the applier with one made elsewhere.</summary>
    public static void EnsureEndedTriggers(SqliteConnection connection)
    {
        foreach (var table in Mergeable)
            foreach (var (when, _) in RecordStates.All.Where(s => Db.HasColumn(connection, table, s.When) && Db.HasColumn(connection, table, SyncSchema.UidColumn)))
                Db.Execute(connection, $"""
                                        CREATE TRIGGER IF NOT EXISTS ended_{table}_{when} AFTER UPDATE OF {when} ON {table}
                                        WHEN OLD.{when} IS NOT NULL AND NEW.{when} IS NULL AND NEW.Uid IS NOT NULL
                                        BEGIN INSERT OR IGNORE INTO SyncEndedStates (TableName, RowUid, ColumnName, Value) VALUES ('{table}', NEW.Uid, '{when}', OLD.{when}); END
                                        """);
    }

    /// <summary>What a change of the record sends: the ended states of each kind it does not have now; null for none.</summary>
    public static IReadOnlyList<EndedState>? EndedOf(SqliteTransaction transaction, string table, string uid, System.Text.Json.Nodes.JsonObject row)
    {
        if (!Mergeable.Contains(table) || !HasTable(transaction, "SyncEndedStates")) return null;
        var ended = Db.Query(transaction, "SELECT ColumnName, Value FROM SyncEndedStates WHERE TableName = $t AND RowUid = $u ORDER BY ColumnName, Value",
            r => new EndedState(r.GetString(0), r.GetString(1)), ("$t", table), ("$u", uid)).Where(e => row[e.Column] is null).ToList();
        return ended.Count == 0 ? null : ended;
    }

    /// <summary>The tables whose records can be merged.</summary>
    public static IReadOnlyList<string> Mergeable { get; } = ["Sites", "Units"];

    /// <summary>Every link column to a site or unit the catalogue lists, records and child tables, without <c>MergedIntoID</c> itself.</summary>
    public static IReadOnlyList<MergeLink> Links { get; } = SyncSchema.Tables.Where(t => !string.Equals(t.Name, "BadgeReaders", StringComparison.Ordinal))   // a right to read badge doses never moves with a merge (Q45)
        .SelectMany(t => t.Columns.Where(c => c.Kind == ColumnKind.Link && c.Target is { } target && Mergeable.Contains(target, StringComparer.OrdinalIgnoreCase)
                                              && !string.Equals(c.Name, MergedColumn, StringComparison.OrdinalIgnoreCase)
                                              && !(t.IsChild && string.Equals(c.Name, t.ParentColumn, StringComparison.OrdinalIgnoreCase)))
            .Select(c => new MergeLink(t.Name, c.Name, SyncSchema.Find(c.Target!)!.Name, t.IsChild ? t.Parent : null, t.IsChild ? t.ParentColumn : null)))
        .ToArray();

    /// <summary>The columns that name a record by its kind and Uid, found in the catalogue by their names.</summary>
    public static IReadOnlyList<MergeTextLink> TextLinks { get; } = SyncSchema.Tables
        .Where(t => t.IsRecord && t.Name != "AuditLog")   // the history stays where it was written; AuditTrail.For reads both
        .Select(t => (Table: t, Uid: t.Column("EntityUid") ?? t.Column("RecordUid"), Kind: t.Column("EntityTable") ?? t.Column("Entity") ?? t.Column("RecordKind")))
        .Where(x => x is { Uid: not null, Kind: not null })
        .Select(x => new MergeTextLink(x.Table.Name, x.Kind!.Name, x.Uid!.Name, x.Table.Column("EntityID")?.Name))
        .ToArray();

    /// <summary>
    /// Tables that hold one record per site or unit (and per the columns listed) without a natural key in the catalogue. When both
    /// records of a merge have one, the kept record's counts and the other one stays with the duplicate, for an undo.
    /// </summary>
    private static readonly Dictionary<string, string[]> OnePer = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DoseSiteNotificationLevels"] = ["ExamType"], ["UnitMapMarkers"] = [], ["VisitReminders"] = ["Scope", "TaskID"], ["Watches"] = ["UserID"],
        ["ResourceShares"] = ["ResourceID"]
    };

    private static string[]? OthersOfKey(MergeLink link)
    {
        if (link.Root is not null) return null;
        if (OnePer.TryGetValue(link.Table, out var own)) return own;
        var key = SyncSchema.Find(link.Table)!.NaturalKey;
        return key is { Count: > 0 } && key.Contains(link.Column, StringComparer.OrdinalIgnoreCase)
            ? key.Where(k => !string.Equals(k, link.Column, StringComparison.OrdinalIgnoreCase)).ToArray()
            : null;
    }

    /// <summary>True when a site or unit on this installation is merged into another, or links of one that was are still moved.</summary>
    public static bool Any(SqliteTransaction transaction) =>
        HasTable(transaction, "SyncMergedLinks")
        && Db.ScalarLong(transaction, "SELECT EXISTS (SELECT 1 FROM Units WHERE MergedIntoID IS NOT NULL) OR EXISTS (SELECT 1 FROM Sites WHERE MergedIntoID IS NOT NULL) " +
                                      "OR EXISTS (SELECT 1 FROM SyncMergedLinks)") != 0;

    private static bool HasTable(SqliteTransaction transaction, string table) => Db.TableExists(transaction.Connection!, table);

    /// <summary>
    /// The row ID of the record <paramref name="id"/> was merged into, through every merge; the ID itself when it was not merged.
    /// Two computers that merged a pair into each other give the one with the lower Uid, on every computer.
    /// </summary>
    public static int Resolve(SqliteTransaction transaction, string table, int id)
    {
        if (!Mergeable.Contains(table)) throw new ArgumentException("Only a site or unit is merged.", nameof(table));
        var seen = new List<int>();
        var at = id;
        while (!seen.Contains(at))
        {
            seen.Add(at);
            if (Db.Query(transaction, $"SELECT k.ID FROM {table} m JOIN {table} k ON k.ID = m.{MergedColumn} WHERE m.ID = $id", r => (int?)r.GetInt32(0), ("$id", at))
                    .FirstOrDefault() is not { } next) return at;
            at = next;
        }

        var ring = seen.SkipWhile(s => s != at).ToList();
        return ring.OrderBy(r => UidOf(transaction, table, r), StringComparer.Ordinal).First();
    }

    internal static string? UidOf(SqliteTransaction transaction, string table, int id) =>
        Db.Query(transaction, $"SELECT {SyncSchema.UidColumn} FROM {table} WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault();

    private static int? IdOf(SqliteTransaction transaction, string table, string uid) =>
        Db.Query(transaction, $"SELECT ID FROM {table} WHERE {SyncSchema.UidColumn} = $u", r => (int?)r.GetInt32(0), ("$u", uid)).FirstOrDefault();

    /// <summary>
    /// The sites of <paramref name="listed"/> that were merged into one of <paramref name="wanted"/>. A dialog shows only the kept site, so a Save that
    /// replaces a list of sites (a client account's, a shared document's) keeps these too: an undo of the merge finds them there.
    /// </summary>
    public static IReadOnlyList<int> MergedSitesOf(SqliteTransaction transaction, IEnumerable<int> listed, IReadOnlyCollection<int> wanted) =>
        listed.Where(id => !wanted.Contains(id) && wanted.Contains(Resolve(transaction, "Sites", id))).ToList();

    // ------------------------------------------------------------------ moving

    /// <summary>
    /// Puts every local link where the merges say: links to a merged record move to the one it was merged into, and links moved by
    /// a merge that was undone move back. Safe to run again at any time. The caller holds <c>SyncApplying</c>
    /// (<see cref="SettleUntracked"/>, or the applier), so nothing is sent: each installation does this for itself. Returns the row
    /// IDs of the units whose tests may have changed.
    /// </summary>
    public static IReadOnlyCollection<int> Settle(SqliteTransaction transaction)
    {
        var units = new HashSet<int>();
        if (!Any(transaction)) return units;
        PutBack(transaction, units);
        var links = Links.Where(l => Db.HasColumn(transaction.Connection!, l.Table, l.Column)).ToList();
        foreach (var target in Mergeable)   // sites first: a floor map must be at the kept site before its markers are judged
        {
            var merged = Db.Query(transaction, $"SELECT ID, {SyncSchema.UidColumn} FROM {target} WHERE {MergedColumn} IS NOT NULL",
                r => (Id: r.GetInt32(0), Uid: r.GetString(1)));
            foreach (var (id, uid) in merged)
            {
                var kept = Resolve(transaction, target, id);
                if (kept == id || UidOf(transaction, target, kept) is not { } keptUid) continue;
                foreach (var link in links.Where(l => l.Target == target)) Move(transaction, link, id, uid, kept, keptUid, units);
                foreach (var link in TextLinks) MoveText(transaction, link, target, uid, kept, keptUid);
                if (target == "Units")
                {
                    units.Add(id);
                    units.Add(kept);
                }
            }
        }

        return units;
    }

    /// <summary><see cref="Settle"/> inside a tracked transaction: the triggers do not see the moved links.</summary>
    public static IReadOnlyCollection<int> SettleUntracked(SqliteTransaction transaction) => Untracked(transaction, () => Settle(transaction));

    /// <summary>Runs <paramref name="work"/> with the change triggers off, in a transaction that tracks everything else.</summary>
    private static T Untracked<T>(SqliteTransaction transaction, Func<T> work)
    {
        var applying = HasTable(transaction, "SyncApplying") && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncApplying") == 0;
        if (applying) Db.Execute(transaction, "INSERT INTO SyncApplying (Id) VALUES (1)");
        try
        {
            return work();
        }
        finally
        {
            if (applying) Db.Execute(transaction, "DELETE FROM SyncApplying");
        }
    }

    /// <summary>Runs <paramref name="work"/> with the change triggers on, inside a transaction that tracks nothing else (the engine's): what it writes is sent.</summary>
    public static void Tracked(SqliteTransaction transaction, Action work)
    {
        var applying = Db.Execute(transaction, "DELETE FROM SyncApplying") > 0;
        try
        {
            work();
        }
        finally
        {
            if (applying) Db.Execute(transaction, "INSERT INTO SyncApplying (Id) VALUES (1)");
        }
    }

    private static void Move(SqliteTransaction transaction, MergeLink link, int from, string fromUid, int to, string toUid, HashSet<int> units)
    {
        var rows = RowsAt(transaction, link, from);
        if (rows.Count == 0) return;
        var others = OthersOfKey(link);
        foreach (var (rowId, ownerUid) in rows)
        {
            if (others is not null && KeptHasOne(transaction, link, others, rowId, to)) continue;   // the kept record's own one counts
            if (link.Table == "UnitMapMarkers" && !OnItsSite(transaction, rowId, to)) continue;      // the other site's floor map
            // A pair that is there already (an account's site, a task's unit) stays as it is: the kept record is in the list.
            if (Db.Execute(transaction, $"UPDATE OR IGNORE {link.Table} SET {link.Column} = $to WHERE rowid = $row", ("$to", to), ("$row", rowId)) == 0) continue;
            // A record's own column names one record: an older note about it (the link was changed here since) no longer holds.
            if (link.Root is null) Forget(transaction, link.Table, ownerUid, [link.Column]);
            Remember(transaction, link.Table, ownerUid, link.Column, link.Target, fromUid, toUid);
        }

        if (link.Target == "Units") units.Add(to);
    }

    /// <summary>The rows whose link is <paramref name="id"/>, with the Uid of the record each one belongs to.</summary>
    private static List<(long RowId, string OwnerUid)> RowsAt(SqliteTransaction transaction, MergeLink link, int id)
    {
        var sql = link.Root is null
            ? $"SELECT t.rowid, t.{SyncSchema.UidColumn} FROM {link.Table} t WHERE CAST(t.{link.Column} AS INTEGER) = $id AND t.{SyncSchema.UidColumn} IS NOT NULL"
            : $"SELECT t.rowid, o.{SyncSchema.UidColumn} FROM {link.Table} t JOIN {link.Root} o ON o.{KeyOf(link.Root)} = t.{link.ParentColumn} " +
              $"WHERE CAST(t.{link.Column} AS INTEGER) = $id AND o.{SyncSchema.UidColumn} IS NOT NULL";
        return Db.Query(transaction, sql, r => (r.GetInt64(0), r.GetString(1)), ("$id", id));
    }

    private static string KeyOf(string table) => SyncSchema.Find(table)!.LocalKeyColumn ?? "rowid";

    private static bool KeptHasOne(SqliteTransaction transaction, MergeLink link, string[] others, long rowId, int kept)
    {
        var same = string.Concat(others.Select(o => $" AND IFNULL(LOWER(k.{o}), '') = IFNULL(LOWER(t.{o}), '')"));
        return Db.ScalarLong(transaction, $"SELECT COUNT(*) FROM {link.Table} t JOIN {link.Table} k ON CAST(k.{link.Column} AS INTEGER) = $kept{same} WHERE t.rowid = $row",
            ("$kept", kept), ("$row", rowId)) > 0;
    }

    private static bool OnItsSite(SqliteTransaction transaction, long markerRowId, int unitId) =>
        Db.ScalarLong(transaction, """
                                   SELECT COUNT(*) FROM UnitMapMarkers m JOIN SiteFloorMaps f ON f.ID = m.FloorMapID
                                   JOIN Units u ON u.ID = $unit AND CAST(u.SiteID AS INTEGER) = f.SiteID WHERE m.rowid = $row
                                   """, ("$unit", unitId), ("$row", markerRowId)) > 0;

    private static void MoveText(SqliteTransaction transaction, MergeTextLink link, string target, string fromUid, int to, string toUid)
    {
        if (!Db.HasColumn(transaction.Connection!, link.Table, link.UidColumn)) return;
        var tags = link.Table == "RecordTags";
        var rows = Db.Query(transaction, $"SELECT t.rowid, t.{SyncSchema.UidColumn} FROM {link.Table} t WHERE t.{link.UidColumn} = $u AND t.{SyncSchema.UidColumn} IS NOT NULL" +
                                         // A tag the kept record has already stays with the duplicate, so it shows once.
                                         (tags ? " AND NOT EXISTS (SELECT 1 FROM RecordTags k WHERE k.EntityUid = $k AND k.Tag = t.Tag COLLATE NOCASE)" : ""),
            r => (RowId: r.GetInt64(0), Uid: r.GetString(1)), tags ? [("$u", fromUid), ("$k", toUid)] : [("$u", fromUid)]);
        foreach (var (rowId, uid) in rows)
        {
            PointText(transaction, link, rowId, to, toUid);
            Remember(transaction, link.Table, uid, link.UidColumn, target, fromUid, toUid);
        }
    }

    private static void PointText(SqliteTransaction transaction, MergeTextLink link, long rowId, int id, string uid)
    {
        Db.Execute(transaction, $"UPDATE {link.Table} SET {link.UidColumn} = $u WHERE rowid = $row", ("$u", uid), ("$row", rowId));
        if (link.IdColumn is { } idColumn)
            Db.Execute(transaction, $"UPDATE {link.Table} SET {idColumn} = $id WHERE rowid = $row", ("$id", id.ToString(CultureInfo.InvariantCulture)), ("$row", rowId));
    }

    private static void Remember(SqliteTransaction transaction, string table, string rowUid, string column, string target, string originalUid, string keptUid) =>
        Db.Execute(transaction, """
                                INSERT INTO SyncMergedLinks (TableName, RowUid, ColumnName, TargetTable, OriginalUid, KeptUid) VALUES ($t, $r, $c, $tt, $o, $k)
                                ON CONFLICT (TableName, RowUid, ColumnName, OriginalUid) DO UPDATE SET KeptUid = excluded.KeptUid
                                """, ("$t", table), ("$r", rowUid), ("$c", column), ("$tt", target), ("$o", originalUid), ("$k", keptUid));

    /// <summary>Links of a merge that was undone or now leads to another record: each one goes to where its own record leads today.</summary>
    private static void PutBack(SqliteTransaction transaction, HashSet<int> units, Func<(string Target, string OriginalUid, string KeptUid), bool>? release = null)
    {
        foreach (var entry in Db.Query(transaction, "SELECT TableName, RowUid, ColumnName, TargetTable, OriginalUid, KeptUid FROM SyncMergedLinks",
                     r => (Table: r.GetString(0), RowUid: r.GetString(1), Column: r.GetString(2), Target: r.GetString(3), Original: r.GetString(4), Kept: r.GetString(5))))
        {
            if (!Mergeable.Contains(entry.Target)) continue;
            var original = IdOf(transaction, entry.Target, entry.Original);
            var releasing = release?.Invoke((entry.Target, entry.Original, entry.Kept)) == true;
            if (release is not null && !releasing) continue;
            var leads = original is not { } o ? (int?)null : releasing ? o : Resolve(transaction, entry.Target, o);
            var leadsUid = leads is { } l ? UidOf(transaction, entry.Target, l) : null;
            if (leadsUid == entry.Kept) continue;
            if (leads is { } to && IdOf(transaction, entry.Target, entry.Kept) is { } from)
            {
                if (TextLinks.FirstOrDefault(t => t.Table == entry.Table && t.UidColumn == entry.Column) is { } text)
                {
                    foreach (var row in Db.Query(transaction, $"SELECT rowid FROM {text.Table} WHERE {SyncSchema.UidColumn} = $r AND {text.UidColumn} = $k",
                                 r => r.GetInt64(0), ("$r", entry.RowUid), ("$k", entry.Kept)))
                        PointText(transaction, text, row, to, leadsUid!);
                }
                else if (Links.FirstOrDefault(x => x.Table == entry.Table && x.Column == entry.Column) is { } link)
                {
                    foreach (var (row, _) in RowsAt(transaction, link, from).Where(x => x.OwnerUid == entry.RowUid))
                        Db.Execute(transaction, $"UPDATE OR IGNORE {link.Table} SET {link.Column} = $to WHERE rowid = $row", ("$to", to), ("$row", row));
                }

                if (entry.Target == "Units")
                {
                    units.Add(from);
                    units.Add(to);
                }
            }

            if (leads is null || leadsUid == entry.Original)
                Db.Execute(transaction, "DELETE FROM SyncMergedLinks WHERE TableName = $t AND RowUid = $r AND ColumnName = $c AND OriginalUid = $o",
                    ("$t", entry.Table), ("$r", entry.RowUid), ("$c", entry.Column), ("$o", entry.Original));
            else
                Db.Execute(transaction, "UPDATE SyncMergedLinks SET KeptUid = $k WHERE TableName = $t AND RowUid = $r AND ColumnName = $c AND OriginalUid = $o",
                    ("$t", entry.Table), ("$r", entry.RowUid), ("$c", entry.Column), ("$o", entry.Original), ("$k", leadsUid));
        }
    }

    /// <summary>
    /// Before a site or unit is removed here by a delete from the sync service: links that only stand at it through a merge go back
    /// to the record they name, so the delete takes no other record's history along.
    /// </summary>
    public static void Release(SqliteTransaction transaction, string table, string uid)
    {
        if (!Mergeable.Contains(table) || !Any(transaction)) return;
        PutBack(transaction, [], x => x.Target == table && (x.KeptUid == uid || x.OriginalUid == uid));
        // The duplicate stands on its own again once the record it was merged into is gone.
        Db.Execute(transaction, $"UPDATE {table} SET {MergedColumn} = NULL WHERE {MergedColumn} = (SELECT ID FROM {table} WHERE {SyncSchema.UidColumn} = $u)", ("$u", uid));
    }

    // ------------------------------------------------------------------ for the translator

    /// <summary>The Uids a record names where its local links were moved: by table and column, the kept record's Uid and the one named.</summary>
    public static ILookup<(string Table, string Column), (string Target, string KeptUid, string OriginalUid)> Of(SqliteTransaction transaction, string rowUid) =>
        Db.Query(transaction, "SELECT TableName, ColumnName, TargetTable, KeptUid, OriginalUid FROM SyncMergedLinks WHERE RowUid = $u ORDER BY OriginalUid",
                r => (Key: (r.GetString(0), r.GetString(1)), Value: (r.GetString(2), r.GetString(3), r.GetString(4))), ("$u", rowUid))
            .ToLookup(x => x.Key, x => x.Value);

    /// <summary>A pulled version of the record replaces its links: what was remembered for the columns it carries no longer holds.</summary>
    public static void Forget(SqliteTransaction transaction, string table, string rowUid, IEnumerable<string> columns)
    {
        foreach (var column in columns)
            Db.Execute(transaction, "DELETE FROM SyncMergedLinks WHERE TableName = $t AND RowUid = $r AND ColumnName = $c", ("$t", table), ("$r", rowUid), ("$c", column));
    }

    /// <summary>The merged records whose history is read with the record <paramref name="id"/>: those merged into it, and into those.</summary>
    public static List<int> MergedInto(SqliteConnection connection, string table, int id)
    {
        if (!Mergeable.Contains(table)) return [];
        return Db.Query(connection, $"""
                                     WITH RECURSIVE m(ID) AS (SELECT ID FROM {table} WHERE {MergedColumn} = $id
                                         UNION SELECT t.ID FROM {table} t JOIN m ON t.{MergedColumn} = m.ID)
                                     SELECT ID FROM m WHERE ID <> $id ORDER BY ID
                                     """, r => r.GetInt32(0), ("$id", id));
    }
}
