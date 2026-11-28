using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Ct;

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
