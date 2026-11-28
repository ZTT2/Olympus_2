using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Materials;

/// <summary>
/// Mixing rules for phantom materials (pure functions). X-ray: mass-weighted sums of element coefficients (Bragg additivity). The
/// electron-density, MR partial-volume and ultrasound rules only tests call, so they are test support (<c>MaterialMixingRules</c>).
/// </summary>
public static class MaterialMixing
{
    /// <summary>Mass attenuation coefficient with coherent scattering, cm²/g: Σ wᵢ (μ/ρ)ᵢ.</summary>
    public static double MassAttenuation(IReadOnlyDictionary<int, double> massFractions, double keV, CrossSectionTables tables) =>
        massFractions.Sum(p => p.Value * tables.Element(p.Key).Total(keV));

    /// <summary>Partial mass attenuation coefficient for one process, cm²/g: Σ wᵢ (μ/ρ)ᵢ,process.</summary>
    public static double MassAttenuation(IReadOnlyDictionary<int, double> massFractions, double keV, PhotonProcess process, CrossSectionTables tables) =>
        massFractions.Sum(p => p.Value * tables.Element(p.Key).MuOverRho(keV, process));

    /// <summary>Mass energy-absorption coefficient, cm²/g: Σ wᵢ (μen/ρ)ᵢ; throws if an element has no μen/ρ table.</summary>
    public static double MassEnergyAbsorption(IReadOnlyDictionary<int, double> massFractions, double keV, CrossSectionTables tables) =>
        massFractions.Sum(p => p.Value * tables.Element(p.Key).MuEnOverRho(keV));

    /// <summary>Mass attenuation coefficient (cm²/g) of <paramref name="material"/> at <paramref name="keV"/> from the shipped tables.</summary>
    public static double MassAttenuation(PhantomMaterial material, double keV) =>
        MassAttenuation(material.MassFractions, keV, CrossSectionTables.Load());

    /// <summary>Linear attenuation coefficient μ (1/cm) = (μ/ρ in cm²/g) · (ρ in g/cm³).</summary>
    public static double LinearAttenuationPerCm(double massAttenuationCm2PerG, double densityGPerCm3) =>
        massAttenuationCm2PerG * densityGPerCm3;

    /// <summary>Linear attenuation coefficient μ (1/cm) of <paramref name="material"/> at <paramref name="keV"/> from the shipped tables.</summary>
    public static double LinearAttenuationPerCm(PhantomMaterial material, double keV) =>
        LinearAttenuationPerCm(MassAttenuation(material, keV), material.DensityGPerCm3.Value);
}
