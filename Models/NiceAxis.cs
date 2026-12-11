using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// The value axis of a dashboard chart: its top is a "nice" number (1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8 times a power of ten)
/// at or just above the largest value, so the longest bar fills the plot instead of a third of it; and a few round ticks.
/// </summary>
public static class NiceAxis
{
    private static readonly double[] Steps = [1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10];

    /// <summary>The axis top for <paramref name="dataMax"/>: 1 for no data, else the smallest nice number not below it.</summary>
    public static double Max(double dataMax)
    {
        if (double.IsNaN(dataMax) || dataMax <= 0) return 1;
        var power = Math.Pow(10, Math.Floor(Math.Log10(dataMax)));
        foreach (var step in Steps)
        {
            var nice = step * power;
            if (nice >= dataMax * (1 - 1e-9)) return Math.Round(nice, 10);
        }
        return 10 * power;
    }

    /// <summary>
    /// The axis labels from 0 to <paramref name="max"/>: the first of 4, 5, 3, 2 or 6 equal steps that land on whole numbers,
    /// else 0 and the top.
    /// </summary>
    public static IReadOnlyList<double> Ticks(double max)
    {
        if (max <= 0) return [0];
        foreach (var n in new[] { 4, 5, 3, 2, 6 })
        {
            var step = max / n;
            if (step >= 1 && Math.Abs(step - Math.Round(step)) < 1e-9)
                return Enumerable.Range(0, n + 1).Select(i => i * Math.Round(step)).ToList();
        }
        return [0, max];
    }
}
