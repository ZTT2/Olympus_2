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
    public static Dictionary<string, List<double>> Recent(int unitId, int? excludeSessionId, DateTime onOrBefore, int count = DefaultCount) =>
        RecentDated(unitId, excludeSessionId, onOrBefore, count)
            .ToDictionary(p => p.Key, p => p.Value.Select(v => v.Value).ToList(), StringComparer.OrdinalIgnoreCase);

    /// <summary><see cref="Recent"/> with each value's test date (B3.21: the crossing-date projection needs the time between them).</summary>
    public static Dictionary<string, List<(DateTime At, double Value)>> RecentDated(int unitId, int? excludeSessionId, DateTime onOrBefore, int count = DefaultCount)
    {
        var rows = Db.Query($"""
                            SELECT r.TestID, r.ResultValue, s.TestDate FROM TestResults r
                            JOIN (SELECT ID, TestDate FROM TestSessions
                                  WHERE UnitID = $u AND {TestManager.StoredStatus("TestSessions")} AND ID IS NOT $x AND TestDate <= $d AND {TestManager.ShownTo("TestSessions", "$x")}
                                  ORDER BY TestDate DESC, ID DESC LIMIT $n) s ON s.ID = r.SessionID
                            WHERE r.ResultValue IS NOT NULL
                            ORDER BY s.TestDate, s.ID
                            """,
            r => (TestId: r.GetString(0), Value: r.GetDouble(1), At: r.Date(2) ?? DateTime.MinValue),
            ("$u", unitId), ("$x", excludeSessionId), ("$d", onOrBefore.Date.AddDays(1).AddTicks(-1)), ("$n", count));
        return rows.GroupBy(r => r.TestId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(r => (r.At, r.Value)).ToList(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>"Trending up, limit 10 %" style words for a card: the drift found, or the spread; empty below three values.</summary>
    public static string Words(IReadOnlyList<double> values, double? low, double? high, IReadOnlyList<DateTime>? dates = null)
    {
        if (values.Count < 3) return string.Empty;
        if (TrendStatistics.Drift(values, low, high, run: Math.Min(TrendStatistics.DefaultRun, values.Count)) is { } drift)
        {
            var words = drift.Up ? "Trending up" : "Trending down";
            // B3.21: with dates, when the trend reaches its limit at this rate.
            if (dates is { } d && d.Count == values.Count && TrendCrossings.ForDrift(drift, d, values, low, high) is { } crossing)
                words += ", " + TrendCrossings.ShortText(crossing);
            return words;
        }

        return "Steady";
    }
}
