using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

public sealed partial class VerificationEnergy
{
    /// <summary>An energy given by one Archer fit per material (null = no data for that material).</summary>
    internal static VerificationEnergy FromFits(string label, string? note, Func<string?, (double Alpha, double Beta, double Gamma, string Source)?> fit) =>
        new(label, note,
            (material, mm) => fit(material) is { } f ? ArcherCalculator.Transmission(mm, f.Alpha, f.Beta, f.Gamma) : null,
            (material, b) => fit(material) is { } f ? ArcherCalculator.Thickness(b, f.Alpha, f.Beta, f.Gamma) : null,
            material => fit(material)?.Source);
}

/// <summary>
/// The design energy of a verification barrier: the energy data its shielding design was calculated with, at which a
/// lead-equivalent specification ("2 mm Pb") of a non-lead barrier holds (WP-01c, architecture.md D125).
/// <list type="bullet">
/// <item>Radiographic: NCRP 147 Table A.1 at exactly the beam kVp, no snapping or fallback; without a beam kVp the
/// workload-distribution fit the design used, primary or secondary by the design barrier's type (both as
/// <c>ArcherCalculator.GetFit</c> chooses them).</item>
/// <item>CT: at a CT kVp the CT method offers (120 or 140), the CT-scatter fit, else Table A.1 at that kVp (as
/// <c>CtShieldingCalculator</c> chooses them).</item>
/// <item>Nuclear medicine: each radionuclide of the barrier's included NM source locations that contribute dose
/// (activity, patients per week and time at the location all above 0; the calculator accepts no others).</item>
/// <item>Outside designs, no design, or missing inputs: none (the energy isn't known).</item>
/// </list>
/// </summary>
public static class DesignEnergy
{
    /// <summary>The energies the design was calculated at for <paramref name="barrier"/>; empty when not known.</summary>
    public static IReadOnlyList<VerificationEnergy> For(ShieldingDesign? design, ShieldingVerificationBarrier barrier)
    {
        if (design is null || design.IsOutside) return Array.Empty<VerificationEnergy>();
        if (design.IsNm) return Nuclear(design, barrier);
        if (design.IsCt)
            return design.CtKvp is { } ct && Array.IndexOf(NcrpCtData.KvpValues, ct) >= 0 ? new[] { Ct(ct) } : Array.Empty<VerificationEnergy>();
        if (design.BeamKvp is { } kvp) return new[] { TableA1(kvp) };
        return Distribution(design, barrier) is { } fit ? new[] { fit } : Array.Empty<VerificationEnergy>();
    }

    /// <summary>The workload-distribution fit (no beam kVp), primary or secondary by the design barrier's type.</summary>
    private static VerificationEnergy? Distribution(ShieldingDesign design, ShieldingVerificationBarrier barrier)
    {
        var designBarrier = design.Barriers.FirstOrDefault(b => ShieldingVerificationBarrier.KeyFor(b) == barrier.BarrierKey);
        var dist = ShieldingConstantsService.Distribution(design.WorkloadDistribution);
        if (designBarrier is null || dist is null) return null;
        var primary = designBarrier.BarrierType == "Primary";
        var label = $"{dist.Name} {(primary ? "primary" : "secondary")} fit";
        return VerificationEnergy.FromFits(label, null, material =>
            ShieldingConstantsService.Parameters(dist.Name, primary, material) is { IsComplete: true } p
                ? (p.Alpha!.Value, p.Beta!.Value, p.Gamma!.Value, label)
                : null);
    }

    /// <summary>Table A.1 at exactly <paramref name="kvp"/> (a material without a fit there has no data).</summary>
    private static VerificationEnergy TableA1(int kvp)
    {
        var text = kvp.ToString(CultureInfo.InvariantCulture);
        return VerificationEnergy.FromFits($"{text} kVp", null, material =>
            NcrpTableA1.Get(kvp, material) is { } f ? (f.Alpha, f.Beta, f.Gamma, $"NCRP 147 Table A.1, {text} kVp") : null);
    }

    /// <summary>CT scanner secondary radiation at <paramref name="kvp"/>: the CT-scatter fit, else Table A.1.</summary>
    private static VerificationEnergy Ct(int kvp)
    {
        var label = $"{kvp.ToString(CultureInfo.InvariantCulture)} kVp CT scatter";
        return VerificationEnergy.FromFits(label, null, material =>
        {
            if (NcrpCtData.Get(kvp, material) is { } ct) return (ct.Alpha, ct.Beta, ct.Gamma, $"{NcrpCtData.Citation}, {kvp.ToString(CultureInfo.InvariantCulture)} kVp");
            if (NcrpTableA1.Get(kvp, material) is { } a1) return (a1.Alpha, a1.Beta, a1.Gamma, $"NCRP 147 Table A.1 primary beam, {kvp.ToString(CultureInfo.InvariantCulture)} kVp");
            return null;
        });
    }

    /// <summary>The radionuclides of the barrier's included NM source locations (every location for a listed barrier).</summary>
    private static IReadOnlyList<VerificationEnergy> Nuclear(ShieldingDesign design, ShieldingVerificationBarrier barrier)
    {
        var plan = FloorplanModel.FromJson(design.FloorplanData);
        var wall = plan.Walls.FirstOrDefault(w => w.Id == barrier.BarrierKey);
        var sources = plan.NmSourcesFor(wall) ?? plan.NmSourcesAt(1);
        var nuclides = sources.Where(s => s.ActivityMBq > 0 && s.PatientsPerWeek > 0 && s.HoursAtLocation > 0)
            .Select(s => s.Nuclide).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var energies = new List<VerificationEnergy>();
        foreach (var name in nuclides)
        {
            // A nuclide without data: the design couldn't be calculated with it, so its energy isn't known.
            if (RadionuclideDataService.Get(name) is not { } n) return Array.Empty<VerificationEnergy>();
            energies.Add(VerificationEnergy.ForNuclide(n));
        }

        return energies;
    }
}
