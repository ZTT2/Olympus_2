using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>
/// A unit's pass rate over its last tests, oldest first (glossary: unit trend, SWS.10): the share of judged results that passed in
/// each completed test, and whether it is falling (the shared trend statistics, block #6).
/// </summary>
public sealed record UnitTrend(IReadOnlyList<double> PassRates, IReadOnlyList<DateTime> Dates, bool IsFalling)
{
    public bool HasPoints => PassRates.Count >= 2;

    /// <summary>How many of the tests were imported from before Olympus (Q37); the tip says so.</summary>
    public int Imported { get; init; }

    /// <summary>"Pass rate of the last 5 tests: 100%, 100%, 94%, 90%, 88% · falling".</summary>
    public string Tip => PassRates.Count == 0 ? "No judged results yet"
        : $"Pass rate of the last {PassRates.Count.Plural("test")}: " +
          string.Join(", ", PassRates.Select(p => p.ToString("P0", CultureInfo.CurrentCulture))) + (IsFalling ? " · falling" : string.Empty) +
          (Imported > 0 ? $" · {Imported} imported, not done in Olympus" : string.Empty);
}

/// <summary>Builds <see cref="UnitTrend"/>s (pure).</summary>
public static class UnitTrends
{
    /// <summary>How many of a unit's latest tests the trend shows.</summary>
    public const int Points = 8;

    /// <summary>The run of falling or below-baseline tests that marks a trend as falling (fewer than QC's: tests are months apart).</summary>
    public const int Run = 3;

    /// <summary>
    /// The trend of each unit from its completed tests (any order): only tests with a judged result count; a unit's newest
    /// <see cref="Points"/> are kept.
    /// </summary>
    public static IReadOnlyDictionary<int, UnitTrend> Build(IEnumerable<(int UnitId, DateTime TestDate, SessionResultCount? Count)> tests) =>
        Build(tests.Select(t => (t.UnitId, t.TestDate, t.Count, false)));

    /// <summary>As above, with which tests were imported (Q37).</summary>
    public static IReadOnlyDictionary<int, UnitTrend> Build(IEnumerable<(int UnitId, DateTime TestDate, SessionResultCount? Count, bool Imported)> tests) =>
        tests.Where(t => t.Count is { Judged: > 0 })
            .GroupBy(t => t.UnitId)
            .ToDictionary(g => g.Key, g =>
            {
                var points = g.OrderBy(t => t.TestDate).TakeLast(Points).ToList();
                var rates = points.Select(t => (double)t.Count!.Passed / t.Count.Judged).ToList();
                return new UnitTrend(rates, points.Select(t => t.TestDate).ToList(), IsFalling(rates)) { Imported = points.Count(t => t.Imported) };
            });

    /// <summary>
    /// True when the pass rate has dropped: the drift rule (block #6) with a short run, or the last value below the first by a tenth
    /// or more while it never went back up.
    /// </summary>
    public static bool IsFalling(IReadOnlyList<double> rates)
    {
        if (rates.Count < 2) return false;
        if (TrendStatistics.Drift(rates, low: 0, high: null, run: Run) is { Up: false }) return true;
        var tail = rates.TakeLast(Run).ToList();
        var nonRising = tail.Zip(tail.Skip(1), (a, b) => b <= a).All(x => x);
        return tail.Count >= 2 && nonRising && tail[0] - tail[^1] >= 0.1;
    }
}
