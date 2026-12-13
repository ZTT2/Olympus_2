using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services;

public static partial class RecordRecovery
{
    /// <summary>One row read as column name → value (names without case).</summary>
    internal sealed class Row : Dictionary<string, object?>
    {
        public Row() : base(StringComparer.OrdinalIgnoreCase)
        {
        }

        public object? Get(string column) => TryGetValue(column, out var value) ? value : null;

        public string? Text(string column) => ValueText(Get(column));

        public long? Long(string column) => Get(column) switch
        {
            long l => l,
            int i => i,
            double d => (long)d,
            string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null
        };
    }

    /// <summary>
    /// One side of a comparison: the backup (opened read-only and immutable, so nothing is ever written to it) or the current
    /// database (inside the restore's write transaction when there is one). Table and column names always come from the sync
    /// catalogue (<see cref="SyncSchema"/>), never from the user. Caches the column lists and the id ↔ Uid maps it reads.
    /// </summary>
    internal sealed class Source : IDisposable
    {
        private readonly bool _ownsConnection;
        private readonly Dictionary<string, HashSet<string>> _columns = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<long, string>> _uidById = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, long>> _idByUid = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<long, string>> _labels = new(StringComparer.OrdinalIgnoreCase);

        private Source(SqliteConnection connection, SqliteTransaction? transaction, bool ownsConnection)
        {
            Connection = connection;
            Transaction = transaction;
            _ownsConnection = ownsConnection;
        }

        public SqliteConnection Connection { get; }

        public SqliteTransaction? Transaction { get; }

        /// <summary>The backup file, read-only and immutable (no -wal or -shm is written beside it).</summary>
        public static Source OpenBackup(string path, DatabaseKey? key)
        {
            var connection = Db.Open(new SqliteConnectionStringBuilder
            {
                DataSource = Db.FileUri(path, "&immutable=1"), Password = key?.ToRawKey() ?? string.Empty,
                Mode = SqliteOpenMode.ReadOnly, Pooling = false,
            }.ToString());
            return new Source(connection, null, ownsConnection: true);
        }

        /// <summary>The current database on its own connection (reads only).</summary>
        public static Source OpenCurrent() => new(Db.Open(), null, ownsConnection: true);

        /// <summary>The current database inside a write transaction the caller owns.</summary>
        public static Source InTransaction(SqliteTransaction transaction) => new(transaction.Connection!, transaction, ownsConnection: false);

        public HashSet<string> Columns(string table)
        {
            if (_columns.TryGetValue(table, out var known)) return known;
            var columns = Query($"PRAGMA table_info({table})", r => r.GetString(1)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _columns[table] = columns;
            return columns;
        }

        public bool Has(string table) => Columns(table).Count > 0;

        public bool Has(string table, string column) => Columns(table).Contains(column);

        public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] parameters) =>
            Transaction is { } t ? Db.Query(t, sql, map, parameters) : Db.Query(Connection, sql, map, parameters);

        public long Scalar(string sql, params (string Name, object? Value)[] parameters) =>
            Transaction is { } t ? Db.ScalarLong(t, sql, parameters) : Db.ScalarLong(Connection, sql, parameters);

        /// <summary>The rows of <paramref name="table"/> that match <paramref name="where"/> (all columns).</summary>
        public List<Row> Rows(string table, string where, params (string Name, object? Value)[] parameters) =>
            Has(table) ? Query($"SELECT * FROM {table} WHERE {where}", ReadRow, parameters) : [];

        public Row? RowByUid(string table, string uid) =>
            Has(table, SyncSchema.UidColumn) ? Rows(table, $"{SyncSchema.UidColumn} = $uid", ("$uid", uid)).FirstOrDefault() : null;

        private static Row ReadRow(SqliteDataReader r)
        {
            var row = new Row();
            for (var i = 0; i < r.FieldCount; i++) row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            return row;
        }

        /// <summary>The Uid of the row of <paramref name="table"/> whose local key is <paramref name="id"/>, or null.</summary>
        public string? UidOf(string table, long id) => UidMap(table).GetValueOrDefault(id);

        /// <summary>The local key of the row of <paramref name="table"/> whose Uid is <paramref name="uid"/>, or null.</summary>
        public long? IdOf(string table, string uid)
        {
            if (!_idByUid.TryGetValue(table, out var map))
            {
                map = UidMap(table).GroupBy(p => p.Value, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Key, StringComparer.Ordinal);
                _idByUid[table] = map;
            }

            return map.TryGetValue(uid, out var id) ? id : null;
        }

        /// <summary>Forgets what was read about <paramref name="table"/> (after a row was added to it).</summary>
        public void Forget(string table)
        {
            _uidById.Remove(table);
            _idByUid.Remove(table);
            _labels.Remove(table);
        }

        private Dictionary<long, string> UidMap(string table)
        {
            if (_uidById.TryGetValue(table, out var map)) return map;
            var key = SyncSchema.Find(table)?.LocalKeyColumn;
            map = key is not null && Has(table, key) && Has(table, SyncSchema.UidColumn)
                ? Query($"SELECT {key}, {SyncSchema.UidColumn} FROM {table} WHERE {SyncSchema.UidColumn} IS NOT NULL",
                    r => (Id: r.GetInt64(0), Uid: r.GetString(1))).ToDictionary(p => p.Id, p => p.Uid)
                : [];
            _uidById[table] = map;
            return map;
        }

        /// <summary>A short name for the row of <paramref name="table"/> with local key <paramref name="id"/> (a site's name, a unit's label …).</summary>
        public string? LabelOf(string table, long id)
        {
            if (!_labels.TryGetValue(table, out var map))
            {
                map = LoadLabels(table);
                _labels[table] = map;
            }

            return map.TryGetValue(id, out var label) ? label : UidOf(table, id) is { } uid ? uid[..Math.Min(8, uid.Length)] : null;
        }

        private Dictionary<long, string> LoadLabels(string table)
        {
            if (!Has(table)) return [];
            return table switch
            {
                "Sites" => Query("SELECT ID, SiteName FROM Sites", r => (r.GetInt64(0), r.Str(1) ?? string.Empty)).ToDictionary(p => p.Item1, p => p.Item2),
                "Units" => Query("SELECT * FROM Units", ReadRow).Where(r => r.Long("ID") is not null).ToDictionary(r => r.Long("ID")!.Value, UnitLabel),
                "Users" => Query("SELECT ID, Username FROM Users", r => (r.GetInt64(0), r.Str(1) ?? string.Empty)).ToDictionary(p => p.Item1, p => p.Item2),
                "TestSessions" => Query("SELECT * FROM TestSessions", ReadRow).Where(r => r.Long("ID") is not null).ToDictionary(r => r.Long("ID")!.Value, TestLabel),
                _ => []
            };
        }

        public void Dispose()
        {
            if (_ownsConnection) Connection.Dispose();
        }
    }

    // ------------------------------------------------------------------ values as text

    /// <summary>A stored value as invariant text: numbers without the culture, binary as its size; null stays null.</summary>
    internal static string? ValueText(object? value) => value switch
    {
        null => null,
        string s => s,
        long l => l.ToString(CultureInfo.InvariantCulture),
        int i => i.ToString(CultureInfo.InvariantCulture),
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        byte[] b => $"(binary, {b.Length.ToString(CultureInfo.InvariantCulture)} bytes)",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)
    };

    /// <summary>"CT · GE Revolution EVO · SN 123".</summary>
    internal static string UnitLabel(Row unit)
    {
        var makeModel = $"{unit.Text("Make")} {unit.Text("Model")}".Trim();
        var parts = new[] { unit.Text("Modality"), makeModel, unit.Text("SerialNumber") is { Length: > 0 } sn ? $"SN {sn}" : null };
        return string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>"Annual survey · 2026-10-03".</summary>
    internal static string TestLabel(Row session)
    {
        var date = session.Text("TestDate") is { Length: >= 10 } d ? d[..10] : session.Text("TestDate");
        return string.Join(" · ", new[] { session.Text("TestType"), date }.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>A column name for people: "SerialNumber" → "Serial number", the link "SiteID" → "Site", "ZIP" stays.</summary>
    internal static string FieldLabel(string column, bool isLink = false)
    {
        var name = isLink && column.EndsWith("ID", StringComparison.Ordinal) && column.Length > 2 ? column[..^2] : column;
        var words = new List<string>();
        var start = 0;
        for (var i = 1; i <= name.Length; i++)
        {
            var boundary = i == name.Length || (char.IsUpper(name[i]) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))));
            if (!boundary) continue;
            words.Add(name[start..i]);
            start = i;
        }

        for (var i = 1; i < words.Count; i++)
            if (!words[i].All(char.IsUpper)) words[i] = words[i].ToLowerInvariant();
        return string.Join(" ", words);
    }
}
