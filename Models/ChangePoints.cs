using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// How sure a step change must be (B4.08): each side at least <see cref="MinRun"/> values, the shift at least <see cref="MinEffect"/> pooled
/// standard deviations, and a two-sample t statistic of at least <see cref="MinT"/>. These are engineering choices, not published constants:
/// a high t guards against the many splits tried (the maximum of the split statistics runs larger than one t test).
/// </summary>
public sealed record ChangePointOptions(int MinRun = 5, double MinEffect = 1.0, double MinT = 4.0)
{
    public static ChangePointOptions Default { get; } = new();
}

/// <summary>
/// A step change in a series (B4.08): the first value of the new level (<see cref="Index"/>, <see cref="At"/>), the last value before it,
/// the mean on each side, the pooled within-segment SD and the t statistic of the split.
/// </summary>
public sealed record ChangePoint(int Index, DateTime At, DateTime LastBefore, double MeanBefore, double MeanAfter, double Sd, double T,
    int CountBefore, int CountAfter)
{
    /// <summary>The step: new mean minus old mean.</summary>
    public double Shift => MeanAfter - MeanBefore;

    /// <summary>The step in pooled SDs (Cohen's d); infinite when both sides are flat.</summary>
    public double Effect => Sd > 0 ? Math.Abs(Shift) / Sd : double.PositiveInfinity;
}

/// <summary>
/// Step changes in a series of dated values (B4.08, pure): binary segmentation with the two-segment mean shift. For each split that leaves
/// at least <see cref="ChangePointOptions.MinRun"/> values on both sides, the two-sample t statistic with pooled variance is worked out; the
/// split with the largest t is the candidate (the maximum-likelihood change in mean for normal values of equal variance: Hawkins, JASA 72,
/// 1977, "Testing a sequence of observations for a shift in location"; the split-and-repeat search is binary segmentation, Scott and Knott,
/// Biometrics 30, 1974). A candidate that passes the t and effect-size thresholds is kept, and each side is searched again.
/// </summary>
public static class ChangePoints
{
    /// <summary>Every step change, oldest first. The series must be oldest first.</summary>
    public static IReadOnlyList<ChangePoint> Find(IReadOnlyList<(DateTime At, double Value)> series, ChangePointOptions? options = null)
    {
        options ??= ChangePointOptions.Default;
        var found = new List<ChangePoint>();
        if (options.MinRun < 2) throw new ArgumentOutOfRangeException(nameof(options), "A run needs at least two values.");
        Search(series, 0, series.Count, options, found, 0);
        return found.OrderBy(p => p.Index).ToList();
    }

    /// <summary>The newest step change, or null.</summary>
    public static ChangePoint? Latest(IReadOnlyList<(DateTime At, double Value)> series, ChangePointOptions? options = null) =>
        Find(series, options).LastOrDefault();

    private static void Search(IReadOnlyList<(DateTime At, double Value)> series, int from, int to, ChangePointOptions options, List<ChangePoint> found, int depth)
    {
        if (depth > 32 || Best(series, from, to, options) is not { } point) return;
        found.Add(point);
        Search(series, from, point.Index, options, found, depth + 1);
        Search(series, point.Index, to, options, found, depth + 1);
    }

    /// <summary>The best split of values [<paramref name="from"/>, <paramref name="to"/>) when it passes the thresholds, else null.</summary>
    internal static ChangePoint? Best(IReadOnlyList<(DateTime At, double Value)> series, int from, int to, ChangePointOptions options)
    {
        var n = to - from;
        if (n < 2 * options.MinRun) return null;
        // Prefix sums of the values and their squares, for each split in O(1).
        var sum = new double[n + 1];
        var squares = new double[n + 1];
        for (var i = 0; i < n; i++)
        {
            var v = series[from + i].Value;
            sum[i + 1] = sum[i] + v;
            squares[i + 1] = squares[i] + v * v;
        }

        ChangePoint? best = null;
        for (var k = options.MinRun; k <= n - options.MinRun; k++)
        {
            int n1 = k, n2 = n - k;
            var m1 = sum[k] / n1;
            var m2 = (sum[n] - sum[k]) / n2;
            var ss1 = Math.Max(0, squares[k] - n1 * m1 * m1);
            var ss2 = Math.Max(0, squares[n] - squares[k] - n2 * m2 * m2);
            var sd = Math.Sqrt((ss1 + ss2) / (n - 2));
            var shift = Math.Abs(m2 - m1);
            // Flat sides: rounding noise in the sums is not a step.
            if (sd < 1e-12 * Math.Max(1, Math.Abs(m1) + Math.Abs(m2))) sd = 0;
            var t = sd > 0 ? shift / (sd * Math.Sqrt(1.0 / n1 + 1.0 / n2)) : shift > 1e-9 ? double.PositiveInfinity : 0;
            if (best is not null && t <= best.T) continue;
            best = new ChangePoint(from + k, series[from + k].At, series[from + k - 1].At, m1, m2, sd, t, n1, n2);
        }

        return best is not null && best.T >= options.MinT && best.Effect >= options.MinEffect ? best : null;
    }
}
