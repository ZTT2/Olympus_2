using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Lists;

/// <summary>
/// Fill down and fill series (QOL Q51): what the cells below a run of cells get. One value copies. A run of numbers with a constant
/// step (1, 2, 3 or 10, 20) continues. Anything else copies the last value. Numbers are in the invariant culture, as the grids store them.
/// </summary>
public static class FillSeries
{
    /// <summary>
    /// The next <paramref name="count"/> values after <paramref name="source"/> (the cells above, top to bottom; blank cells end the
    /// run). Empty when there is no value to continue from.
    /// </summary>
    public static IReadOnlyList<string> Continue(IReadOnlyList<string?> source, int count)
    {
        var run = new List<string>();
        for (var i = source.Count - 1; i >= 0 && !string.IsNullOrWhiteSpace(source[i]); i--) run.Insert(0, source[i]!.Trim());
        if (run.Count == 0 || count <= 0) return [];
        if (Series(run) is { } series)
            return Enumerable.Range(1, count).Select(i => Format(series.Last + series.Step * i)).ToList();
        return Enumerable.Repeat(run[^1], count).ToList();
    }

    /// <summary>The step of the numbers at the end of the run when there are two or more and every step is the same, or null.</summary>
    private static (double Last, double Step)? Series(IReadOnlyList<string> run)
    {
        var numbers = new List<double>();
        for (var i = run.Count - 1; i >= 0 && TryNumber(run[i], out var n); i--) numbers.Insert(0, n);
        if (numbers.Count < 2) return null;
        var step = numbers[^1] - numbers[^2];
        for (var i = 1; i < numbers.Count; i++)
            if (!Same(numbers[i] - numbers[i - 1], step)) return null;
        return (numbers[^1], step);
    }

    private static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>The number as the grids store it: no exponent, no float noise.</summary>
    public static string Format(double value) => Math.Round(value, 10).ToString("0.##########", CultureInfo.InvariantCulture);
}
