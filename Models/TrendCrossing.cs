using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// When a drifting series is expected to reach its limit (B3.21): the date where the straight line fitted to the recent values crosses
/// the limit, and an approximate 95 % band of that date. <see cref="Late"/> is null when the band reaches past <see cref="Horizon"/>.
/// <see cref="AtLimitNow"/>: the fitted line is already at or past the limit on the last value's date.
/// </summary>
public sealed record TrendCrossing(DateTime Estimate, DateTime Early, DateTime? Late, double Limit, double SlopePerDay, int Points,
    DateTime Horizon, bool AtLimitNow);

/// <summary>
/// The crossing-date projection on the drift warning (B3.21, shared block #6 with <see cref="TrendStatistics"/>). The last
/// <see cref="FitWindow"/> values (not only the few that set the drift off) are fitted with an ordinary least-squares line against time;
/// the line's crossing of the limit is the estimate. The band is an inverse-regression (calibration) interval: the dates where the 95 %
/// prediction band of a new value contains the limit, i.e. the roots of (L − ȳ − b·u)² = t²·s²·(1 + 1/n + u²/Sxx) in u = x − x̄ (Draper
/// and Smith, Applied Regression Analysis, 3rd ed., §3.2 "Inverse regression"; Montgomery, Peck and Vining, Introduction to Linear
/// Regression Analysis, 5th ed., §2.11; t from <see cref="StudentT"/> with n − 2 degrees of freedom). The prediction band (with the 1
/// for a single new value's scatter) answers "when may a value read past the limit", which is what QC sees; it is approximate because
/// it assumes the drift stays straight and the scatter stays the same, so it is shown as approximate. When the slope is not significant at that level
/// (b² ≤ t²·s²/Sxx) the band is unbounded and no date is given: the series moves, but too unevenly to say when it gets there.
/// No date is given past three times the span of the fitted values either (at least <see cref="MinHorizonDays"/>): extrapolating a
/// straight line further than that is guessing.
/// </summary>
public static class TrendCrossings
{
    public const double Confidence = 0.95;

    /// <summary>How many of the latest values are fitted (about three months of weekly QC, a few years of annual tests).</summary>
    public const int FitWindow = 12;

    /// <summary>The fewest values fitted (two degrees of freedom).</summary>
    public const int MinPoints = 4;

    /// <summary>The shortest look-ahead, days, for a series whose values are close together (daily QC).</summary>
    public const int MinHorizonDays = 14;

    /// <summary>How far ahead of the last value, as a multiple of the fitted span, a date is still given.</summary>
    public const double HorizonSpans = 3;

    /// <summary>
    /// The crossing of <paramref name="limit"/> by the last <paramref name="window"/> points (oldest first) of a series moving
    /// <paramref name="up"/> (true: toward an upper limit). Null when there are too few points, the line moves away from the limit, the
    /// slope is not significant, or the crossing lies past the horizon.
    /// </summary>
    public static TrendCrossing? Project(IReadOnlyList<DateTime> at, IReadOnlyList<double> values, double limit, bool up, int window = FitWindow)
    {
        if (at.Count != values.Count) throw new ArgumentException("Every value needs its date.", nameof(at));
        var n = Math.Min(Math.Max(window, MinPoints), values.Count);
        if (n < MinPoints) return null;
        var first = at[^n];
        var x = new double[n];
        var y = new double[n];
        for (var i = 0; i < n; i++)
        {
            x[i] = (at[at.Count - n + i] - first).TotalDays;
            y[i] = values[values.Count - n + i];
        }

        double xBar = x.Average(), yBar = y.Average(), sxx = 0, sxy = 0;
        for (var i = 0; i < n; i++)
        {
            sxx += (x[i] - xBar) * (x[i] - xBar);
            sxy += (x[i] - xBar) * (y[i] - yBar);
        }

        if (sxx <= 0) return null;   // all on one day: no time to fit against
        var b = sxy / sxx;
        if (up ? b <= 0 : b >= 0) return null;
        var a = yBar - b * xBar;
        double sse = 0;
        for (var i = 0; i < n; i++) sse += Math.Pow(y[i] - a - b * x[i], 2);
        var s2 = sse / (n - 2);
        var q = Math.Pow(StudentT.Critical(Confidence, n - 2), 2) * s2;
        var curvature = b * b - q / sxx;
        if (curvature <= 0) return null;   // slope not significant: Fieller's band is unbounded

        var d = limit - yBar;
        var root = Math.Sqrt(b * b * d * d - curvature * (d * d - q * (1 + 1.0 / n)));   // > 0 whenever curvature > 0
        double u1 = (b * d - root) / curvature, u2 = (b * d + root) / curvature;
        var lastX = x[^1];
        var span = Math.Max(lastX - x[0], 1);
        var horizonX = lastX + Math.Max(HorizonSpans * span, MinHorizonDays);
        var estimateX = xBar + d / b;
        if (estimateX > horizonX) return null;
        var atLimit = estimateX <= lastX;
        DateTime Day(double days) => first.AddDays(Math.Max(days, lastX)).Date;
        double lowX = xBar + Math.Min(u1, u2), highX = xBar + Math.Max(u1, u2);
        return new TrendCrossing(Day(estimateX), Day(lowX), highX > horizonX ? null : Day(highX), limit, b, n,
            first.AddDays(horizonX).Date, atLimit);
    }

    /// <summary>
    /// "At this rate it reaches the limit 10 HU about 2027-03-12 (approximate 95 % band 2027-03-02 to 2027-03-30)." or "At this rate it is at the
    /// limit 10 HU now."; <paramref name="limitText"/> is the limit as shown, with its unit.
    /// </summary>
    public static string Text(TrendCrossing crossing, string limitText)
    {
        if (crossing.AtLimitNow) return $"At this rate it is at the limit {limitText} now.";
        var band = crossing.Late is { } late
            ? $"{crossing.Early.ToIsoDay()} to {late.ToIsoDay()}"
            : $"{crossing.Early.ToIsoDay()} or later";
        return $"At this rate it reaches the limit {limitText} about {crossing.Estimate.ToIsoDay()} (approximate 95 % band {band}).";
    }

    /// <summary>"limit about 2027-03-12" for a short line (a test card); "at the limit now" when it is there.</summary>
    public static string ShortText(TrendCrossing crossing) =>
        crossing.AtLimitNow ? "at the limit now" : $"limit about {crossing.Estimate.ToIsoDay()}";

    /// <summary>
    /// The crossing for a drift found by <see cref="TrendStatistics.Drift"/> on the same values: toward its limit (the one on the drift's
    /// side), over the last <see cref="FitWindow"/> values. Null without a drift, a limit on that side, or a date (see <see cref="Project"/>).
    /// </summary>
    public static TrendCrossing? ForDrift(TrendDrift? drift, IReadOnlyList<DateTime> at, IReadOnlyList<double> values, double? low, double? high)
    {
        if (drift is null) return null;
        var limit = drift.Up ? high : low;
        return limit is { } l ? Project(at, values, l, drift.Up) : null;
    }
}
