using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Reporting;

/// <summary>One result's change since the previous test session: the value then, the value now and the change as text ("+18 %").</summary>
public sealed record ResultChange(TestResult Result, double Previous, double Current, double? RelativeChange, string ChangeText);

/// <summary>What changed between two test sessions of a unit (RPT.13): tests that fail now and passed (or were not done) before, and tests that recovered.</summary>
public sealed record SessionChanges(IReadOnlyList<TestResult> NewFails, IReadOnlyList<TestResult> Recovered)
{
    /// <summary>No previous test session: nothing to compare.</summary>
    public static SessionChanges None { get; } = new(Array.Empty<TestResult>(), Array.Empty<TestResult>());
}

/// <summary>
/// Plain reads of a test session's results for the report blocks that explain them (RPT.05 findings narrative, RPT.06 failed-test
/// sections, RPT.12 near-limit band, RPT.13 since-last-visit): which results are near their limit, which need attention, the largest
/// change since the previous test session and what changed between two sessions. Pure: no database, no report context.
/// </summary>
public static class ResultInsights
{
    /// <summary>The largest near-limit band a template may set, in percent.</summary>
    public const double MaxNearLimitPercent = 50;

    /// <summary>
    /// True when a passing value lies within <paramref name="percent"/> % of a limit: of the span between the limits when both are
    /// set, else of the one limit's size. Off (false) when the percent is 0 or less, or when there is no limit to be near.
    /// </summary>
    public static bool IsNearLimit(double value, double? min, double? max, double percent)
    {
        if (percent <= 0 || double.IsNaN(value)) return false;
        var share = percent / 100.0;
        if (min is { } lo && max is { } hi)
        {
            var band = Math.Abs(hi - lo) * share;
            return band > 0 && (value - lo <= band || hi - value <= band) && value >= lo && value <= hi;
        }

        if (max is { } upper)
        {
            var band = Math.Abs(upper) * share;
            return band > 0 && value <= upper && upper - value <= band;
        }

        if (min is { } lower)
        {
            var band = Math.Abs(lower) * share;
            return band > 0 && value >= lower && value - lower <= band;
        }

        return false;
    }

    /// <summary>True for a passing numeric result near its limit (see <see cref="IsNearLimit(double,double?,double?,double)"/>).</summary>
    public static bool IsNearLimit(TestResult result, double percent) =>
        result.Status == TestStatus.Pass && result.ResultValue is { } value && IsNearLimit(value, result.LimitMin, result.LimitMax, percent);

    /// <summary>The results that were tested and judged (Pass or Fail): the "of N tests" of the findings narrative.</summary>
    public static IReadOnlyList<TestResult> Judged(IEnumerable<TestResult> results) =>
        results.Where(r => r.Status is TestStatus.Pass or TestStatus.Fail).ToList();

    /// <summary>The results that need attention: every failure, and passing results near their limit when the band is on.</summary>
    public static IReadOnlyList<TestResult> NeedingAttention(IEnumerable<TestResult> results, double nearLimitPercent) =>
        results.Where(r => r.Status == TestStatus.Fail || IsNearLimit(r, nearLimitPercent)).ToList();

    /// <summary>
    /// The change of one result since <paramref name="previous"/> (its value then), or null without a value now. The text is a
    /// percentage ("+18 %") when the previous value is not zero, else the difference in the result's unit ("+0.4 HU").
    /// </summary>
    public static ResultChange? Change(TestResult result, double? previous)
    {
        if (previous is not { } then || result.ResultValue is not { } now) return null;
        var decimals = Math.Clamp(result.Decimals, 0, 6);
        double? relative = Math.Abs(then) > 1e-12 ? (now - then) / Math.Abs(then) : null;
        string text;
        if (relative is { } r)
        {
            var percent = Math.Round(r * 100, 0);
            text = (percent < 0 ? "-" : "+") + Math.Abs(percent).ToString("0", CultureInfo.CurrentCulture) + " %";
        }
        else
        {
            var diff = Math.Round(now - then, decimals);
            text = (diff < 0 ? "-" : "+") + TestFormat.Number(Math.Abs(diff), decimals) + (string.IsNullOrWhiteSpace(result.ResultUnit) ? "" : " " + result.ResultUnit.Trim());
        }

        return new ResultChange(result, then, now, relative, text);
    }

    /// <summary>The change that is largest in size (relative changes first, by their size; then absolute ones), or null when none.</summary>
    public static ResultChange? Largest(IEnumerable<ResultChange?> changes) =>
        changes.Where(c => c is not null && Math.Abs(c.Current - c.Previous) > 1e-12)
            .OrderByDescending(c => c!.RelativeChange is null ? 0 : 1)
            .ThenByDescending(c => Math.Abs(c!.RelativeChange ?? c.Current - c.Previous))
            .FirstOrDefault();

    /// <summary>
    /// What changed between the previous and the current test session: a test that fails now and did not fail then is a new fail;
    /// one that failed then and passes now has recovered. Results are matched by test id (case ignored), through
    /// <paramref name="sameTest"/> when given (a suite's renamed ids).
    /// </summary>
    public static SessionChanges Compare(IReadOnlyList<TestResult> current, IReadOnlyList<TestResult>? previous,
        Func<string, IReadOnlyCollection<string>>? sameTest = null)
    {
        if (previous is null) return SessionChanges.None;
        TestResult? Then(TestResult now)
        {
            var ids = sameTest?.Invoke(now.TestId) ?? new[] { now.TestId };
            return previous.FirstOrDefault(p => ids.Contains(p.TestId, StringComparer.OrdinalIgnoreCase));
        }

        var newFails = current.Where(r => r.Status == TestStatus.Fail && Then(r)?.Status != TestStatus.Fail).ToList();
        var recovered = current.Where(r => r.Status == TestStatus.Pass && Then(r)?.Status == TestStatus.Fail).ToList();
        return new SessionChanges(newFails, recovered);
    }

    /// <summary>
    /// Splits notes written with a standard finding ("finding … Recommendation: …") into the finding and the recommendation;
    /// notes without the label are all finding.
    /// </summary>
    public static (string Finding, string? Recommendation) SplitNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return (string.Empty, null);
        var at = notes.IndexOf(StandardFindings.RecommendationLabel, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return (notes.Trim(), null);
        var recommendation = notes[(at + StandardFindings.RecommendationLabel.Length)..].Trim();
        return (notes[..at].Trim(), recommendation.Length == 0 ? null : recommendation);
    }
}
