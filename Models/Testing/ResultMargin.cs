using System;
using System.Globalization;

namespace Olympus_2.Models.Testing;

/// <summary>
/// How far a result is from its limits (pure; TST.16 marginal results, TST.09 the explanation's margin). The margin is the distance to the
/// nearer limit as a share: of the limit range for a two-sided limit, of the limit's own size for a one-sided one. A passing result with a
/// margin of at most <see cref="MarginalShare"/> is a marginal result (glossary "Marginal result").
/// </summary>
public static class ResultMargin
{
    /// <summary>The share of the limit within which a passing result is marginal (10 %).</summary>
    public const double MarginalShare = 0.10;

    /// <summary>
    /// The signed distance to the nearer limit as a share (negative outside the limits), or null without a value, without limits, or for a
    /// one-sided limit of 0 (no size to share against).
    /// </summary>
    public static double? Share(double? value, double? min, double? max)
    {
        if (value is not { } v || (min is null && max is null)) return null;
        if (min is { } lo && max is { } hi)
        {
            var range = hi - lo;
            if (range <= 0) return null;
            return Math.Min(v - lo, hi - v) / range;
        }
        var limit = (min ?? max)!.Value;
        if (Math.Abs(limit) < 1e-12) return null;
        var distance = min is not null ? v - limit : limit - v;
        return distance / Math.Abs(limit);
    }

    /// <summary>The distance to the nearer limit in the result's own unit (negative outside), or null.</summary>
    public static double? Distance(double? value, double? min, double? max)
    {
        if (value is not { } v) return null;
        double? best = null;
        if (min is { } lo) best = v - lo;
        if (max is { } hi) best = best is { } b ? Math.Min(b, hi - v) : hi - v;
        return best;
    }

    /// <summary>A passing result within <see cref="MarginalShare"/> of a limit.</summary>
    public static bool IsMarginal(string status, double? value, double? min, double? max) =>
        status == TestStatus.Pass && Share(value, min, max) is { } share && share >= 0 && share <= MarginalShare;

    /// <summary>"Within 4 % of the limit" for a marginal result; "Margin 35 % of the limit" otherwise; empty without a margin.</summary>
    public static string Text(double? value, double? min, double? max)
    {
        if (Share(value, min, max) is not { } share) return string.Empty;
        var percent = Math.Abs(share).ToString("0%", CultureInfo.CurrentCulture);
        return share < 0 ? $"Outside the limit by {percent}"
            : share <= MarginalShare ? $"Within {percent} of the limit"
            : $"Margin {percent} of the limit";
    }
}
