using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>One stored result of a test in a completed session (<see cref="TestManager.GetTestHistory"/>).</summary>
public sealed record TestHistoryRow(int UnitId, int SessionId, DateTime TestDate, string Status, double? Value);

/// <summary>How a suite test is used on real visits (SUI.05): runs, Not performed, fails, and the median time of its group.</summary>
public sealed record TestUsageStats(int Runs, int NotPerformed, int Failed, int Units, double? GroupMinutes)
{
    /// <summary>"Run 42 times on 12 units · Not performed 3 (7 %) · Failed 5 (12 %) · group median 12 min"; "Not run yet" when never run.</summary>
    public string Text
    {
        get
        {
            if (Runs == 0) return "Not run yet on a completed test.";
            var parts = new List<string> { $"Run {Runs} {(Runs == 1 ? "time" : "times")} on {Units} {(Units == 1 ? "unit" : "units")}" };
            parts.Add($"Not performed {NotPerformed} ({Percent(NotPerformed)})");
            parts.Add($"Failed {Failed} ({Percent(Failed)})");
            if (GroupMinutes is { } m) parts.Add($"group median {Suites.SuiteMinutes.Text(m)}");
            return string.Join(" · ", parts);
        }
    }

    private string Percent(int n) => (n * 100.0 / Runs).ToString("0", CultureInfo.CurrentCulture) + " %";
}

/// <summary>The limit check against real results (SUI.06): how many units' latest results the limits now set would fail.</summary>
/// <param name="Units">Units with a latest numeric result.</param>
/// <param name="Failing">Of those, how many the limits would fail.</param>
public sealed record LimitFleetCheck(int Units, int Failing)
{
    /// <summary>The share of units that would fail (0 to 1).</summary>
    public double Share => Units == 0 ? 0 : (double)Failing / Units;

    /// <summary>True when the limits would fail more than 10 % of units, or none at all while there are at least 5 units to judge.</summary>
    public bool IsSuspicious => Units >= TestUsage.MinimumUnits && (Share > TestUsage.TooManyShare || Failing == 0);

    /// <summary>"These limits would fail 14 of 40 units (35 %) on their last results." and, when suspicious, why that is worth a look.</summary>
    public string Text
    {
        get
        {
            if (Units == 0) return string.Empty;
            var head = $"These limits would fail {Failing} of {Units} {(Units == 1 ? "unit" : "units")} ({(Share * 100).ToString("0", CultureInfo.CurrentCulture)} %) on their last results.";
            if (!IsSuspicious) return head;
            return head + (Failing == 0 ? " No unit fails: check the limits are not too wide." : " That is more than 10 %: check the limits are not too tight.");
        }
    }
}

/// <summary>Usage statistics and the fleet limit check of one suite test from its stored results (SUI.05, SUI.06). Pure.</summary>
public static class TestUsage
{
    /// <summary>The fewest units the limit check judges.</summary>
    public const int MinimumUnits = 5;

    /// <summary>More than this share failing is flagged.</summary>
    public const double TooManyShare = 0.10;

    /// <summary>The usage of a test from its history.</summary>
    public static TestUsageStats Stats(IReadOnlyList<TestHistoryRow> history, double? groupMinutes) =>
        new(history.Count,
            history.Count(h => string.Equals(h.Status, TestStatus.NotPerformed, StringComparison.OrdinalIgnoreCase)),
            history.Count(h => string.Equals(h.Status, TestStatus.Fail, StringComparison.OrdinalIgnoreCase)),
            history.Select(h => h.UnitId).Distinct().Count(),
            groupMinutes);

    /// <summary>
    /// How many units' latest numeric results fall outside <paramref name="min"/> / <paramref name="max"/>; null when the limits are not
    /// plain numbers (a formula limit or a pass condition) or there are none.
    /// </summary>
    public static LimitFleetCheck? CheckLimits(IReadOnlyList<TestHistoryRow> history, double? min, double? max, bool minExclusive = false, bool maxExclusive = false)
    {
        if (min is null && max is null) return null;
        var latest = history.Where(h => h.Value is not null).GroupBy(h => h.UnitId)
            .Select(g => g.OrderBy(h => h.TestDate).ThenBy(h => h.SessionId).Last().Value!.Value).ToList();
        var failing = latest.Count(v =>
            min is { } lo && (minExclusive ? v <= lo : v < lo) ||
            max is { } hi && (maxExclusive ? v >= hi : v > hi));
        return new LimitFleetCheck(latest.Count, failing);
    }

    /// <summary>A limit text as a plain number, or null for a blank or a formula.</summary>
    public static double? Literal(string? limit) =>
        double.TryParse(limit?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
