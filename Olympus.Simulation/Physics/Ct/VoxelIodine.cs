using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Iodine as the third material of a voxel phantom (D217): iodinated contrast medium is elemental iodine (Z 53) dissolved in tissue, so a
/// concentration of c mg I per mL adds c·10⁻³·(μ/ρ)_I(E) per cm to the tissue's own attenuation (the contrast molecule's other atoms and
/// the displaced water are neglected: below 0.1 HU per mg/mL). (μ/ρ)_I comes from the shipped NIST XCOM tables
/// (<see cref="CrossSectionTables"/>, with its K edge at 33.17 keV). The CT number one mg/mL adds at a tube voltage is
/// 1000 · μ̄_I / μ̄_water under <see cref="CtNumberReference"/>'s reference spectrum, hardened like the voxel phantom's anchors
/// (<see cref="VoxelProjector"/>); at 120 kV through 175 mm of water (the body's anchors, D208) it is 27.5 HU per mg/mL
/// (the commonly quoted ~25–30 HU per mg/mL at 120 kVp).
/// </summary>
public static class VoxelIodine
{
    /// <summary>Atomic number of iodine.</summary>
    public const int Z = 53;

    /// <summary>Mass fractions of the iodine basis (pure iodine; its density is carried by the concentration).</summary>
    public static IReadOnlyDictionary<int, double> MassFractions { get; } = new Dictionary<int, double> { [Z] = 1.0 };

    /// <summary>Source of the iodine attenuation.</summary>
    public const SourceId Source = SourceId.NistXcom;

    private const double GPerCm3PerMgPerMl = 1e-3, MmPerCm = 10.0;

    /// <summary>Linear attenuation (1/mm) that 1 mg I per mL adds at <paramref name="keV"/>.</summary>
    public static double MuPerMmPerMgPerMl(double keV) =>
        MaterialMixing.MassAttenuation(MassFractions, keV, CrossSectionTables.Load()) * GPerCm3PerMgPerMl / MmPerCm;

    /// <summary>
    /// The CT number (HU) that 1 mg I per mL adds at <paramref name="kv"/> under the reference spectrum hardened by
    /// <paramref name="hardeningWaterMm"/> of water (the voxel anchors' spectrum, <see cref="VoxelProjector"/>).
    /// </summary>
    public static double HuPerMgPerMl(double kv, double hardeningWaterMm = CtNumberReference.HardeningWaterMm)
    {
        Xray.XraySpectrum s = hardeningWaterMm == CtNumberReference.HardeningWaterMm ? CtNumberReference.Spectrum(kv)
            : CtNumberReference.Spectrum(kv, hardeningWaterMm);
        double water = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, s);
        return CtNumberReference.HuScale * CtNumberReference.EffectiveMuPerCm(MassFractions, GPerCm3PerMgPerMl, s) / water;
    }
}
