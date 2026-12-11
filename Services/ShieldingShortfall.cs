using System;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>
/// How far a failed verification barrier falls short of its specification, and a suggested remedy (SHD.11): the specified lead
/// equivalent less the lowest inferred one among its failed measurement points, at the check energy, and the stock lead sheet
/// (<see cref="LeadSheetStock"/>) that covers the shortfall. The follow-up's name and the client notice state it so the client can
/// get the repair quoted.
/// </summary>
public sealed record BarrierShortfall(double SpecifiedLead, double InferredLead, double Shortfall, string? Sheet)
{
    /// <summary>"short 0.42 mm Pb".</summary>
    public string ShortText => "short " + Shortfall.ToString("0.##", CultureInfo.CurrentCulture) + " mm Pb";

    /// <summary>The remedy, e.g. "Add at least 0.5 mm Pb (stock sheet 1/32 in (0.79 mm) · 2 lb/ft² · 9 kg/m²)".</summary>
    public string RemedyText
    {
        get
        {
            var c = CultureInfo.CurrentCulture;
            var add = Math.Ceiling(Shortfall * 10 - 1e-9) / 10;   // up to the next 0.1 mm
            return $"Add at least {add.ToString("0.0", c)} mm Pb" + (Sheet is null ? "" : $" (stock sheet {Sheet})");
        }
    }

    /// <summary>The sentence for a notice: what was measured against what was specified, then the remedy.</summary>
    public string NoticeText(string barrierLabel, string? energyLabel)
    {
        var c = CultureInfo.CurrentCulture;
        var at = string.IsNullOrWhiteSpace(energyLabel) ? "" : $" at {energyLabel}";
        return $"The {barrierLabel} measured {InferredLead.ToString("0.##", c)} mm lead equivalent{at} against " +
               $"{SpecifiedLead.ToString("0.##", c)} mm specified, {ShortText}. {RemedyText} over the failed area, then we will survey it again.";
    }
}

/// <summary>Works out a <see cref="BarrierShortfall"/>. Pure.</summary>
public static class ShieldingShortfall
{
    /// <summary>
    /// The shortfall of a barrier from its stored point results, or null when it did not fail on thickness or the numbers are
    /// missing (a below-detection reading is a lower bound and gives none).
    /// </summary>
    public static BarrierShortfall? For(ShieldingVerification verification, ShieldingVerificationBarrier barrier)
    {
        var failed = verification.PointsFor(barrier)
            .Where(p => p.Result == VerificationResults.Fail && !p.BelowDetection &&
                        p.InferredLeadEquivalent is { } i && p.SpecifiedLeadEquivalent is { } s && s > i)
            .ToList();
        if (failed.Count == 0) return null;
        var worst = failed.OrderBy(p => p.InferredLeadEquivalent!.Value - p.SpecifiedLeadEquivalent!.Value).First();
        var specified = worst.SpecifiedLeadEquivalent!.Value;
        var inferred = worst.InferredLeadEquivalent!.Value;
        var shortfall = specified - inferred;
        return new BarrierShortfall(specified, inferred, shortfall, LeadSheetStock.SuggestionFor(shortfall));
    }
}
