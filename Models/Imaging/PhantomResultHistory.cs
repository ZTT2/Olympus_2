using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Imaging;

/// <summary>One earlier phantom analysis of the unit: when the series was acquired and every value it kept, by test.</summary>
public sealed record PhantomHistoryPoint(DateTime Date, IReadOnlyDictionary<string, double> Values);

/// <summary>The history of one reading (oldest first, the value shown now last) and the drift the trend statistics find in it.</summary>
public sealed record ReadingHistory(IReadOnlyList<double> Values, TrendDrift? Drift)
{
    /// <summary>"6 analyses · drifting up" (or "6 analyses" when there is no drift).</summary>
    public string Text => Values.Count.ToString(CultureInfo.CurrentCulture) + " analyses"
                          + (Drift is { } d ? d.Up ? " · drifting up" : " · drifting down" : string.Empty);
}

/// <summary>
/// The result history of a phantom analysis tile (DCM.07, pure): the same reading from the unit's earlier analyses of the same scan
/// setting, oldest first, with the value shown now as the last point, and the drift flag of shared block #6 (<see cref="TrendStatistics.Drift"/>).
/// </summary>
public static class PhantomResultHistory
{
    /// <summary>The most points a tile's sparkline draws (the latest ones).</summary>
    public const int MaxPoints = 12;

    /// <summary>
    /// The history of <paramref name="test"/>: its value in each of <paramref name="earlier"/> (by date, the last
    /// <see cref="MaxPoints"/> − 1 that have it) then <paramref name="current"/>. Null when fewer than two points.
    /// </summary>
    public static ReadingHistory? For(IEnumerable<PhantomHistoryPoint> earlier, string test, double? current)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        if (current is not { } now || !double.IsFinite(now)) return null;
        var values = earlier.OrderBy(p => p.Date)
            .Select(p => p.Values.TryGetValue(test, out var v) ? v : double.NaN)
            .Where(double.IsFinite)
            .ToList();
        if (values.Count > MaxPoints - 1) values = values.Skip(values.Count - (MaxPoints - 1)).ToList();
        values.Add(now);
        return values.Count < 2 ? null : new ReadingHistory(values, TrendStatistics.Drift(values, null, null, run: values.Count >= 2 * TrendStatistics.DefaultRun ? TrendStatistics.DefaultRun : 3));
    }
}
