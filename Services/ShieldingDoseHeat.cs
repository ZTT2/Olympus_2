using System;
using System.Globalization;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// Dose heat map of a shielding design (SHD.18, pure): the estimated weekly dose behind a barrier's existing thickness as a share
/// of its design goal P. The barrier calculation gives the thickness needed for a goal; the share is the goal multiplier at which
/// that thickness falls to the existing one, found by bisection, so it follows every calculation method (radiographic, CT, NM).
/// </summary>
public static class ShieldingDoseHeat
{
    private const double Low = 1e-6;
    private const double High = 1e6;

    /// <summary>Bands of the share of P: at or below 1 ok, up to 2 warn, above 2 bad.</summary>
    public static HeatMapScale Scale { get; } = new(new[]
    {
        new HeatMapBand(1, HeatTone.Ok, "At or below the design goal"),
        new HeatMapBand(2, HeatTone.Warn, "Up to 2 × the design goal"),
        new HeatMapBand(double.MaxValue, HeatTone.Bad, "More than 2 × the design goal"),
    });

    /// <summary>
    /// Dose behind <paramref name="existing"/> mm as a share of <paramref name="goal"/>; <paramref name="requiredAt"/> gives the
    /// thickness (same unit as <paramref name="existing"/>) needed for a goal, null when it can't be calculated. Null when the
    /// barrier can't be calculated; clamped to 10⁻⁶ … 10⁶.
    /// </summary>
    public static double? Ratio(Func<double, double?> requiredAt, double? goal, double existing)
    {
        if (goal is not > 0 || existing < 0 || requiredAt(goal.Value) is null) return null;
        bool Enough(double r) => requiredAt(goal.Value * r) is { } x && x <= existing + 1e-9;
        if (Enough(Low)) return Low;
        if (!Enough(High)) return High;

        double lo = Math.Log(Low), hi = Math.Log(High);
        for (var i = 0; i < 60; i++)
        {
            var mid = (lo + hi) / 2;
            if (Enough(Math.Exp(mid))) hi = mid;
            else lo = mid;
        }

        return Math.Exp(hi);
    }

    /// <summary>A short marker label: "0.4", "1.8", "12", "<.1" or "99+".</summary>
    public static string Label(double ratio) => ratio switch
    {
        < 0.1 => "<.1",
        < 10 => ratio.ToString("0.#", CultureInfo.CurrentCulture),
        < 100 => ratio.ToString("0", CultureInfo.CurrentCulture),
        _ => "99+"
    };

    /// <summary>The tooltip-style text of a barrier's share.</summary>
    public static string Text(string barrier, double ratio) =>
        $"{barrier}: about {ratio.ToString(ratio < 10 ? "0.##" : "0", CultureInfo.CurrentCulture)} × the design goal behind the existing thickness";
}
