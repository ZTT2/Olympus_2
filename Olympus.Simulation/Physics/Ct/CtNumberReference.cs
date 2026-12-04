using System.Collections.Concurrent;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Xray;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The Phase 3 CT-number approximation used to fit phantom-material densities. Reference spectrum at a tube voltage: the beam of the
/// generic unit (<c>generic-ct-64@1</c>) on its central ray, i.e. its total filtration at the body-bowtie centre, hardened by
/// <see cref="HardeningWaterMm"/> of water (half the 200 mm ACR phantom). Effective attenuation: μ̄ = Σ w(E) μ(E) / Σ w(E) with the
/// energy-integrating weights w = E·φ(E). CT number: HU = 1000 (μ̄ − μ̄_water)/μ̄_water. This ignores scatter, beam-hardening
/// correction and the reconstruction; the full simulation (Phase 5) checks the same targets end to end.
/// </summary>
public static class CtNumberReference
{
    /// <summary>Water path that hardens the reference spectrum, mm (half the 200 mm ACR phantom diameter).</summary>
    public const double HardeningWaterMm = 100.0;

    /// <summary>The simulated unit whose beam defines the reference spectrum.</summary>
    public const string UnitKeyAtVersion = "generic-ct-64@1";

    /// <summary>The bowtie whose centre the reference ray passes.</summary>
    public const string BowtieName = "body";

    /// <summary>HU per unit relative attenuation difference (definition of the Hounsfield scale).</summary>
    public const double HuScale = 1000.0;

    private static readonly ConcurrentDictionary<double, XraySpectrum> Spectra = new();

    /// <summary>The reference spectrum at <paramref name="kv"/> (cached).</summary>
    public static XraySpectrum Spectrum(double kv) => Spectra.GetOrAdd(kv, k =>
        CtBeam.ForUnit(BuiltInDefinitions.Units.Get(UnitKeyAtVersion), k, BowtieName).AtIsocentre.Filter(BuiltInMaterials.Water, HardeningWaterMm));

    /// <summary>
    /// The reference beam at <paramref name="kv"/> hardened by <paramref name="hardeningWaterMm"/> of water instead of
    /// <see cref="HardeningWaterMm"/> (D208: a voxel body's anchors; not cached).
    /// </summary>
    public static XraySpectrum Spectrum(double kv, double hardeningWaterMm) =>
        CtBeam.ForUnit(BuiltInDefinitions.Units.Get(UnitKeyAtVersion), kv, BowtieName).AtIsocentre.Filter(BuiltInMaterials.Water, hardeningWaterMm);

    /// <summary>Effective linear attenuation μ̄ (1/cm) of a composition at <paramref name="densityGPerCm3"/> under <paramref name="spectrum"/>.</summary>
    public static double EffectiveMuPerCm(IReadOnlyDictionary<int, double> massFractions, double densityGPerCm3, XraySpectrum spectrum)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        CrossSectionTables tables = CrossSectionTables.Load();
        double[] w = spectrum.EnergyIntegratingWeights();
        double mu = 0.0;
        for (int i = 0; i < w.Length; i++)
            if (w[i] > 0.0) mu += w[i] * MaterialMixing.MassAttenuation(massFractions, spectrum.EnergiesKeV[i], tables);
        return mu * densityGPerCm3;
    }

    /// <summary>Effective linear attenuation μ̄ (1/cm) of <paramref name="material"/> under <paramref name="spectrum"/>.</summary>
    public static double EffectiveMuPerCm(PhantomMaterial material, XraySpectrum spectrum) =>
        EffectiveMuPerCm(material.MassFractions, material.DensityGPerCm3.Value, spectrum);

    /// <summary>CT number (HU) of <paramref name="material"/> under <paramref name="spectrum"/>.</summary>
    public static double Hu(PhantomMaterial material, XraySpectrum spectrum)
    {
        double water = EffectiveMuPerCm(BuiltInMaterials.Water, spectrum);
        return HuScale * (EffectiveMuPerCm(material, spectrum) - water) / water;
    }

    /// <summary>CT number (HU) of <paramref name="material"/> with the reference spectrum at <paramref name="kv"/>.</summary>
    public static double Hu(PhantomMaterial material, double kv) => Hu(material, Spectrum(kv));
}
