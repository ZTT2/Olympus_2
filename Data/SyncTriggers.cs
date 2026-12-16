using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;

namespace Olympus_2.Data;

/// <summary>
/// The change-tracking triggers (design OLY-19 §5.1, architecture D146), generated from <see cref="SyncSchema"/>, so a
/// table added to the catalogue is tracked without hand-written SQL. Per record table: <c>sync_&lt;T&gt;_ai</c> (fill the
/// Uid, clear a delete marker for it (rule M2), queue the record), <c>sync_&lt;T&gt;_au</c> (queue it when a synced column
/// really changed), <c>sync_&lt;T&gt;_ad</c> (drop it from the outbox; leave a delete marker when the server knows it, rule
/// M1), <c>sync_&lt;T&gt;_af</c> (register a changed file path). An aggregate child queues its root. Nothing is queued
/// while <c>SyncApplying</c> holds a row (the applier, the start-up data fixes) or for a local-only row
/// (<see cref="TableDef.LocalOnlyRows"/>, synced keys of group E, and the audit entries of local-only rows; rev. 2 P4).
/// File paths inside JSON (<see cref="ColumnKind.JsonPaths"/>) are registered by <c>SyncAttachmentHasher</c>.
/// </summary>
public static class SyncTriggers
{
    /// <summary>Every generated trigger's name starts with this; <see cref="Install"/> drops every trigger that does.</summary>
    public const string Prefix = "sync_";

    /// <summary>The UTC time with milliseconds, from SQLite itself (no app clock: any tool that writes the file is tracked).</summary>
    private const string Now = "strftime('%Y-%m-%dT%H:%M:%fZ','now')";

    private const string NotApplying = "NOT EXISTS (SELECT 1 FROM SyncApplying)";

    /// <summary>
    /// Drops and recreates every <c>sync_*</c> trigger when the generated set differs from the installed one (catalogue or
    /// generator changed, a table added, or a trigger lost with a table rebuild); returns how many it created (0: up to
    /// date). Runs last in <see cref="SyncStore.EnsureSchema(SqliteConnection)"/>; call it again after any table rebuild
    /// or column rename (CODEBASE §14.3).
    /// </summary>
    public static int Install(SqliteConnection connection, bool force = false)
    {
        var triggers = Generate(connection);
        var signature = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n;\n", triggers.Select(t => t.Sql)))));
        var installed = Installed(connection);
        if (!force && installed.Count == triggers.Count && SyncStore.GetState(connection, SyncStore.TriggersKey) == signature) return 0;

        using var transaction = Db.BeginWrite(connection);
        foreach (var name in installed) Db.Execute(transaction, $"DROP TRIGGER IF EXISTS \"{name}\"");
        foreach (var (_, sql) in triggers) Db.Execute(transaction, sql);
        SyncStore.SetState(transaction, SyncStore.TriggersKey, signature);
        transaction.Commit();
        return triggers.Count;
    }

    /// <summary>
    /// Drops every <c>sync_*</c> trigger. SQLite refuses to drop or rename a column a trigger names, so a schema change of that
    /// kind (a rebuild, a test that makes an older schema) drops them first; the next <see cref="Install"/> (start-up)
    /// recreates them. Returns how many it dropped.
    /// </summary>
    public static int DropAll(SqliteConnection connection)
    {
        var installed = Installed(connection);
        foreach (var name in installed) Db.Execute(connection, $"DROP TRIGGER IF EXISTS \"{name}\"");
        return installed.Count;
    }

    /// <summary>The names of the installed <c>sync_*</c> triggers.</summary>
    public static List<string> Installed(SqliteConnection connection) =>
        Db.Query(connection, "SELECT name FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'sync\\_%' ESCAPE '\\' ORDER BY name",
            r => r.GetString(0));

    /// <summary>The triggers for the catalogue tables this database has, in a fixed order.</summary>
    public static IReadOnlyList<(string Name, string Sql)> Generate(SqliteConnection connection)
    {
        var columns = SyncSchema.Tables.Where(t => Db.TableExists(connection, t.Name))
            .ToDictionary(t => t.Name, t => Db.Query(connection, $"PRAGMA table_info({t.Name})", r => r.GetString(1))
                .ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        var result = new List<(string, string)>();
        foreach (var table in SyncSchema.Tables)
        {
            if (!columns.TryGetValue(table.Name, out var has)) continue;
            if (table.IsRecord) Root(table, has, columns, result);
            else if (table.Parent is { } parent && columns.TryGetValue(parent, out var parentHas) && parentHas.Contains(SyncSchema.UidColumn))
                Child(table, SyncSchema.Find(parent)!, has, result);
        }

        return result;
    }

    // ------------------------------------------------------------------ record tables

    private static void Root(TableDef t, HashSet<string> has, Dictionary<string, HashSet<string>> all, List<(string, string)> result)
    {
        if (!has.Contains(SyncSchema.UidColumn)) return;
        var fillsUid = !t.UidBeforeSync;
        var local = LocalPredicate(t);
        var tracked = local != "1 = 1";
        if (!fillsUid && !tracked) return;   // wholly local and its Uid comes from the app: nothing to do

        var row = $"(SELECT {SyncSchema.UidColumn} FROM {t.Name} WHERE rowid = NEW.rowid)";
        var keep = NotLocal(t.Name, local, "NEW.rowid");
        var insert = new List<string>();
        if (fillsUid) insert.Add($"UPDATE {t.Name} SET {SyncSchema.UidColumn} = lower(hex(randomblob(16))) WHERE rowid = NEW.rowid AND {SyncSchema.UidColumn} IS NULL;");
        if (tracked)
        {
            insert.Add($"DELETE FROM SyncDeleteMarkers WHERE TableName = '{t.Name}' AND RowUid = {row} AND {NotApplying};");
            insert.Add(Queue(t.Name, $"(SELECT {SyncSchema.UidColumn} AS Uid FROM {t.Name} WHERE rowid = NEW.rowid) x", "x.Uid", $"{NotApplying} AND {keep}"));
        }

        var paths = Present(t.Columns.Where(c => c.Kind == ColumnKind.Path), has);
        if (tracked) insert.AddRange(paths.Select(p => Register(t.Name, t.Name, p, $"(SELECT {SyncSchema.UidColumn} AS Uid, {p} AS P FROM {t.Name} WHERE rowid = NEW.rowid) x", keep)));
        result.Add(($"{Prefix}{t.Name}_ai", Trigger($"{Prefix}{t.Name}_ai", "AFTER INSERT", t.Name, null, insert)));
        if (!tracked) return;

        var synced = Present(t.Columns.Where(Synced), has);
        if (synced.Count > 0)
            result.Add(($"{Prefix}{t.Name}_au", Trigger($"{Prefix}{t.Name}_au", $"AFTER UPDATE OF {string.Join(", ", synced)}", t.Name,
                $"{NotApplying} AND ({Changed(synced)})",
                [Queue(t.Name, $"(SELECT {SyncSchema.UidColumn} AS Uid FROM {t.Name} WHERE rowid = NEW.rowid) x", "x.Uid", keep)])));
        if (paths.Count > 0)
            result.Add(($"{Prefix}{t.Name}_af", Trigger($"{Prefix}{t.Name}_af", $"AFTER UPDATE OF {string.Join(", ", paths)}", t.Name,
                Changed(paths), paths.Select(p => Register(t.Name, t.Name, p,
                    $"(SELECT {SyncSchema.UidColumn} AS Uid, {p} AS P FROM {t.Name} WHERE rowid = NEW.rowid) x", keep)).ToList())));

        var (parentTable, parentColumn) = DeleteParent(t, has);
        var parentUid = "NULL";
        if (parentTable is not null && all.TryGetValue(parentTable, out var parentHas) && parentHas.Contains(SyncSchema.UidColumn))
        {
            var key = SyncSchema.Find(parentTable)!.LocalKeyColumn ?? "rowid";
            parentUid = $"COALESCE((SELECT {SyncSchema.UidColumn} FROM {parentTable} WHERE {key} = OLD.{parentColumn}), " +
                        $"(SELECT RowUid FROM SyncDeleteMarkers WHERE TableName = '{parentTable}' AND LocalRowId = OLD.{parentColumn} ORDER BY DeletedAt DESC LIMIT 1))";
        }
        else parentTable = null;

        result.Add(($"{Prefix}{t.Name}_ad", Trigger($"{Prefix}{t.Name}_ad", "AFTER DELETE", t.Name, NotApplying,
        [
            $"DELETE FROM SyncOutbox WHERE TableName = '{t.Name}' AND RowUid = OLD.{SyncSchema.UidColumn};",
            $"""
             INSERT INTO SyncDeleteMarkers (TableName, RowUid, LocalRowId, ParentTable, ParentUid, DeletedAt, BaseSeq, Account)
             SELECT '{t.Name}', OLD.{SyncSchema.UidColumn}, OLD.rowid, {(parentTable is null ? "NULL" : $"'{parentTable}'")}, {parentUid}, {Now}, s.Seq, {SessionAccount}
             FROM SyncRowState s WHERE s.TableName = '{t.Name}' AND s.RowUid = OLD.{SyncSchema.UidColumn}
             ON CONFLICT (TableName, RowUid) DO UPDATE SET LocalRowId = excluded.LocalRowId, ParentTable = excluded.ParentTable,
                 ParentUid = excluded.ParentUid, DeletedAt = excluded.DeletedAt, BaseSeq = excluded.BaseSeq, PushedSeq = NULL,
                 Account = COALESCE(excluded.Account, SyncDeleteMarkers.Account);
             """
        ])));
    }

    // ------------------------------------------------------------------ aggregate children

    private static void Child(TableDef c, TableDef root, HashSet<string> has, List<(string, string)> result)
    {
        var local = LocalPredicate(root);
        if (local == "1 = 1" || c.ParentColumn is not { } fk || !has.Contains(fk)) return;
        var key = root.LocalKeyColumn ?? "rowid";
        string Owner(string fkValue) => $"(SELECT r.{SyncSchema.UidColumn} AS Uid, r.rowid AS RowId FROM {root.Name} r WHERE r.{key} = {fkValue}) x";
        var keep = NotLocal(root.Name, local, "x.RowId");
        var paths = Present(c.Columns.Where(col => col.Kind == ColumnKind.Path), has);

        var insert = new List<string> { Queue(root.Name, Owner($"NEW.{fk}"), "x.Uid", $"{NotApplying} AND {keep}") };
        insert.AddRange(paths.Select(p => Register(c.Name, root.Name, p,
            $"(SELECT r.{SyncSchema.UidColumn} AS Uid, r.rowid AS RowId, NEW.{p} AS P FROM {root.Name} r WHERE r.{key} = NEW.{fk}) x", keep)));
        result.Add(($"{Prefix}{c.Name}_ai", Trigger($"{Prefix}{c.Name}_ai", "AFTER INSERT", c.Name, null, insert)));

        var synced = Present(c.Columns.Where(Synced), has);
        if (synced.Count > 0)
        {
            var update = new List<string> { Queue(root.Name, Owner($"NEW.{fk}"), "x.Uid", keep) };
            update.Add(Queue(root.Name, Owner($"OLD.{fk}"), "x.Uid", $"OLD.{fk} IS NOT NEW.{fk} AND {keep}"));   // moved to another root
            result.Add(($"{Prefix}{c.Name}_au", Trigger($"{Prefix}{c.Name}_au", $"AFTER UPDATE OF {string.Join(", ", synced)}", c.Name,
                $"{NotApplying} AND ({Changed(synced)})", update)));
        }

        if (paths.Count > 0)
            result.Add(($"{Prefix}{c.Name}_af", Trigger($"{Prefix}{c.Name}_af", $"AFTER UPDATE OF {string.Join(", ", paths)}", c.Name,
                Changed(paths), paths.Select(p => Register(c.Name, root.Name, p,
                    $"(SELECT r.{SyncSchema.UidColumn} AS Uid, r.rowid AS RowId, NEW.{p} AS P FROM {root.Name} r WHERE r.{key} = NEW.{fk}) x", keep)).ToList())));

        // The root may already be gone (children deleted after it): then there is nothing to queue.
        result.Add(($"{Prefix}{c.Name}_ad", Trigger($"{Prefix}{c.Name}_ad", "AFTER DELETE", c.Name, NotApplying,
            [Queue(root.Name, Owner($"OLD.{fk}"), "x.Uid", keep)])));
    }

    // ------------------------------------------------------------------ pieces

    /// <summary>Columns whose change is a change of the record: everything sent on the wire.</summary>
    private static bool Synced(ColumnDef c) =>
        c.Kind is ColumnKind.Synced or ColumnKind.Link or ColumnKind.EmbeddedLink or ColumnKind.Path or ColumnKind.JsonPaths;

    private static List<string> Present(IEnumerable<ColumnDef> columns, HashSet<string> has) =>
        columns.Where(c => has.Contains(c.Name)).Select(c => c.Name).ToList();

    private static string Changed(IEnumerable<string> columns) => string.Join(" OR ", columns.Select(c => $"OLD.{c} IS NOT NEW.{c}"));

    /// <summary>The SQL condition (over the table's own columns) that makes a row local-only, or null.</summary>
    internal static string? LocalPredicate(TableDef t)
    {
        var parts = new List<string>();
        if (t.LocalOnlyRows is { } rows) parts.Add(rows);
        if (t.SyncedKeys is { Count: > 0 } keys && t.LocalKeyColumn is { } keyColumn)
            parts.Add($"{keyColumn} NOT IN ({string.Join(", ", keys.Select(k => $"'{k.Replace("'", "''")}'"))})");
        if (t.Name == "AuditLog") parts.AddRange(LocalAuditEntries());
        if (parts.Contains("1 = 1")) return "1 = 1";
        return parts.Count == 0 ? null : string.Join(" OR ", parts.Select(p => $"({p})"));
    }

    /// <summary>
    /// rev. 2 P4: an audit entry about a local-only row stays local. A wholly local table's entries always do; for a table
    /// with local-only rows, an entry stays local unless its row is known to sync (queued, accepted, or there and not local).
    /// </summary>
    private static IEnumerable<string> LocalAuditEntries()
    {
        foreach (var (entity, tableName) in SyncSchema.AuditEntities.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            var table = SyncSchema.Find(tableName);
            if (table?.LocalOnlyRows is not { } rows) continue;
            if (rows == "1 = 1") { yield return $"Entity = '{entity}'"; continue; }
            yield return $"Entity = '{entity}' AND NOT (" +
                         $"EXISTS (SELECT 1 FROM SyncOutbox o WHERE o.TableName = '{tableName}' AND o.RowUid = AuditLog.EntityUid) OR " +
                         $"EXISTS (SELECT 1 FROM SyncRowState s WHERE s.TableName = '{tableName}' AND s.RowUid = AuditLog.EntityUid) OR " +
                         $"EXISTS (SELECT 1 FROM {tableName} WHERE {SyncSchema.UidColumn} = AuditLog.EntityUid AND NOT ({rows})))";
        }
    }

    private static string NotLocal(string table, string? predicate, string rowId) =>
        predicate is null ? "1" : $"NOT EXISTS (SELECT 1 FROM {table} WHERE rowid = {rowId} AND ({predicate}))";

    /// <summary>
    /// The record a delete marker names as its parent, for delete groups (§8.4): the first hop of the site path, else the
    /// first required link to another record table. Taken from the deleted row's own key (<c>OLD.&lt;fk&gt;</c>, §5.1).
    /// </summary>
    internal static (string? Table, string? Column) DeleteParent(TableDef t, HashSet<string>? has = null)
    {
        var link = t.ParentLink;   // one rule for the triggers and the sync service (TableDef.ParentLink)
        if (link is null || (has is not null && !has.Contains(link.Name))) return (null, null);
        return (SyncSchema.Find(link.Target!)?.Name, link.Name);
    }

    /// <summary>The account signed in here (D192), stamped on every outbox row and delete marker: a run pushes only its own.</summary>
    private const string SessionAccount = "(SELECT Account FROM SyncSession WHERE Id = 1)";

    /// <summary>
    /// Upserts the outbox row of <paramref name="table"/>'s record whose Uid is <paramref name="uid"/> in <paramref name="from"/>.
    /// An edit of a record held back as a duplicate, or for its number (Q93), sends it again (the user renamed it, OLY-19 §8.5, 3b),
    /// and so does an edit of one held back as "upgrade required" (an older app wrote it; the edit is made by the app that runs now, D335). Other
    /// holds stay.
    /// </summary>
    private static string Queue(string table, string from, string uid, string condition) => $"""
        INSERT INTO SyncOutbox (TableName, RowUid, ChangedAt, LocalVersion, BaseSeq, State, Account)
        SELECT '{table}', {uid}, {Now}, 1, (SELECT s.Seq FROM SyncRowState s WHERE s.TableName = '{table}' AND s.RowUid = {uid}), 'Pending', {SessionAccount}
        FROM {from} WHERE {uid} IS NOT NULL AND {condition}
        ON CONFLICT (TableName, RowUid) DO UPDATE SET ChangedAt = excluded.ChangedAt, LocalVersion = SyncOutbox.LocalVersion + 1,
            Account = COALESCE(excluded.Account, SyncOutbox.Account),
            State = CASE WHEN SyncOutbox.BlockReason IN ('{ChangeReason.Duplicate}', '{ChangeReason.NumberTooHigh}', '{ChangeReason.UpgradeRequired}') THEN 'Pending' ELSE SyncOutbox.State END,
            BlockReason = CASE WHEN SyncOutbox.BlockReason IN ('{ChangeReason.Duplicate}', '{ChangeReason.NumberTooHigh}', '{ChangeReason.UpgradeRequired}') THEN NULL ELSE SyncOutbox.BlockReason END;
        """;

    /// <summary>Registers a file path in <c>SyncAttachments</c> (hashed later by <c>SyncAttachmentHasher</c>; §9).</summary>
    private static string Register(string ownerTable, string rootTable, string column, string from, string keep) => $"""
        INSERT INTO SyncAttachments (Uid, OwnerTable, OwnerUid, ColumnName, LocalPath, State)
        SELECT lower(hex(randomblob(16))), '{ownerTable}', x.Uid, '{column}', x.P, 'Present'
        FROM {from} WHERE x.Uid IS NOT NULL AND x.P IS NOT NULL AND x.P <> '' AND {keep}
        ON CONFLICT (OwnerTable, OwnerUid, ColumnName, LocalPath) DO NOTHING;
        """;

    private static string Trigger(string name, string when, string table, string? condition, IReadOnlyList<string> body) =>
        $"CREATE TRIGGER {name} {when} ON {table}{(condition is null ? "" : $" WHEN {condition}")}\nBEGIN\n{string.Join("\n", body)}\nEND";
}
