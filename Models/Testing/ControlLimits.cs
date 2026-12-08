using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>How far one result is from its control band's mean.</summary>
public enum ControlFlag
{
    /// <summary>Within 2 SD of the mean (or the band has no spread).</summary>
    None,

    /// <summary>More than 2 SD from the mean, at most 3 SD.</summary>
    Beyond2Sd,

    /// <summary>More than 3 SD from the mean.</summary>
    Beyond3Sd
}

/// <summary>The time span the Results over time chart shows.</summary>
public enum HistoryRange
{
    /// <summary>The last 2 years.</summary>
    TwoYears,

    /// <summary>The last 5 years.</summary>
    FiveYears,

    /// <summary>Every result.</summary>
    All
}

/// <summary>The mean and sample standard deviation of a unit's own results for one test, and the ± 2 SD and ± 3 SD lines.</summary>
public sealed record ControlBand(double Mean, double StandardDeviation, int Count)
{
    public double Upper2 => Mean + 2 * StandardDeviation;
    public double Lower2 => Mean - 2 * StandardDeviation;
    public double Upper3 => Mean + 3 * StandardDeviation;
    public double Lower3 => Mean - 3 * StandardDeviation;

    /// <summary>True when the results spread at all (a band of identical values flags nothing).</summary>
    public bool HasSpread => StandardDeviation > 1e-12;
}

/// <summary>
/// Control limits of the unit's Performance tab (pure): mean ± 2 SD and ± 3 SD from the unit's own history of one test, the
/// flag of each result against them, the trending check (the last three results each more than 1 SD from the mean on the same
/// side and moving further out, a simple Westgard-like rule), and the start date of a chart range.
/// </summary>
public static class ControlLimits
{
    /// <summary>The fewest results that give control limits.</summary>
    public const int MinimumResults = 5;

    /// <summary>What the chart says when there are too few results for control limits.</summary>
    public const string NeedMoreText = "Need 5 results for control limits";

    /// <summary>The chart range choices, in the order the picker lists them.</summary>
    public static IReadOnlyList<HistoryRange> Ranges { get; } = new[] { HistoryRange.TwoYears, HistoryRange.FiveYears, HistoryRange.All };

    /// <summary>The picker's label of a range ("Last 2 years", "Last 5 years", "All").</summary>
    public static string LabelOf(HistoryRange range) => range switch
    {
        HistoryRange.TwoYears => "Last 2 years",
        HistoryRange.FiveYears => "Last 5 years",
        _ => "All"
    };

    /// <summary>The band of <paramref name="values"/> (oldest first; order does not matter), or null with fewer than <see cref="MinimumResults"/>.</summary>
    public static ControlBand? Of(IReadOnlyList<double> values)
    {
        if (values.Count < MinimumResults) return null;
        return new ControlBand(values.Average(), TestStatistics.StandardDeviation(values), values.Count);
    }

    /// <summary>How far <paramref name="value"/> is from the band's mean: beyond 3 SD, beyond 2 SD, or neither.</summary>
    public static ControlFlag FlagOf(ControlBand band, double value)
    {
        if (!band.HasSpread) return ControlFlag.None;
        var z = Math.Abs(value - band.Mean) / band.StandardDeviation;
        return z > 3 ? ControlFlag.Beyond3Sd : z > 2 ? ControlFlag.Beyond2Sd : ControlFlag.None;
    }

    /// <summary>
    /// True when the last three of <paramref name="values"/> (oldest first) are each more than 1 SD from the mean on the same side
    /// and each further out than the one before (rising above the mean, or falling below it). Needs a band (at least
    /// <see cref="MinimumResults"/> values) with spread.
    /// </summary>
    public static bool IsTrending(IReadOnlyList<double> values)
    {
        if (Of(values) is not { HasSpread: true } band) return false;
        var a = values[^3];
        var b = values[^2];
        var c = values[^1];
        var high = band.Mean + band.StandardDeviation;
        var low = band.Mean - band.StandardDeviation;
        var rising = a > high && b > high && c > high && a < b && b < c;
        var falling = a < low && b < low && c < low && a > b && b > c;
        return rising || falling;
    }

    /// <summary>The first day a range shows, counted back from <paramref name="today"/>; null for <see cref="HistoryRange.All"/>.</summary>
    public static DateTime? StartOf(HistoryRange range, DateTime today) => range switch
    {
        HistoryRange.TwoYears => today.Date.AddYears(-2),
        HistoryRange.FiveYears => today.Date.AddYears(-5),
        _ => null
    };
}
