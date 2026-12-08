using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>Average, spread and pass rate of one test over a set of results.</summary>
public sealed record TestAverage(
    string TestId,
    string TestName,
    string? Section,
    string? Method,
    string? Unit,
    int Decimals,
    double? LimitMin,
    double? LimitMax,
    int Results,
    int Units,
    double? Mean,
    double? StandardDeviation,
    double? Min,
    double? Max,
    double? PassRate,
    ResultPoint Latest)
{
    public bool IsNumeric => Mean is not null;

    /// <summary>
    /// The unit's last three results of this test are trending away from its mean (<see cref="ControlLimits.IsTrending"/>); set by
    /// the Performance tab for one unit's own history, false elsewhere.
    /// </summary>
    public bool IsTrending { get; init; }
    public string DisplayName => string.IsNullOrWhiteSpace(Unit) ? TestName : $"{TestName} ({Unit})";
    public string MeanText => TestFormat.Number(Mean, Decimals);
    public string StandardDeviationText => TestFormat.Number(StandardDeviation, Decimals);
    public string RangeText => Min is null ? "—" : $"{TestFormat.Number(Min, Decimals)} – {TestFormat.Number(Max, Decimals)}";
    public bool HasPassRate => PassRate is not null;
    public bool AllWithinLimits => PassRate is >= 1;
    public bool SomeOutsideLimits => PassRate is < 1;
    public string PassRateText => PassRate is { } p ? $"{p * 100:0} %" : "—";
    public string LimitText => TestFormat.Limits(LimitMin, LimitMax, Decimals, Unit, TestMethods.Is(Method, TestMethods.Checklist));
    public string LatestText => Latest.Value is { } v ? TestFormat.Number(v, Decimals) : Latest.Status;
    public string LatestDate => Latest.Date.ToString("yyyy-MM-dd");
    public string LatestStatus => Latest.Status;
    public bool LatestPassed => Latest.Status == TestStatus.Pass;
    public bool LatestFailed => Latest.Status == TestStatus.Fail;
}

/// <summary>The yearly mean of one test.</summary>
public sealed record YearPoint(int Year, double Mean, int Units);

/// <summary>Averages over stored results. Pure functions, so they're easy to test.</summary>
public static class TestStatistics
{
    /// <summary>
    /// One <see cref="TestAverage"/> per test (in first-seen order). Passed, failed and Recorded results count
    /// (incomplete and not-performed tests are left out); a Recorded result adds its value to the average and the
    /// history but is left out of the pass rate. With <paramref name="idsOf"/>, results under a test's previous ids
    /// are joined to the test's current id (the id set is built by <c>ResolvedSuite.IdsOf</c>).
    /// </summary>
    public static List<TestAverage> Summarize(IEnumerable<ResultPoint> points, Func<string, IReadOnlyList<string>>? idsOf = null)
    {
        var averages = new List<TestAverage>();
        var all = ByBaseTest(points).Where(Counts).ToList();
        var map = KeyMap(all, idsOf);
        foreach (var group in all.GroupBy(p => KeyOf(map, p.TestId), StringComparer.OrdinalIgnoreCase))
        {
            var list = group.ToList();
            var latest = list.MaxBy(p => (p.Date, p.SessionId))!;
            var values = list.Where(p => p.Value is not null).Select(p => p.Value!.Value).ToList();
            double? mean = values.Count > 0 ? values.Average() : null;
            double? sd = values.Count > 1 ? StandardDeviation(values) : values.Count == 1 ? 0 : null;
            averages.Add(new TestAverage(group.Key, latest.TestName, latest.Section, latest.Method, latest.Unit, latest.Decimals,
                latest.LimitMin, latest.LimitMax, list.Count, list.Select(p => p.UnitId).Distinct().Count(),
                mean, sd, values.Count > 0 ? values.Min() : null, values.Count > 0 ? values.Max() : null,
                RateOf(list), latest));
        }

        return averages;
    }

    /// <summary>The same as the other <c>Summarize</c>, joining previous ids through the resolved suite.</summary>
    public static List<TestAverage> Summarize(IEnumerable<ResultPoint> points, Suites.ResolvedSuite suite) =>
        Summarize(points, suite.IdsOf);

    /// <summary>Fraction of judged results (Pass or Fail) that passed, or null when there are none. Recorded results are left out of both numbers.</summary>
    public static double? PassRate(IEnumerable<ResultPoint> points) => RateOf(points.Where(Counts).ToList());

    private static double? RateOf(IReadOnlyList<ResultPoint> list)
    {
        var judged = list.Count(p => p.Status is TestStatus.Pass or TestStatus.Fail);
        return judged == 0 ? null : list.Count(p => p.Status == TestStatus.Pass) / (double)judged;
    }

    /// <summary>
    /// Yearly means of one test's values, Recorded values included (each unit's results averaged first, so busy units
    /// don't dominate). With <paramref name="idsOf"/>, results under the test's previous ids are joined.
    /// </summary>
    public static List<YearPoint> ByYear(IEnumerable<ResultPoint> points, string testId, Func<string, IReadOnlyList<string>>? idsOf = null)
    {
        var ids = idsOf?.Invoke(testId) ?? new[] { testId };
        return ByBaseTest(points).Where(p => Counts(p) && p.Value is not null && ids.Contains(p.TestId, StringComparer.OrdinalIgnoreCase))
            .GroupBy(p => p.Date.Year)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var perUnit = g.GroupBy(p => p.UnitId).Select(u => u.Average(p => p.Value!.Value)).ToList();
                return new YearPoint(g.Key, perUnit.Average(), perUnit.Count);
            })
            .ToList();
    }

    /// <summary>The same as the other <c>ByYear</c>, joining previous ids through the resolved suite.</summary>
    public static List<YearPoint> ByYear(IEnumerable<ResultPoint> points, string testId, Suites.ResolvedSuite suite) =>
        ByYear(points, testId, suite.IdsOf);

    /// <summary>
    /// How far a unit's average is from the fleet's, in fleet standard deviations (null when the fleet
    /// has no spread to compare with).
    /// </summary>
    public static double? ZScore(double? unitMean, TestAverage fleet) =>
        unitMean is { } u && fleet is { Mean: { } m, StandardDeviation: { } sd } && sd > 1e-12 ? (u - m) / sd : null;

    public static double StandardDeviation(IReadOnlyList<double> values)
    {
        if (values.Count < 2) return 0;
        var mean = values.Average();
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1));
    }

    /// <summary>
    /// The points with each for-each instance (<c>testId@component</c>, architecture.md D119) under its suite test's id and name, so
    /// the components of every unit pool into one average.
    /// </summary>
    public static IEnumerable<ResultPoint> ByBaseTest(IEnumerable<ResultPoint> points) =>
        points.Select(p => Suites.Formulas.ForEachKinds.IsInstanceId(p.TestId)
            ? p with { TestId = Suites.Formulas.ForEachKinds.BaseId(p.TestId), TestName = BaseName(p.TestName) }
            : p);

    /// <summary>A for-each instance's name without its component part ("Gain — L12-5 (SN 4)" → "Gain").</summary>
    private static string BaseName(string name)
    {
        var dash = name.LastIndexOf(" — ", StringComparison.Ordinal);
        return dash > 0 ? name[..dash] : name;
    }

    /// <summary>Results that take part in averages and history: Pass, Fail and Recorded.</summary>
    private static bool Counts(ResultPoint p) => p.Status is TestStatus.Pass or TestStatus.Fail or TestStatus.Recorded;

    // Maps every id of the id set of each stored id to the set's first (current) id, so a test with results only under an old id lands under its current id.
    private static Dictionary<string, string> KeyMap(IReadOnlyList<ResultPoint> points, Func<string, IReadOnlyList<string>>? idsOf)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (idsOf is null) return map;
        foreach (var id in points.Select(p => p.TestId).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var set = idsOf(id);
            if (set.Count == 0) continue;
            foreach (var other in set) map[other] = set[0];
        }
        return map;
    }

    private static string KeyOf(Dictionary<string, string> map, string id) => map.TryGetValue(id, out var current) ? current : id;
}
