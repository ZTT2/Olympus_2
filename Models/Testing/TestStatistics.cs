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
    /// One <see cref="TestAverage"/> per test (in first-seen order). Only passed or failed results count:
    /// incomplete and not-performed tests are left out.
    /// </summary>
    public static List<TestAverage> Summarize(IEnumerable<ResultPoint> points)
    {
        var averages = new List<TestAverage>();
        foreach (var group in points.Where(Counts).GroupBy(p => p.TestId, StringComparer.OrdinalIgnoreCase))
        {
            var list = group.ToList();
            var latest = list.MaxBy(p => (p.Date, p.SessionId))!;
            var values = list.Where(p => p.Value is not null).Select(p => p.Value!.Value).ToList();
            double? mean = values.Count > 0 ? values.Average() : null;
            double? sd = values.Count > 1 ? StandardDeviation(values) : values.Count == 1 ? 0 : null;
            averages.Add(new TestAverage(group.Key, latest.TestName, latest.Section, latest.Method, latest.Unit, latest.Decimals,
                latest.LimitMin, latest.LimitMax, list.Count, list.Select(p => p.UnitId).Distinct().Count(),
                mean, sd, values.Count > 0 ? values.Min() : null, values.Count > 0 ? values.Max() : null,
                list.Count(p => p.Status == TestStatus.Pass) / (double)list.Count, latest));
        }

        return averages;
    }

    /// <summary>Fraction of counted results that passed, or null when there are none.</summary>
    public static double? PassRate(IEnumerable<ResultPoint> points)
    {
        var counted = points.Where(Counts).ToList();
        return counted.Count == 0 ? null : counted.Count(p => p.Status == TestStatus.Pass) / (double)counted.Count;
    }

    /// <summary>Yearly means of one test's values (each unit's results averaged first, so busy units don't dominate).</summary>
    public static List<YearPoint> ByYear(IEnumerable<ResultPoint> points, string testId) =>
        points.Where(p => Counts(p) && p.Value is not null && string.Equals(p.TestId, testId, StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => p.Date.Year)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var perUnit = g.GroupBy(p => p.UnitId).Select(u => u.Average(p => p.Value!.Value)).ToList();
                return new YearPoint(g.Key, perUnit.Average(), perUnit.Count);
            })
            .ToList();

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

    private static bool Counts(ResultPoint p) => p.Status is TestStatus.Pass or TestStatus.Fail;
}
