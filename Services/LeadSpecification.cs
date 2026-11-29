using System;
using System.Collections.Generic;
using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>
/// The specified shielding of a verification barrier as a thickness of one material, to be taken to the check energy:
/// <see cref="Material"/> and <see cref="Millimetres"/>. <see cref="Note"/> says how a lead specification was converted.
/// </summary>
public sealed record SpecifiedShielding(string? Material, double Millimetres, string? Note);

/// <summary>A lead thickness at the design energy as a thickness of the barrier's material, and the energy that governed.</summary>
public sealed record WallEquivalent(double Millimetres, VerificationEnergy Governing);

/// <summary>
/// A lead specification on a non-lead barrier (WP-01c, M07-1; architecture.md D125). "2 mm Pb" on a concrete wall is a
/// lead-equivalent requirement that holds only at the design energy (<see cref="DesignEnergy"/>): it is converted to the
/// wall's material there (equal transmission), and that thickness is what the check energy sees. With several design
/// energies (an NM design with several nuclides) the most demanding, the thickest wall, governs. Missing data never
/// falls back to the raw number. A Lead barrier, or a specification in mm of the wall's own material, is unchanged.
/// </summary>
public static class LeadSpecification
{
    /// <summary>The hint shown where such a specification is typed or shown.</summary>
    public const string Hint = "A lead-equivalent requirement at the design energy. For real lead lining, make the barrier Lead (or add a lead layer).";

    private static CultureInfo C => CultureInfo.CurrentCulture;

    /// <summary>True for a material other than lead (a blank material counts as unknown, not as another material).</summary>
    public static bool IsNonLead(string? material) =>
        !string.IsNullOrWhiteSpace(material) && !ShieldingMaterials.IsLead(material);

    /// <summary>True when the rule applies: a non-lead material and a specification that reads as mm Pb.</summary>
    public static bool Applies(string? material, string? specification) =>
        IsNonLead(material) && ThicknessParser.TryParse(specification, out _, out var isLead) && isLead;

    /// <inheritdoc cref="Applies(string?, string?)"/>
    public static bool Applies(ShieldingVerificationBarrier barrier) => Applies(barrier.Material, barrier.SpecifiedThickness);

    /// <summary>The message when the design energy isn't known.</summary>
    public static string UnknownDesignEnergy(string? material) =>
        $"The design energy isn't known, so the lead specification on this {material} barrier can't be converted.";

    /// <summary>
    /// The parsed specification (<paramref name="mm"/>, <paramref name="isLead"/> from <see cref="ThicknessParser"/>) of a
    /// barrier of <paramref name="material"/> as a material and thickness to evaluate at the check energy; null with
    /// <paramref name="problem"/> when a lead specification on a non-lead barrier can't be converted.
    /// </summary>
    public static SpecifiedShielding? Resolve(string? material, double mm, bool isLead, IReadOnlyList<VerificationEnergy>? designEnergies,
        out string? problem)
    {
        problem = null;
        if (!isLead) return new SpecifiedShielding(material, mm, null);
        if (!IsNonLead(material)) return new SpecifiedShielding(ShieldingMaterials.Lead, mm, null);

        if (ToWallMaterial(material!, mm, designEnergies, $"{Fmt(mm)} mm Pb specification", out problem) is not { } wall) return null;
        var governs = designEnergies!.Count > 1 ? $"; {wall.Governing.Label} governs" : "";
        return new SpecifiedShielding(material, wall.Millimetres,
            $"{Fmt(mm)} mm Pb at {wall.Governing.Label} (design energy) = {Fmt(wall.Millimetres)} mm {material}{governs}");
    }

    /// <summary>
    /// <paramref name="leadMm"/> of lead at the design energy as the thickness of <paramref name="material"/> giving the same
    /// transmission there; the largest over several design energies. Null with <paramref name="problem"/> naming the
    /// missing data (<paramref name="what"/> names what is converted).
    /// </summary>
    public static WallEquivalent? ToWallMaterial(string material, double leadMm, IReadOnlyList<VerificationEnergy>? designEnergies,
        string what, out string? problem)
    {
        problem = null;
        if (designEnergies is not { Count: > 0 })
        {
            problem = UnknownDesignEnergy(material);
            return null;
        }

        WallEquivalent? most = null;
        foreach (var energy in designEnergies)
        {
            if (energy.Transmission(ShieldingMaterials.Lead, leadMm) is not { } b)
            {
                problem = $"There is no Lead transmission data at {energy.Label} (design energy) to convert the {what}.";
                return null;
            }

            if (energy.Thickness(material, b) is not { } wallMm)
            {
                problem = $"There is no {material} transmission data at {energy.Label} (design energy) to convert the {what}.";
                return null;
            }

            if (most is null || wallMm > most.Millimetres) most = new WallEquivalent(wallMm, energy);
        }

        return most;
    }

    /// <summary>
    /// A non-lead barrier's required lead equivalent (a value at the design energy) as a lead equivalent at the check
    /// energy; a Lead barrier's unchanged. Null when it can't be converted.
    /// </summary>
    public static double? RequiredAtCheckEnergy(string? material, double required, IReadOnlyList<VerificationEnergy>? designEnergies,
        VerificationEnergy check)
    {
        if (!IsNonLead(material)) return required;
        return ToWallMaterial(material!, required, designEnergies, "required lead equivalent", out _) is { } wall
            ? check.LeadEquivalentOf(material, wall.Millimetres)
            : null;
    }

    private static string Fmt(double d) => d.ToString(d >= 10 ? "0.#" : "0.##", C);
}
