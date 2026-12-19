using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Commons;

/// <summary>
/// The benchmark commons (B3.34, glossary: Benchmark commons), in its own file <c>commons.db</c> beside the row store (never synced, never in
/// the access log). <c>CommonsPractices</c>: the practices the operator enrolled, each with the SHA-256 of its key. <c>CommonsValues</c>: per
/// practice, model, test, result unit and full year, one value per unit (3 significant figures), sorted. A practice is whoever holds its key:
/// its new contribution replaces its old one, at most once a day; a value over <see cref="BenchmarkCommons.MaxTimesMedian"/> times the other
/// practices' median is dropped. A practice reads only the other practices' values (so padding a cell with its own tells it nothing), each
/// practice weighing the same, and only for a cell that passes <see cref="BenchmarkCommons.MayShow"/>: deciles from
/// <see cref="BenchmarkCommons.DecileUnits"/> units, quartiles below that.
/// The file is opened on first use, so a broken commons file fails only the commons endpoints.
/// </summary>
public sealed class CommonsStore
{
    public const int MaxPractices = 1000, MaxRows = 200_000;

    /// <summary>How many practices may be enrolled (<see cref="MaxPractices"/>; tests lower it).</summary>
    public int PracticeLimit { get; set; } = MaxPractices;

    private readonly string _connectionString;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private bool _created;

    public CommonsStore(DataPaths paths, TimeProvider time)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = paths.Commons, Pooling = false }.ToString();
        _time = time;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        lock (_gate)
        {
            if (_created) return connection;
            Execute(connection, null, """
                                      PRAGMA journal_mode = WAL;
                                      CREATE TABLE IF NOT EXISTS CommonsPractices (
                                          PracticeId TEXT NOT NULL PRIMARY KEY, Name TEXT, KeyHash TEXT NOT NULL UNIQUE,
                                          CreatedAt TEXT NOT NULL, LastContribution TEXT);
                                      CREATE TABLE IF NOT EXISTS CommonsValues (
                                          PracticeId TEXT NOT NULL, Modality TEXT NOT NULL, Manufacturer TEXT NOT NULL, Model TEXT NOT NULL,
                                          TestId TEXT NOT NULL, ResultUnit TEXT NOT NULL, Year INTEGER NOT NULL, Vals TEXT NOT NULL, ReceivedAt TEXT NOT NULL,
                                          PRIMARY KEY (PracticeId, Modality, Manufacturer, Model, TestId, ResultUnit, Year));
                                      CREATE INDEX IF NOT EXISTS IX_CommonsValues_Model ON CommonsValues (Modality, Manufacturer, Model);
                                      """);
            _created = true;
        }

        return connection;
    }

    private static int Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] args)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] args)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command.ExecuteScalar();
    }

    public static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();

    /// <summary>Enrols a practice and returns its key (shown once; only its hash is kept); null when the practice cap is reached.</summary>
    public CommonsEnrolment? Enrol(string? name)
    {
        using var connection = Open();
        if (Convert.ToInt32(Scalar(connection, null, "SELECT COUNT(*) FROM CommonsPractices"), CultureInfo.InvariantCulture) >= PracticeLimit) return null;
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Execute(connection, null, "INSERT INTO CommonsPractices (PracticeId, Name, KeyHash, CreatedAt) VALUES ($id, $n, $h, $t)",
            ("$id", id), ("$n", name?.Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 100)] : null), ("$h", Hash(key)),
            ("$t", SqliteDatabase.ToText(_time.GetUtcNow())));
        return new CommonsEnrolment(id, key);
    }

    /// <summary>Removes a practice and everything it sent; false when there is no such practice.</summary>
    public bool Revoke(string practiceId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "DELETE FROM CommonsValues WHERE PracticeId = $p", ("$p", practiceId));
        var removed = Execute(connection, transaction, "DELETE FROM CommonsPractices WHERE PracticeId = $p", ("$p", practiceId));
        transaction.Commit();
        return removed > 0;
    }

    /// <summary>The practice whose key this is, or null.</summary>
    public string? PracticeOf(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100) return null;
        using var connection = Open();
        return Scalar(connection, null, "SELECT PracticeId FROM CommonsPractices WHERE KeyHash = $h", ("$h", Hash(key.Trim()))) as string;
    }

    public enum ReplaceOutcome
    {
        Replaced,
        AlreadyToday,
        Full
    }

    /// <summary>What <see cref="Replace"/> did, and how many values it dropped as implausible.</summary>
    public readonly record struct ReplaceResult(ReplaceOutcome Outcome, int Dropped = 0);

    /// <summary>
    /// Replaces what the practice sent before (checked by the caller); once a day, and never past <see cref="MaxRows"/>. Values implausible
    /// beside the other practices' median (<see cref="BenchmarkCommons.Plausible"/>) are dropped.
    /// </summary>
    public ReplaceResult Replace(string practiceId, CommonsContribution contribution)
    {
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var cells = contribution.Groups.GroupBy(g => (BenchmarkCommons.Norm(g.Modality), BenchmarkCommons.Norm(g.Manufacturer),
            BenchmarkCommons.Norm(g.Model), BenchmarkCommons.Norm(g.TestId), BenchmarkCommons.Norm(g.ResultUnit), g.Year)).ToList();
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        if (Scalar(connection, transaction, "SELECT LastContribution FROM CommonsPractices WHERE PracticeId = $p", ("$p", practiceId)) as string == today)
            return new ReplaceResult(ReplaceOutcome.AlreadyToday);
        var others = Convert.ToInt32(Scalar(connection, transaction, "SELECT COUNT(*) FROM CommonsValues WHERE PracticeId <> $p", ("$p", practiceId)),
            CultureInfo.InvariantCulture);
        if (others + cells.Count > MaxRows) return new ReplaceResult(ReplaceOutcome.Full);

        Execute(connection, transaction, "DELETE FROM CommonsValues WHERE PracticeId = $p", ("$p", practiceId));
        var now = SqliteDatabase.ToText(_time.GetUtcNow());
        var dropped = 0;
        foreach (var cell in cells)
        {
            var median = BenchmarkCommons.Median(OtherValues(connection, transaction, practiceId, cell.Key));
            var sent = cell.SelectMany(g => g.Values).Select(BenchmarkCommons.Round3).ToList();
            var values = sent.Where(v => BenchmarkCommons.Plausible(v, median)).OrderBy(v => v).Take(BenchmarkCommons.MaxValuesPerGroup).ToArray();
            dropped += sent.Count(v => !BenchmarkCommons.Plausible(v, median));
            if (values.Length == 0) continue;
            Execute(connection, transaction, """
                                             INSERT INTO CommonsValues (PracticeId, Modality, Manufacturer, Model, TestId, ResultUnit, Year, Vals, ReceivedAt)
                                             VALUES ($p, $mo, $ma, $m, $t, $u, $y, $v, $r)
                                             """,
                ("$p", practiceId), ("$mo", cell.Key.Item1), ("$ma", cell.Key.Item2), ("$m", cell.Key.Item3), ("$t", cell.Key.Item4),
                ("$u", cell.Key.Item5), ("$y", cell.Key.Year), ("$v", JsonSerializer.Serialize(values)), ("$r", now));
        }

        Execute(connection, transaction, "UPDATE CommonsPractices SET LastContribution = $d WHERE PracticeId = $p", ("$d", today), ("$p", practiceId));
        transaction.Commit();
        return new ReplaceResult(ReplaceOutcome.Replaced, dropped);
    }

    /// <summary>The other practices' values in one cell, per practice.</summary>
    private static List<double[]> OtherValues(SqliteConnection connection, SqliteTransaction transaction, string practiceId,
        (string Modality, string Manufacturer, string Model, string Test, string Unit, int Year) cell)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
                              SELECT Vals FROM CommonsValues WHERE PracticeId <> $p AND Modality = $mo AND Manufacturer = $ma AND Model = $m
                                  AND TestId = $t AND ResultUnit = $u AND Year = $y
                              """;
        foreach (var (name, value) in new (string, object)[]
                 {
                     ("$p", practiceId), ("$mo", cell.Modality), ("$ma", cell.Manufacturer), ("$m", cell.Model), ("$t", cell.Test), ("$u", cell.Unit),
                     ("$y", cell.Year)
                 })
            command.Parameters.AddWithValue(name, value);
        var lists = new List<double[]>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) lists.Add(JsonSerializer.Deserialize<double[]>(reader.GetString(0)) ?? []);
        return lists;
    }

    /// <summary>
    /// Each test and result unit of the model as <paramref name="readerPracticeId"/> sees it, from the other practices' values only: the
    /// latest year that may be shown, or only "not enough data".
    /// </summary>
    public CommonsBenchmarks Benchmarks(string readerPracticeId, string modality, string manufacturer, string model)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT TestId, ResultUnit, Year, PracticeId, Vals FROM CommonsValues WHERE Modality = $mo AND Manufacturer = $ma AND Model = $m AND PracticeId <> $reader";
        command.Parameters.AddWithValue("$reader", readerPracticeId);
        command.Parameters.AddWithValue("$mo", BenchmarkCommons.Norm(modality));
        command.Parameters.AddWithValue("$ma", BenchmarkCommons.Norm(manufacturer));
        command.Parameters.AddWithValue("$m", BenchmarkCommons.Norm(model));
        var rows = new List<(string Test, string Unit, int Year, string Practice, double[] Values)>();
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                rows.Add((reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetString(3),
                    JsonSerializer.Deserialize<double[]>(reader.GetString(4)) ?? []));

        var tests = rows.GroupBy(r => (r.Test, r.Unit)).OrderBy(g => g.Key.Test, StringComparer.Ordinal).ThenBy(g => g.Key.Unit, StringComparer.Ordinal)
            .Select(test =>
            {
                foreach (var year in test.GroupBy(r => r.Year).OrderByDescending(y => y.Key))
                {
                    var perPractice = year.Select(r => r.Values.Length).ToList();
                    if (!BenchmarkCommons.MayShow(perPractice)) continue;
                    var values = year.Select(r => r.Values).ToList();
                    var units = perPractice.Sum();
                    return units >= BenchmarkCommons.DecileUnits
                        ? new CommonsBenchmark(test.Key.Test, test.Key.Unit, true, year.Key, units, perPractice.Count, BenchmarkCommons.Cuts(values, 9))
                        : new CommonsBenchmark(test.Key.Test, test.Key.Unit, true, year.Key, units, perPractice.Count, Quartiles: BenchmarkCommons.Cuts(values, 3));
                }

                return new CommonsBenchmark(test.Key.Test, test.Key.Unit, false);
            }).ToList();
        return new CommonsBenchmarks(tests);
    }
}
