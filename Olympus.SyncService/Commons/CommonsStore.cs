using System.Globalization;
using System.Text.Json;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Commons;

/// <summary>
/// The benchmark commons (B3.34, glossary: Benchmark commons): per make and model and test, the anonymous unit values each practice sent,
/// in table <c>CommonsValues</c> (service-only, never synced, created here). A row holds one practice's sorted numbers for one model, test
/// and year: no unit, site, serial, person or date finer than the year reaches the service. A practice's new contribution replaces its old
/// one. Reads give cut points only when <see cref="BenchmarkCommons.MinimumPractices"/> practices sent the model's test (k-anonymity).
/// </summary>
public sealed class CommonsStore
{
    private readonly SqliteDatabase _db;
    private readonly TimeProvider _time;

    public CommonsStore(SqliteDatabase db, TimeProvider time)
    {
        _db = db;
        _time = time;
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
                              CREATE TABLE IF NOT EXISTS CommonsValues (
                                  PracticeKey TEXT NOT NULL, Modality TEXT NOT NULL, Manufacturer TEXT NOT NULL, Model TEXT NOT NULL,
                                  TestId TEXT NOT NULL, Year INTEGER NOT NULL, Vals TEXT NOT NULL, ReceivedAt TEXT NOT NULL,
                                  PRIMARY KEY (PracticeKey, Modality, Manufacturer, Model, TestId, Year));
                              CREATE INDEX IF NOT EXISTS IX_CommonsValues_Model ON CommonsValues (Modality, Manufacturer, Model);
                              """;
        command.ExecuteNonQuery();
    }

    /// <summary>Replaces everything the practice sent before with this contribution (checked by the caller).</summary>
    public int Replace(CommonsContribution contribution)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM CommonsValues WHERE PracticeKey = $p";
            delete.Parameters.AddWithValue("$p", contribution.PracticeKey.ToLowerInvariant());
            delete.ExecuteNonQuery();
        }

        var now = SqliteDatabase.ToText(_time.GetUtcNow());
        var written = 0;
        foreach (var g in contribution.Groups.GroupBy(g => (BenchmarkCommons.Norm(g.Modality), BenchmarkCommons.Norm(g.Manufacturer),
                     BenchmarkCommons.Norm(g.Model), BenchmarkCommons.Norm(g.TestId), g.Year)))
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                                 INSERT INTO CommonsValues (PracticeKey, Modality, Manufacturer, Model, TestId, Year, Vals, ReceivedAt)
                                 VALUES ($p, $mo, $ma, $m, $t, $y, $v, $r)
                                 """;
            insert.Parameters.AddWithValue("$p", contribution.PracticeKey.ToLowerInvariant());
            insert.Parameters.AddWithValue("$mo", g.Key.Item1);
            insert.Parameters.AddWithValue("$ma", g.Key.Item2);
            insert.Parameters.AddWithValue("$m", g.Key.Item3);
            insert.Parameters.AddWithValue("$t", g.Key.Item4);
            insert.Parameters.AddWithValue("$y", g.Key.Year);
            insert.Parameters.AddWithValue("$v", JsonSerializer.Serialize(g.SelectMany(x => x.Values).OrderBy(v => v).ToArray()));
            insert.Parameters.AddWithValue("$r", now);
            insert.ExecuteNonQuery();
            written++;
        }

        transaction.Commit();
        return written;
    }

    /// <summary>Each test of the model: practices, units, and the cut points once enough practices sent it.</summary>
    public CommonsBenchmarks Benchmarks(string modality, string manufacturer, string model)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT TestId, PracticeKey, Vals FROM CommonsValues WHERE Modality = $mo AND Manufacturer = $ma AND Model = $m";
        command.Parameters.AddWithValue("$mo", BenchmarkCommons.Norm(modality));
        command.Parameters.AddWithValue("$ma", BenchmarkCommons.Norm(manufacturer));
        command.Parameters.AddWithValue("$m", BenchmarkCommons.Norm(model));
        var rows = new List<(string Test, string Practice, double[] Values)>();
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                rows.Add((reader.GetString(0), reader.GetString(1), JsonSerializer.Deserialize<double[]>(reader.GetString(2)) ?? []));

        var tests = rows.GroupBy(r => r.Test, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
        {
            var practices = g.Select(r => r.Practice).Distinct(StringComparer.Ordinal).Count();
            var values = g.SelectMany(r => r.Values).ToList();
            return new CommonsBenchmark(g.Key, practices, values.Count,
                practices >= BenchmarkCommons.MinimumPractices ? BenchmarkCommons.Cuts(values) : null);
        }).ToList();
        return new CommonsBenchmarks(tests);
    }

    /// <summary>How many practices have sent anything (for the log line).</summary>
    public int Practices()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(DISTINCT PracticeKey) FROM CommonsValues";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }
}
