using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// The recent results of each test on one unit (TST.08): the values of the last completed test sessions, oldest first, for the card's
/// sparkline and the drift words from <see cref="TrendStatistics"/>.
/// </summary>
public static class ResultHistory
{
    /// <summary>How many earlier results the card's sparkline shows.</summary>
    public const int DefaultCount = 5;

    /// <summary>
    /// The values of each test id in the last <paramref name="count"/> completed sessions of the unit up to <paramref name="onOrBefore"/>
    /// (not <paramref name="excludeSessionId"/>), oldest first; tests with no value are left out.
    /// </summary>
    public static Dictionary<string, List<double>> Recent(int unitId, int? excludeSessionId, DateTime onOrBefore, int count = DefaultCount)
    {
        var rows = Db.Query($"""
                            SELECT r.TestID, r.ResultValue FROM TestResults r
                            JOIN (SELECT ID, TestDate FROM TestSessions
                                  WHERE UnitID = $u AND {TestManager.StoredStatus("TestSessions")} AND ID IS NOT $x AND TestDate <= $d AND {TestManager.ShownTo("TestSessions", "$x")}
                                  ORDER BY TestDate DESC, ID DESC LIMIT $n) s ON s.ID = r.SessionID
                            WHERE r.ResultValue IS NOT NULL
                            ORDER BY s.TestDate, s.ID
                            """,
            r => (TestId: r.GetString(0), Value: r.GetDouble(1)),
            ("$u", unitId), ("$x", excludeSessionId), ("$d", onOrBefore.Date.AddDays(1).AddTicks(-1)), ("$n", count));
        return rows.GroupBy(r => r.TestId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(r => r.Value).ToList(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>"Trending up, limit 10 %" style words for a card: the drift found, or the spread; empty below three values.</summary>
    public static string Words(IReadOnlyList<double> values, double? low, double? high)
    {
        if (values.Count < 3) return string.Empty;
        if (TrendStatistics.Drift(values, low, high, run: Math.Min(TrendStatistics.DefaultRun, values.Count)) is { } drift)
            return drift.Up ? "Trending up" : "Trending down";
        return "Steady";
    }
}
