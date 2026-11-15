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

/// <summary>Result of the bone-mimic fit: hydroxyapatite mass fraction, density (g/cm³) and the CT numbers (HU) at 80, 120 and 140 kV.</summary>
public sealed record BoneMimicFit(double HydroxyapatiteFraction, double DensityGPerCm3, double Hu80, double Hu120, double Hu140)
{
    /// <summary>HU(80 kV)/HU(140 kV).</summary>
    public double Ratio80To140 => Hu80 / Hu140;
}

/// <summary>Density fits of phantom materials to CT-number targets under <see cref="CtNumberReference"/> (composition fixed).</summary>
public static class CtNumberFit
{
    /// <summary>Tube voltage of every density fit, kV.</summary>
    public const double FitKv = 120.0;

    /// <summary>Low and high tube voltages of the bone mimic's energy-dependence target, kV (the user's sweep).</summary>
    public const double LowKv = 80.0, HighKv = 140.0;

    /// <summary>
    /// The density (g/cm³) that gives <paramref name="targetHu"/> under <paramref name="spectrum"/>. μ̄ is proportional to density for
    /// a fixed composition, so the fit is closed-form: ρ = (1 + HU/1000)·μ̄_water / (μ̄/ρ).
    /// </summary>
    public static double DensityForHu(IReadOnlyDictionary<int, double> massFractions, double targetHu, XraySpectrum spectrum)
    {
        double water = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, spectrum);
        double perDensity = CtNumberReference.EffectiveMuPerCm(massFractions, 1.0, spectrum);
        return (1.0 + targetHu / CtNumberReference.HuScale) * water / perDensity;
    }

    /// <summary>
    /// Fits the bone mimic: for each hydroxyapatite fraction on a grid from <paramref name="minFraction"/> to <paramref name="maxFraction"/>
    /// in steps of <paramref name="fractionStep"/>, the density giving <paramref name="hu120"/> at 120 kV; of the fractions whose
    /// density lies within [<paramref name="minDensity"/>, <paramref name="maxDensity"/>], the one whose HU(80)/HU(140) is closest to
    /// <paramref name="ratioTarget"/>. Returns null when no fraction gives a density in range.
    /// </summary>
    public static BoneMimicFit? FitBoneMimic(double hu120, double ratioTarget, double minFraction, double maxFraction, double fractionStep,
        double minDensity, double maxDensity)
    {
        XraySpectrum s80 = CtNumberReference.Spectrum(LowKv), s120 = CtNumberReference.Spectrum(FitKv), s140 = CtNumberReference.Spectrum(HighKv);
        BoneMimicFit? best = null;
        int steps = (int)Math.Round((maxFraction - minFraction) / fractionStep);
        for (int i = 0; i <= steps; i++)
        {
            double f = minFraction + i * fractionStep;
            IReadOnlyDictionary<int, double> comp = CtPhantomMaterials.BoneMimicComposition(f);
            double rho = DensityForHu(comp, hu120, s120);
            if (rho < minDensity || rho > maxDensity) continue;
            var fit = new BoneMimicFit(f, rho, HuOf(comp, rho, s80), HuOf(comp, rho, s120), HuOf(comp, rho, s140));
            if (best is null || Math.Abs(fit.Ratio80To140 - ratioTarget) < Math.Abs(best.Ratio80To140 - ratioTarget)) best = fit;
        }
        return best;
    }

    private static double HuOf(IReadOnlyDictionary<int, double> comp, double rho, XraySpectrum s)
    {
        double water = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, s);
        return CtNumberReference.HuScale * (CtNumberReference.EffectiveMuPerCm(comp, rho, s) - water) / water;
    }
}
