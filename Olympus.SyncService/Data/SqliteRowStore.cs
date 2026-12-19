using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Data;

/// <summary>
/// <see cref="IRowStore"/> on SQLite (Q-B3): WAL, one writer at a time (an in-process gate plus <c>BEGIN IMMEDIATE</c>),
/// readers in parallel. Plain ANSI SQL, no <c>json_extract</c>: the columns a pull filters on are stored beside the payload.
/// </summary>
public sealed partial class SqliteRowStore : IRowStore
{
    internal const string RowColumns =
        "TableName, Uid, Seq, SiteUid, ParentUid, OwnerUid, VisibleVia, NaturalKey, ClientVisible, Deleted, DeleteGroup, PayloadHash, " +
        "Payload, ChangedAt, DeviceChangedAt, ChangedBy, DeviceUid";

    private readonly SqliteDatabase _db;
    private readonly SemaphoreSlim _writer = new(1, 1);
    private readonly Action<long>? _committed;
    private readonly RevocationJournal? _revocations;

    /// <param name="committed">Called inside the writer after a commit that numbered changes, with the highest <c>Seq</c> (the restore marker, D213).</param>
    /// <param name="revocations">Keeps the sign-out of a deleted user's devices across a restore (D299).</param>
    public SqliteRowStore(SqliteDatabase db, Action<long>? committed = null, RevocationJournal? revocations = null)
    {
        _db = db;
        _committed = committed;
        _revocations = revocations;
    }

    public long AllocateSeq()
    {
        using var writer = BeginWrite();
        var seq = writer.AllocateSeq();
        writer.Commit();
        return seq;
    }

    public long CurrentSeq()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Seq FROM ServerState WHERE Id = 1";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public bool IsHealthy()
    {
        try
        {
            CurrentSeq();
            return true;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    public void BackupTo(string destinationFile)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $file";
        command.Parameters.AddWithValue("$file", destinationFile);
        command.ExecuteNonQuery();
    }

    public IRowWriter BeginWrite()
    {
        _writer.Wait();
        try
        {
            return new Writer(_db.Open(), _writer, _committed, _revocations);
        }
        catch
        {
            _writer.Release();
            throw;
        }
    }

    public StoredRow? Find(string uid)
    {
        using var connection = _db.Open();
        return Query(connection, null, $"SELECT {RowColumns} FROM Rows WHERE Uid = $a", uid).FirstOrDefault();
    }

    public RowHead? FindHead(string uid)
    {
        using var connection = _db.Open();
        return ReadHead(connection, null, uid);
    }

    private static RowHead? ReadHead(SqliteConnection connection, SqliteTransaction? transaction, string uid)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT TableName, OwnerUid, Deleted, ParentUid FROM Rows WHERE Uid = $a";
        command.Parameters.AddWithValue("$a", uid);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new RowHead(reader.GetString(0), Str(reader, 1), reader.GetInt64(2) != 0, Str(reader, 3)) : null;
    }

    public IReadOnlyList<StoredRow> ReadAfter(long after, int limit, RowScope? scope, string? table = null)
    {
        using var connection = _db.Open();
        using var command = After(connection, after, limit, scope, table);
        return Read(command);
    }

    public RowPage ReadPage(long after, int take, long maxBytes, RowScope? scope, string? table = null)
    {
        using var connection = _db.Open();
        using var command = After(connection, after, take + 1, scope, table);
        using var reader = command.ExecuteReader();
        var rows = new List<StoredRow>();
        long bytes = 0;
        while (reader.Read())
        {
            if (rows.Count == take) return new RowPage(rows, true);
            var row = RowOf(reader);   // one at a time: the rows after the limit are never loaded
            bytes += row.Payload.Length;
            if (rows.Count > 0 && bytes > maxBytes) return new RowPage(rows, true);
            rows.Add(row);
        }
        return new RowPage(rows, false);
    }

    private static SqliteCommand After(SqliteConnection connection, long after, int limit, RowScope? scope, string? table)
    {
        var command = connection.CreateCommand();
        command.CommandText = $"SELECT {RowColumns} FROM Rows WHERE Seq > $after" + (table is null ? "" : " AND TableName = $table") +
                              (scope is null ? "" : " AND " + ScopeCondition(command, scope, "")) + " ORDER BY Seq LIMIT $limit";
        if (table is not null) command.Parameters.AddWithValue("$table", table);
        command.Parameters.AddWithValue("$after", after);
        command.Parameters.AddWithValue("$limit", limit);
        return command;
    }

    public IReadOnlyList<RowStub> LiveStubs(string table, params string[] columns)
    {
        using var connection = _db.Open();
        return Stubs(connection, null, "TableName = $a AND Deleted = 0", columns, table);
    }

    /// <summary>Reads some columns of the rows with <c>json_extract</c> (the one place a payload is read in SQL: a few short values, never a file).</summary>
    /// <summary>The live files on the records <c>$b</c> (a JSON array of Uids), found in an index: a file's payload holds the file itself and is never read for this.</summary>
    public const string AttachedTo =
        "SELECT Uid FROM Rows INDEXED BY IX_Rows_AttachedTo WHERE TableName = 'RecordAttachments' AND Deleted = 0 AND json_extract(Payload, '$.row.EntityUid') IN (SELECT value FROM json_each($b))";

    private static IReadOnlyList<RowStub> Stubs(SqliteConnection connection, SqliteTransaction? transaction, string where, string[] columns, params object?[] args)
    {
        if (columns.Any(c => c.Length == 0 || !c.All(char.IsAsciiLetterOrDigit))) throw new ArgumentException("A column name is letters and digits only.", nameof(columns));
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT Uid, Seq, OwnerUid" + string.Concat(columns.Select(c => $", json_extract(Payload, '$.row.{c}')")) + $" FROM Rows WHERE {where} ORDER BY Seq";
        for (var i = 0; i < args.Length; i++) command.Parameters.AddWithValue("$" + (char)('a' + i), args[i] ?? DBNull.Value);
        var stubs = new List<RowStub>();
        using var r = command.ExecuteReader();
        while (r.Read())
            stubs.Add(new RowStub(r.GetString(0), r.GetInt64(1), r.IsDBNull(2) ? null : r.GetString(2),
                Enumerable.Range(0, columns.Length).Select(i => r.IsDBNull(3 + i) ? null : Convert.ToString(r.GetValue(3 + i), CultureInfo.InvariantCulture)).ToList()));
        return stubs;
    }

    public IReadOnlyList<StoredRow> LiveOfSite(string table, string siteUid)
    {
        using var connection = _db.Open();
        return Query(connection, null, $"SELECT {RowColumns} FROM Rows WHERE TableName = $a AND SiteUid = $b AND Deleted = 0 ORDER BY Seq", table, siteUid);
    }

    public IReadOnlyList<StoredRow> LiveRows(string table)
    {
        using var connection = _db.Open();
        return Query(connection, null, $"SELECT {RowColumns} FROM Rows WHERE TableName = $a AND Deleted = 0 ORDER BY Seq", table);
    }

    public bool IsFileInScope(string sha256, RowScope scope)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM " + FileRows(command, sha256, scope);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
    }

    public IReadOnlyList<StoredRow> WithFileInScope(string sha256, RowScope scope)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {string.Join(", ", RowColumns.Split(',', StringSplitOptions.TrimEntries).Select(c => "r." + c))} FROM {FileRows(command, sha256, scope)}";
        return Read(command);
    }

    private static string FileRows(SqliteCommand command, string sha256, RowScope scope)
    {
        command.Parameters.AddWithValue("$sha", sha256);
        command.Parameters.AddWithValue("$owner", (object?)scope.OwnerUid ?? DBNull.Value);
        return "RowFiles f JOIN Rows r ON r.Uid = f.Uid WHERE f.Sha256 = $sha AND r.Deleted = 0 AND " +
               $"(r.OwnerUid = $owner OR r.ClientVisible = 1 OR r.TableName IN ({ReadTablesList(command, scope)})) AND {ScopeCondition(command, scope, "r.", files: true)}";
    }

    public CommentMark? FindCommentMark(string uid)
    {
        using var connection = _db.Open();
        return ReadMark(connection, null, uid);
    }

    private static CommentMark? ReadMark(SqliteConnection connection, SqliteTransaction? transaction, string uid)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT FirstSeq, ItemUid, Role FROM CommentMarks WHERE Uid = $a";
        command.Parameters.AddWithValue("$a", uid);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new CommentMark(reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1), (CommentRole)reader.GetInt32(2)) : null;
    }

    /// <summary>
    /// The client scope as SQL (§10.2): its sites' records of the site tables, every record of the global tables, its own rows; for a
    /// trainee (D338) also every record of its read tables and the staff answers on the CBT items it asked about, by their
    /// marks (<see cref="CommentMark"/>; <paramref name="files"/> leaves them out). Table names come from the catalogue, never from a
    /// request, but are passed as parameters all the same.
    /// </summary>
    private static string ScopeCondition(SqliteCommand command, RowScope scope, string alias, bool files = false)
    {
        command.Parameters.AddWithValue("$scopeOwner", (object?)scope.OwnerUid ?? DBNull.Value);
        var condition = $"(({alias}SiteUid IN ({List(command, "site", scope.SiteUids)}) AND {alias}TableName IN ({List(command, "st", scope.SiteTables)}))" +
                        $" OR ({alias}SiteUid IS NULL AND {alias}TableName IN ({List(command, "gt", scope.GlobalTables)}))" +
                        $" OR {alias}OwnerUid = $scopeOwner";
        if (scope.ReadTables is { Count: > 0 }) condition += $" OR {alias}TableName IN ({List(command, "rt", scope.ReadTables)})";
        // The staff answers (and withdrawn answers, for their deletes) written on a CBT item after a question of the account there.
        if (!files && scope.StaffAnswers)
            condition += $" OR ({alias}TableName = 'RecordComments' AND {alias}Uid IN (SELECT a.Uid FROM CommentMarks a" +
                         " JOIN CommentMarks q ON q.ItemUid = a.ItemUid AND q.Role = 3 AND q.FirstSeq < a.FirstSeq" +
                         " JOIN Rows qr ON qr.Uid = q.Uid AND qr.OwnerUid = $scopeOwner WHERE a.Role IN (1, 2)))";
        condition += ")";
        // Only the settings on the client list; the others stay with staff.
        condition += $" AND ({alias}TableName <> '{AppSettingScope.Table}' OR {alias}Uid IN ({List(command, "cs", AppSettingScope.ClientUids)}))";
        if (scope.StaffOnlyTables.Count > 0) condition += $" AND {alias}TableName NOT IN ({List(command, "so", scope.StaffOnlyTables)})";
        return condition;
    }

    /// <summary>The scope's read tables as a parameter list, or NULL.</summary>
    private static string ReadTablesList(SqliteCommand command, RowScope scope) => List(command, "rf", scope.ReadTables ?? []);

    private static string List(SqliteCommand command, string prefix, IEnumerable<string> values)
    {
        var names = new List<string>();
        foreach (var value in values)
        {
            var name = $"${prefix}{names.Count}";
            command.Parameters.AddWithValue(name, value);
            names.Add(name);
        }
        return names.Count == 0 ? "NULL" : string.Join(", ", names);
    }

    /// <summary>
    /// History, conflicts and deleted rows never keep the file of an email of Send later (its name, size and checksum stay), the text, version
    /// line, log lines and picture of a problem report (Q23), the file that a service engineer sent through a link (Q91; its name stays), or the
    /// patient and the letter of a fetal dose request (D-NEW-B3G2a; only the live row holds them).
    /// </summary>
    internal static string NoFileBytes(string table, string payload) =>
        string.Equals(table, "ScheduledSends", StringComparison.OrdinalIgnoreCase) ? ScheduledAttachments.WithoutData(payload)
        : string.Equals(table, ProblemReportRules.Table, StringComparison.OrdinalIgnoreCase) ? ProblemReportRules.WithoutContent(payload)
        : string.Equals(table, "RecordAttachments", StringComparison.OrdinalIgnoreCase) ? EngineerFixWriteCheck.WithoutData(payload)
        : string.Equals(table, FetalDoseWrites.Table, StringComparison.OrdinalIgnoreCase) ? WithoutFetalPatient(payload)
        : payload;

    /// <summary>A fetal dose row without its patient (MRN, name, birth date) and its letter.</summary>
    internal static string WithoutFetalPatient(string payload)
    {
        var root = JsonNode.Parse(payload)!.AsObject();
        var row = SyncPayload.Row(root);
        var changed = false;
        foreach (var column in FetalDoseWrites.PatientColumns.Append("Letter"))
            if (row[column] is not null)
            {
                row[column] = null;
                changed = true;
            }
        return changed ? SyncPayload.Canonical(root) : payload;
    }

    private static IReadOnlyList<StoredRow> Query(SqliteConnection connection, SqliteTransaction? transaction, string sql, params object?[] args)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        for (var i = 0; i < args.Length; i++) command.Parameters.AddWithValue("$" + (char)('a' + i), args[i] ?? DBNull.Value);
        return Read(command);
    }

    private static List<StoredRow> Read(SqliteCommand command)
    {
        var rows = new List<StoredRow>();
        using var r = command.ExecuteReader();
        while (r.Read()) rows.Add(RowOf(r));
        return rows;
    }

    private static StoredRow RowOf(SqliteDataReader r) => new(r.GetString(0), r.GetString(1), r.GetInt64(2), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6), Str(r, 7),
        r.GetInt64(8) != 0, r.GetInt64(9) != 0, Str(r, 10), r.GetString(11), r.GetString(12),
        SqliteDatabase.FromText(r.GetString(13)), SqliteDatabase.FromText(r.GetString(14)), r.GetString(15), r.GetString(16));

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private sealed partial class Writer : IRowWriter
    {
        private readonly SqliteConnection _connection;
        private readonly SqliteTransaction _transaction;
        private readonly SemaphoreSlim _gate;
        private readonly Action<long>? _committed;
        private readonly RevocationJournal? _revocations;
        private long _lastSeq;
        private bool _done;

        public Writer(SqliteConnection connection, SemaphoreSlim gate, Action<long>? committed, RevocationJournal? revocations)
        {
            _connection = connection;
            _gate = gate;
            _committed = committed;
            _revocations = revocations;
            _transaction = connection.BeginTransaction(deferred: false);   // BEGIN IMMEDIATE
        }

        public long AllocateSeq()
        {
            Execute("UPDATE ServerState SET Seq = Seq + 1 WHERE Id = 1");
            _lastSeq = Convert.ToInt64(Scalar("SELECT Seq FROM ServerState WHERE Id = 1"), CultureInfo.InvariantCulture);
            return _lastSeq;
        }

        public StoredRow? Find(string uid) => Query(_connection, _transaction, $"SELECT {RowColumns} FROM Rows WHERE Uid = $a", uid).FirstOrDefault();

        public RowHead? FindHead(string uid) => ReadHead(_connection, _transaction, uid);

        public void Put(StoredRow row, IReadOnlyCollection<string>? fileHashes)
        {
            Execute("DELETE FROM Rows WHERE Uid = $a", row.Uid);
            Execute($"INSERT INTO Rows ({RowColumns}) VALUES ($a, $b, $c, $d, $e, $f, $g, $h, $i, $j, $k, $l, $m, $n, $o, $p, $q)",
                row.Table, row.Uid, row.Seq, row.SiteUid, row.ParentUid, row.OwnerUid, row.VisibleVia, row.NaturalKey,
                row.ClientVisible ? 1 : 0, row.Deleted ? 1 : 0, row.DeleteGroup, row.PayloadHash, row.Deleted ? NoFileBytes(row.Table, row.Payload) : row.Payload,
                SqliteDatabase.ToText(row.ChangedAt), SqliteDatabase.ToText(row.DeviceChangedAt), row.ChangedBy, row.DeviceUid);
            if (fileHashes is null) return;
            Execute("DELETE FROM RowFiles WHERE Uid = $a", row.Uid);
            foreach (var hash in fileHashes.Distinct(StringComparer.Ordinal))
                Execute("INSERT INTO RowFiles (Uid, Sha256) VALUES ($a, $b)", row.Uid, hash);
        }

        public void AddHistory(StoredRow version, string reason, DateTimeOffset recordedAt) =>
            Execute("""
                    INSERT INTO RowHistory (TableName, Uid, Seq, Deleted, PayloadHash, Payload, ChangedAt, ChangedBy, DeviceUid, Reason, RecordedAt)
                    VALUES ($a, $b, $c, $d, $e, $f, $g, $h, $i, $j, $k)
                    """, version.Table, version.Uid, version.Seq == 0 ? null : version.Seq, version.Deleted ? 1 : 0, version.PayloadHash,
                NoFileBytes(version.Table, version.Payload), SqliteDatabase.ToText(version.ChangedAt), version.ChangedBy, version.DeviceUid, reason, SqliteDatabase.ToText(recordedAt));

        public bool HadValue(string uid, string column, string value)
        {
            using var command = _connection.CreateCommand();
            command.Transaction = _transaction;
            command.CommandText = $"SELECT EXISTS (SELECT 1 FROM RowHistory WHERE Uid = $a AND json_extract(Payload, '$.row.{JsonKey(column)}') = $b)";
            command.Parameters.AddWithValue("$a", uid);
            command.Parameters.AddWithValue("$b", value);
            return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) != 0;
        }

        public string? PayloadAt(string uid, long seq)
        {
            if (Find(uid) is { } row && row.Seq == seq) return row.Payload;
            using var command = _connection.CreateCommand();
            command.Transaction = _transaction;
            command.CommandText = "SELECT Payload FROM RowHistory WHERE Uid = $a AND Seq = $b ORDER BY rowid DESC LIMIT 1";
            command.Parameters.AddWithValue("$a", uid);
            command.Parameters.AddWithValue("$b", seq);
            return command.ExecuteScalar() as string;
        }

        public IReadOnlyList<string> EverNaming(string table, string column, string targetUid)
        {
            using var command = _connection.CreateCommand();
            command.Transaction = _transaction;
            command.CommandText = $"SELECT DISTINCT Uid FROM RowHistory WHERE TableName = $a AND json_extract(Payload, '$.row.{JsonKey(column)}.uid') = $b";
            command.Parameters.AddWithValue("$a", table);
            command.Parameters.AddWithValue("$b", targetUid);
            using var reader = command.ExecuteReader();
            var uids = new List<string>();
            while (reader.Read()) uids.Add(reader.GetString(0));
            return uids;
        }

        public void AddConflict(ConflictEntry c) =>
            Execute("""
                    INSERT INTO Conflicts (At, TableName, Uid, Kind, WinnerSeq, WinnerChangedBy, WinnerDeviceUid, LoserPayload, LoserChangedAt,
                                           LoserChangedBy, LoserDeviceUid)
                    VALUES ($a, $b, $c, $d, $e, $f, $g, $h, $i, $j, $k)
                    """, SqliteDatabase.ToText(c.At), c.Table, c.Uid, c.Kind, c.WinnerSeq, c.WinnerChangedBy, c.WinnerDeviceUid, NoFileBytes(c.Table, c.LoserPayload),
                SqliteDatabase.ToText(c.LoserChangedAt), c.LoserChangedBy, c.LoserDeviceUid);

        public IReadOnlyList<RowStub> ChildStubs(string parentUid, string table, params string[] columns) =>
            Stubs(_connection, _transaction, "ParentUid = $a AND TableName = $b AND Deleted = 0", columns, parentUid, table);

        public IReadOnlyList<StoredRow> Children(string parentUid) =>
            Query(_connection, _transaction, $"SELECT {RowColumns} FROM Rows WHERE ParentUid = $a ORDER BY Seq", parentUid);

        public IReadOnlyList<StoredRow> InDeleteGroup(string deleteGroup) =>
            Query(_connection, _transaction, $"SELECT {RowColumns} FROM Rows WHERE DeleteGroup = $a ORDER BY Seq", deleteGroup);

        public IReadOnlyList<StoredRow> LiveReferrers(string uid, IReadOnlyList<RequiredLink> links)
        {
            var found = new Dictionary<string, StoredRow>(StringComparer.Ordinal);
            foreach (var link in links)
            {
                // Catalogue names only (letters and digits), never pushed text, so they are safe inside the JSON path.
                var column = JsonKey(link.Column);
                var sql = link.ChildTable is null
                    ? $"SELECT {RowColumns} FROM Rows WHERE TableName = $a AND Deleted = 0 AND json_extract(Payload, '$.row.{column}.uid') = $b"
                    : $"SELECT {RowColumns} FROM Rows WHERE TableName = $a AND Deleted = 0 AND EXISTS (SELECT 1 FROM json_each(Payload, " +
                      $"'$.children.{JsonKey(link.ChildTable)}') AS k WHERE json_extract(k.value, '$.{column}.uid') = $b)";
                foreach (var row in Query(_connection, _transaction, sql, link.RecordTable, uid)) found.TryAdd(row.Uid, row);
            }
            return found.Values.OrderBy(r => r.Seq).ToList();
        }

        public IReadOnlyList<string> LiveNaming(string table, string? childTable, string column, IReadOnlyCollection<string> uids)
        {
            var key = JsonKey(column);
            string Names(string json, string path) =>
                $"COALESCE(json_extract({json}, '{path}.{key}.uid'), json_extract({json}, '{path}.{key}')) IN (SELECT value FROM json_each($b))";
            using var command = _connection.CreateCommand();
            command.Transaction = _transaction;
            command.CommandText = table == "RecordAttachments" && childTable is null && column == "EntityUid" ? AttachedTo : "SELECT Uid FROM Rows WHERE TableName = $a AND Deleted = 0 AND " + (childTable is null
                ? Names("Payload", "$.row")
                : $"EXISTS (SELECT 1 FROM json_each(Payload, '$.children.{JsonKey(childTable)}') AS k WHERE {Names("k.value", "$")})");
            command.Parameters.AddWithValue("$a", table);
            command.Parameters.AddWithValue("$b", System.Text.Json.JsonSerializer.Serialize(uids));
            var found = new List<string>();
            using var reader = command.ExecuteReader();
            while (reader.Read()) found.Add(reader.GetString(0));
            return found;
        }

        public IReadOnlyList<(string Uid, long Number)> NumbersOf(string table, string? kind)
        {
            using var command = _connection.CreateCommand();
            command.Transaction = _transaction;
            command.CommandText = "SELECT Uid, json_extract(Payload, '$.row.Number') FROM Rows WHERE TableName = $a AND typeof(json_extract(Payload, '$.row.Number')) = 'integer' " +
                                  "AND ($b IS NULL OR json_extract(Payload, '$.row.Kind') = $b)";
            command.Parameters.AddWithValue("$a", table);
            command.Parameters.AddWithValue("$b", (object?)kind ?? DBNull.Value);
            var numbers = new List<(string, long)>();
            using var reader = command.ExecuteReader();
            while (reader.Read()) numbers.Add((reader.GetString(0), reader.GetInt64(1)));
            return numbers;
        }

        public bool IsFounding(string deviceUid) =>
            Convert.ToInt64(Scalar("SELECT FoundingDone = 0 AND NOT EXISTS (SELECT 1 FROM Rows WHERE DeviceUid <> $a) FROM ServerState WHERE Id = 1", deviceUid), CultureInfo.InvariantCulture) != 0;

        public void EndFounding() => Execute("UPDATE ServerState SET FoundingDone = 1 WHERE Id = 1 AND FoundingDone = 0");

        private static string JsonKey(string name) =>
            name.All(char.IsAsciiLetterOrDigit) ? "\"" + name + "\"" : throw new ArgumentException($"Not a catalogue name: {name}", nameof(name));

        public StoredRow? LiveWithKey(string table, string naturalKey, string exceptUid) =>
            Query(_connection, _transaction,
                $"SELECT {RowColumns} FROM Rows WHERE TableName = $a AND NaturalKey = $b AND Uid <> $c AND Deleted = 0", table, naturalKey, exceptUid)
                .FirstOrDefault();

        public (int Rows, long Bytes) AddedBy(string table, string changedBy, DateTimeOffset since)
        {
            // The service's own clock (a record's ChangedAt is the device's, which a client could set back).
            const string where = "FROM ClientWriteLog WHERE ChangedBy = $a AND TableName = $b AND At >= $c";
            var at = SqliteDatabase.ToText(since);
            var rows = Convert.ToInt32(Scalar("SELECT COUNT(*) " + where, changedBy, table, at), CultureInfo.InvariantCulture);
            var bytes = Convert.ToInt64(Scalar("SELECT COALESCE(SUM(Bytes), 0) " + where, changedBy, table, at), CultureInfo.InvariantCulture);
            return (rows, bytes);
        }

        public void LogClientWrite(string table, string changedBy, long bytes, DateTimeOffset at)
        {
            Execute("DELETE FROM ClientWriteLog WHERE At < $a", SqliteDatabase.ToText(at.AddDays(-2)));   // older entries count for nothing
            Execute("INSERT INTO ClientWriteLog (ChangedBy, TableName, Bytes, At) VALUES ($a, $b, $c, $d)", changedBy, table, bytes, SqliteDatabase.ToText(at));
        }

        public void MarkComment(string uid, long seq, string? itemUid, CommentRole? role)
        {
            var before = ReadMark(_connection, _transaction, uid);
            var next = CommentMarks.Next(before, itemUid, role);
            if (before is null)
                Execute("INSERT INTO CommentMarks (Uid, FirstSeq, ItemUid, Role) VALUES ($a, $b, $c, $d)", uid, seq, itemUid, (int)next);
            else if (next == CommentRole.Question && before.Role != CommentRole.Question)   // a note made a question dates from now
                Execute("UPDATE CommentMarks SET Role = $b, FirstSeq = $c WHERE Uid = $a", uid, (int)next, seq);
            else if (next != before.Role)
                Execute("UPDATE CommentMarks SET Role = $b WHERE Uid = $a", uid, (int)next);
        }

        public CommentMark? FindCommentMark(string uid) => ReadMark(_connection, _transaction, uid);

        public IReadOnlyList<StoredRow> VisibleVia(string uid) =>
            Query(_connection, _transaction, $"SELECT {RowColumns} FROM Rows WHERE VisibleVia = $a ORDER BY Seq", uid);

        public void MoveDescendants(string uid, string? siteUid) =>
            Execute("""
                    WITH RECURSIVE Below (Uid) AS (
                        SELECT Uid FROM Rows WHERE ParentUid = $a
                        UNION SELECT r.Uid FROM Rows r JOIN Below b ON r.ParentUid = b.Uid)
                    UPDATE Rows SET SiteUid = $b WHERE Uid IN (SELECT Uid FROM Below)
                    """, uid, siteUid);

        public IReadOnlyList<string> UidsOfSite(string siteUid)
        {
            using var command = _connection.CreateCommand();
            command.Transaction = _transaction;
            command.CommandText = "SELECT Uid FROM Rows WHERE SiteUid = $s";
            command.Parameters.AddWithValue("$s", siteUid);
            using var reader = command.ExecuteReader();
            var uids = new List<string>();
            while (reader.Read()) uids.Add(reader.GetString(0));
            return uids;
        }

        public void SetSite(string uid, string siteUid) => Execute("UPDATE Rows SET SiteUid = $a WHERE Uid = $b", siteUid, uid);

        public string? BatchResponse(string deviceUid, string batchId) =>
            Scalar("SELECT Response FROM Batches WHERE DeviceUid = $a AND BatchId = $b", deviceUid, batchId) as string;

        public void SaveBatch(string deviceUid, string batchId, string accountUid, string response, DateTimeOffset at) =>
            Execute("INSERT INTO Batches (DeviceUid, BatchId, AccountUid, At, Response) VALUES ($a, $b, $c, $d, $e)",
                deviceUid, batchId, accountUid, SqliteDatabase.ToText(at), response);

        public void Savepoint(string name) => _transaction.Save(name);

        public void RollbackTo(string name) => _transaction.Rollback(name);

        public void Release(string name) => _transaction.Release(name);

        public bool SyncAccount(string userUid, string username, string accessLevel, bool disabled, DateOnly? activeUntil, DateTimeOffset now)
        {
            var until = Account.DayText(activeUntil);
            if (!AccessLevel.IsValid(accessLevel)) return false;
            var key = AccountStore.Key(username);
            var accountUid = Scalar("SELECT AccountUid FROM Accounts WHERE UserUid = $a", userUid) as string
                             ?? Scalar("SELECT AccountUid FROM Accounts WHERE UsernameKey = $a AND UserUid IS NULL", key) as string;

            // Another account holds the name: one whose Users record was deleted (a live duplicate is refused by the natural
            // key before this). It keeps its row, under a name nobody can sign in with.
            Execute("UPDATE Accounts SET UsernameKey = UsernameKey || ':' || AccountUid WHERE UsernameKey = $a AND AccountUid <> $b",
                key, accountUid ?? "");

            if (accountUid is null)
            {
                Execute("""
                        INSERT INTO Accounts (AccountUid, UsernameKey, Username, PasswordHash, AccessLevel, PasswordChangeRequired, Disabled,
                                              CreatedAt, UserUid, ScopeResetRequired, ActiveUntil)
                        VALUES ($a, $b, $c, $d, $e, 1, $f, $g, $h, 0, $i)
                        """, Guid.NewGuid().ToString("D"), key, username, PasswordHasher.Unusable, accessLevel, disabled ? 1 : 0,
                    SqliteDatabase.ToText(now), userUid, until);
                return true;
            }

            Execute("UPDATE Accounts SET UserUid = $a, UsernameKey = $b, Username = $c, AccessLevel = $d, Disabled = $e, ActiveUntil = $f WHERE AccountUid = $g",
                userUid, key, username, accessLevel, disabled ? 1 : 0, until, accountUid);
            // Deleted or suspended (ADM.03): every device is signed out. Lifting a suspension enables the account again, but its
            // old devices stay revoked: it signs in afresh.
            if (disabled)
            {
                Execute("UPDATE Devices SET RevokedAt = $a WHERE AccountUid = $b AND RevokedAt IS NULL", SqliteDatabase.ToText(now), accountUid);
                Execute("DELETE FROM AccessTokens WHERE DeviceUid IN (SELECT DeviceUid FROM Devices WHERE AccountUid = $a)", accountUid);
                Execute("DELETE FROM CalendarFeeds WHERE AccountUid = $a", accountUid);   // its calendar feed address ends too (BRD.19)
                _revocations?.Account(accountUid, now);   // a restore must not let its devices resume (D299)
            }
            return true;
        }

        public void RequireScopeReset(string? userUid)
        {
            if (userUid is null) FlagScopeReset("a.AccessLevel = $a");
            else FlagScopeReset("a.AccessLevel = $a AND a.UserUid = $b", userUid);
        }

        public void RequireAreaReset() =>
            FlagScopeReset("a.AccessLevel = $a AND a.UserUid IN (SELECT Uid FROM Rows WHERE TableName = 'Users' AND Deleted = 0 " +
                           $"AND json_extract(Payload, '$.row.{ClientAreas.Column}') IS NOT NULL AND json_extract(Payload, '$.row.{ClientAreas.Column}') <> '{ClientArea.NoLimit}')");

        /// <summary>The account, for a computer that signs in later, and each of its computers: every one holds its own copy.</summary>
        private void FlagScopeReset(string where, params string[] args)
        {
            object?[] all = [AccessLevel.Client, .. args];
            Execute($"UPDATE Accounts AS a SET ScopeResetRequired = 1 WHERE {where}", all);
            Execute($"UPDATE Devices SET ScopeState = {DeviceScope.Required} WHERE RevokedAt IS NULL AND AccountUid IN (SELECT a.AccountUid FROM Accounts a WHERE {where})", all);
        }

        public void Commit()
        {
            _transaction.Commit();
            _done = true;
            if (_lastSeq > 0) _committed?.Invoke(_lastSeq);   // still inside the writer gate: one file write at a time
        }

        public void Dispose()
        {
            try
            {
                if (!_done) _transaction.Rollback();
            }
            finally
            {
                _transaction.Dispose();
                _connection.Dispose();
                _gate.Release();
            }
        }

        private void Execute(string sql, params object?[] args)
        {
            using var command = Command(sql, args);
            command.ExecuteNonQuery();
        }

        private object? Scalar(string sql, params object?[] args)
        {
            using var command = Command(sql, args);
            var value = command.ExecuteScalar();
            return value is DBNull ? null : value;
        }

        private SqliteCommand Command(string sql, object?[] args)
        {
            var command = _connection.CreateCommand();
            command.Transaction = _transaction;
            command.CommandText = sql;
            for (var i = 0; i < args.Length; i++) command.Parameters.AddWithValue("$" + (char)('a' + i), args[i] ?? DBNull.Value);
            return command;
        }
    }
}
