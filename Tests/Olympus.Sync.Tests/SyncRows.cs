using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus.Sync.Tests;

/// <summary>Raw rows for the catalogue-driven tests (design §16.2: "values from a small per-table factory").</summary>
internal static class SyncRows
{
    private static int counter;

    /// <summary>The installed columns of a table: name, declared type, NOT NULL, has a default, part of the primary key.</summary>
    public static List<(string Name, string Type, bool NotNull, bool HasDefault, bool Key)> Columns(SqliteConnection c, string table) =>
        Db.Query(c, $"PRAGMA table_info({table})", Column);

    private static List<(string Name, string Type, bool NotNull, bool HasDefault, bool Key)> Columns(SqliteTransaction t, string table) =>
        Db.Query(t, $"PRAGMA table_info({table})", Column);

    private static (string, string, bool, bool, bool) Column(SqliteDataReader r) =>
        (r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2).ToUpperInvariant(), r.GetInt32(3) == 1, !r.IsDBNull(4), r.GetInt32(5) > 0);

    /// <summary>A value of the column's type that no other call returns.</summary>
    public static object Fresh(string type)
    {
        var n = Interlocked.Increment(ref counter);
        return type.Contains("INT") ? 100_000 + n : type.Contains("REAL") || type.Contains("FLOA") || type.Contains("DOUB") ? n + 0.5 : $"v{n:D6}";
    }

    /// <summary>Inserts a row without a Uid and returns its rowid. <paramref name="values"/> override the generated ones.</summary>
    public static long Insert(SqliteConnection c, TableDef table, IDictionary<string, object?>? values = null) => Insert(c, null, table, values);

    /// <summary>The same inside a transaction.</summary>
    public static long Insert(SqliteTransaction t, TableDef table, IDictionary<string, object?>? values = null) => Insert(t.Connection!, t, table, values);

    private static long Insert(SqliteConnection c, SqliteTransaction? t, TableDef table, IDictionary<string, object?>? values)
    {
        var given = new Dictionary<string, object?>(values ?? new Dictionary<string, object?>(), StringComparer.OrdinalIgnoreCase);
        if (table.Name == "AppSettings" && !given.ContainsKey("Key"))
        {
            given["Key"] = table.SyncedKeys![0];   // a synced key (group E); one row per key
            var clear = "DELETE FROM AppSettings WHERE Key = $k";
            if (t is null) Db.Execute(c, clear, ("$k", given["Key"])); else Db.Execute(t, clear, ("$k", given["Key"]));
        }
        var columns = t is null ? Columns(c, table.Name) : Columns(t, table.Name);
        if (columns.Any(x => x.Name == SyncSchema.UidColumn && x.NotNull) && !given.ContainsKey(SyncSchema.UidColumn))
            given[SyncSchema.UidColumn] = SyncUid.New();   // a table whose Uid the app supplies
        foreach (var (from, target, to) in ForeignKeys(c, t, table.Name))   // the connection enforces REFERENCES
        {
            if (given.ContainsKey(from)) continue;
            var existing = Read(c, t, $"SELECT {to} FROM {target} LIMIT 1");
            if (existing is null && SyncSchema.Find(target) is { } parentTable)
                existing = Read(c, t, $"SELECT {to} FROM {target} WHERE rowid = {Insert(c, t, parentTable, null)}");
            given[from] = existing;
        }
        var rowIdKey = columns.Count(x => x.Key) == 1 ? columns.Single(x => x.Key) : default;
        var names = new List<string>();
        var parameters = new List<(string, object?)>();
        foreach (var col in columns)
        {
            if (string.Equals(col.Name, SyncSchema.UidColumn, StringComparison.OrdinalIgnoreCase) && !given.ContainsKey(col.Name)) continue;
            object? value;
            if (given.TryGetValue(col.Name, out var v)) value = v;
            else if (col.Key && col.Name == rowIdKey.Name && col.Type.Contains("INT")) continue;   // the rowid
            else if (col.HasDefault && !col.Key) continue;
            else value = Fresh(col.Type);
            names.Add(col.Name);
            parameters.Add(($"$p{names.Count}", value));
        }

        var sql = $"INSERT INTO {table.Name} ({string.Join(", ", names)}) VALUES ({string.Join(", ", parameters.Select(p => p.Item1))})";
        return t is null ? Db.Insert(c, sql, parameters.ToArray()) : Db.Insert(t, sql, parameters.ToArray());
    }

    /// <summary>The table's <c>REFERENCES</c> clauses: column, target table, target column.</summary>
    public static List<(string From, string Table, string To)> ForeignKeys(SqliteConnection c, SqliteTransaction? t, string table)
    {
        Func<SqliteDataReader, (string, string, string)> map = r => (r.GetString(3), r.GetString(2), r.IsDBNull(4) ? "rowid" : r.GetString(4));
        var sql = $"PRAGMA foreign_key_list({table})";
        return t is null ? Db.Query(c, sql, map) : Db.Query(t, sql, map);
    }

    private static object? Read(SqliteConnection c, SqliteTransaction? t, string sql) =>
        (t is null ? Db.Query(c, sql, r => r.GetValue(0)) : Db.Query(t, sql, r => r.GetValue(0))).FirstOrDefault();

    public static string Uid(SqliteConnection c, string table, long rowId) =>
        Db.Query(c, $"SELECT Uid FROM {table} WHERE rowid = $r", r => r.GetString(0), ("$r", rowId)).Single();

    public static object Key(SqliteConnection c, TableDef table, long rowId) =>
        Db.Query(c, $"SELECT {table.LocalKeyColumn ?? "rowid"} FROM {table.Name} WHERE rowid = $r", r => r.GetValue(0), ("$r", rowId)).Single();

    public static long Outbox(SqliteConnection c, string? table = null) =>
        Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncOutbox WHERE $t IS NULL OR TableName = $t", ("$t", table));

    public static void Accept(SqliteConnection c, string table, string uid, long seq) =>
        Db.Execute(c, "INSERT OR REPLACE INTO SyncRowState (TableName, RowUid, Seq) VALUES ($t, $u, $s)", ("$t", table), ("$u", uid), ("$s", seq));

    public static void Clear(SqliteConnection c)
    {
        foreach (var t in new[] { "SyncOutbox", "SyncDeleteMarkers", "SyncRowState", "SyncAttachments" }) Db.Execute(c, $"DELETE FROM {t}");
    }

    /// <summary>Record tables whose rows are tracked (not wholly local), in this database.</summary>
    public static IEnumerable<TableDef> TrackedRoots(SqliteConnection c) =>
        SyncSchema.Tables.Where(t => t.IsRecord && SyncTriggers.LocalPredicate(t) != "1 = 1" && Db.TableExists(c, t.Name));

    /// <summary>A synced column of the table to change (plain data first), with its declared type.</summary>
    public static (string Name, string Type)? ChangeableColumn(SqliteConnection c, TableDef table)
    {
        var installed = Columns(c, table.Name).ToDictionary(x => x.Name, x => x.Type, StringComparer.OrdinalIgnoreCase);
        var column = table.Columns.FirstOrDefault(x => x.Kind == ColumnKind.Synced && installed.ContainsKey(x.Name)
                                                       && !(table.Name == "AppSettings" && x.Name == "Key"))
                     ?? table.Columns.FirstOrDefault(x => x.Kind is ColumnKind.Link or ColumnKind.Path && installed.ContainsKey(x.Name));
        return column is null ? null : (column.Name, installed[column.Name]);
    }
}
