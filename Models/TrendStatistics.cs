using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>What kind of drift a series shows (<see cref="TrendStatistics.Drift"/>).</summary>
public enum TrendDriftKind
{
    /// <summary>The last values all sit on one side of the mean of the values before them, moving the same way.</summary>
    RunMoving,

    /// <summary>The last values all sit on one side of the mean of the values before them.</summary>
    RunOneSide,

    /// <summary>The last values move the same way, toward a limit, with no baseline before them.</summary>
    TowardLimit
}

/// <summary>A drift found in a series (shared block #6): its direction, kind, the baseline mean (when there is one) and the limit it moves toward.</summary>
public sealed record TrendDrift(bool Up, TrendDriftKind Kind, int Run, double? Mean, double? Limit, double Last);

/// <summary>Mean and sample standard deviation of a set of values, and mean ± <c>k</c> SD.</summary>
public sealed record TrendSpread(int Count, double Mean, double Sd)
{
    public double Low(double k = 2) => Mean - k * Sd;
    public double High(double k = 2) => Mean + k * Sd;
}

/// <summary>One stretch of time in which a series had the same limits: from <see cref="From"/> (null: from the start) until <see cref="Until"/> (null: still in force).</summary>
public sealed record LimitPeriod(DateTime? From, DateTime? Until, double? Low, double? High);

/// <summary>A limit change: when, which side (low or high), and the value before it.</summary>
public sealed record LimitChange(DateTime At, bool IsLow, double? OldValue);

/// <summary>
/// Trend statistics on a series of values with optional limits (shared block #6, pure): early drift / out-of-trend detection,
/// mean and SD (limits suggested from a baseline), the z-score of recent values against their own baseline, outliers among
/// several series, and limit periods rebuilt from limit changes. QC uses it (QC.01, QC.02, QC.04, QC.09, QC.17); test results,
/// test equipment, dosimetry and the other trend pages can use the same rules.
/// </summary>
public static class TrendStatistics
{
    /// <summary>The values in a row that make a drift.</summary>
    public const int DefaultRun = 5;

    /// <summary>
    /// Early drift of a series (oldest first) before it fails: the last <paramref name="run"/> values all on one side of the mean
    /// of at least <paramref name="run"/> values before them, or (with no such baseline) moving the same way <paramref name="run"/>
    /// times toward a set limit. Null when there is none, or when <paramref name="lastFailed"/> (out of limit is not drift).
    /// </summary>
    public static TrendDrift? Drift(IReadOnlyList<double> values, double? low, double? high, bool lastFailed = false, int run = DefaultRun)
    {
        if (values.Count < run || lastFailed) return null;
        var tail = values.Skip(values.Count - run).ToList();
        var before = values.Take(values.Count - run).ToList();
        bool rising = true, falling = true;
        for (var i = 1; i < tail.Count; i++)
        {
            rising &= tail[i] > tail[i - 1];
            falling &= tail[i] < tail[i - 1];
        }

        if (before.Count >= run)
        {
            var mean = before.Average();
            var above = tail.All(v => v > mean);
            var below = tail.All(v => v < mean);
            if (above || below)
                return new TrendDrift(above, above && rising || below && falling ? TrendDriftKind.RunMoving : TrendDriftKind.RunOneSide,
                    run, mean, above ? high : low, tail[^1]);
        }

        if (rising && high is { } h) return new TrendDrift(true, TrendDriftKind.TowardLimit, run, null, h, tail[^1]);
        if (falling && low is { } l) return new TrendDrift(false, TrendDriftKind.TowardLimit, run, null, l, tail[^1]);
        return null;
    }

    /// <summary>Mean and sample SD of the values; null for fewer than two.</summary>
    public static TrendSpread? Spread(IReadOnlyCollection<double> values)
    {
        if (values.Count < 2) return null;
        var mean = values.Average();
        return new TrendSpread(values.Count, mean, Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1)));
    }

    /// <summary>
    /// The mean of the last <paramref name="recent"/> values as a z-score against the values before them (at least
    /// <paramref name="minBaseline"/>); null when there are too few or the baseline does not vary.
    /// </summary>
    public static double? RecentZ(IReadOnlyList<double> values, int recent = 3, int minBaseline = 5)
    {
        if (values.Count < recent + minBaseline) return null;
        var spread = Spread(values.Take(values.Count - recent).ToList());
        if (spread is null || spread.Sd < 1e-9) return null;
        return (values.Skip(values.Count - recent).Average() - spread.Mean) / spread.Sd;
    }

    /// <summary>
    /// Series whose mean is an outlier among the others: more than <paramref name="k"/> SD of the other series' values away from
    /// their mean. Each series needs at least three values, the others together at least five.
    /// </summary>
    public static HashSet<TKey> Outliers<TKey>(IReadOnlyDictionary<TKey, IReadOnlyList<double>> series, double k = 2) where TKey : notnull
    {
        var outliers = new HashSet<TKey>();
        foreach (var (key, values) in series)
        {
            if (values.Count < 3) continue;
            var others = series.Where(kv => !kv.Key.Equals(key)).SelectMany(kv => kv.Value).ToList();
            if (others.Count < 5 || Spread(others) is not { } spread) continue;
            if (Math.Abs(values.Average() - spread.Mean) > k * Math.Max(spread.Sd, 1e-9)) outliers.Add(key);
        }

        return outliers;
    }

    /// <summary>The limit periods, oldest first, from the current limits and the changes (any order); one period when none.</summary>
    public static IReadOnlyList<LimitPeriod> LimitPeriods(double? low, double? high, IEnumerable<LimitChange> changes)
    {
        var periods = new List<LimitPeriod>();
        DateTime? until = null;
        foreach (var change in changes.GroupBy(c => c.At).OrderByDescending(g => g.Key))
        {
            periods.Add(new LimitPeriod(change.Key, until, low, high));
            foreach (var c in change)
                if (c.IsLow) low = c.OldValue;
                else high = c.OldValue;
            until = change.Key;
        }

        periods.Add(new LimitPeriod(null, until, low, high));
        periods.Reverse();
        return periods;
    }

    /// <summary>The limits that applied on a day.</summary>
    public static LimitPeriod At(IReadOnlyList<LimitPeriod> periods, DateTime day) =>
        periods.LastOrDefault(p => p.From is not { } from || from.Date <= day.Date) ?? periods[^1];
}
