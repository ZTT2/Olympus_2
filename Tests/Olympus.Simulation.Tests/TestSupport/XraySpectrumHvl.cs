using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Xray;

/// <summary>
/// Air kerma and half-value layers of an <see cref="XraySpectrum"/>, as extension methods (<c>spectrum.Hvl1Mm()</c>). Measuring tools of
/// the physics tests, moved out of the application unchanged (WP-61): nothing in the app calls them. Air kerma uses the NISTIR 5632
/// μen/ρ of dry air (<see cref="BuiltInMaterials.Air"/>).
/// </summary>
public static class XraySpectrumHvl
{
    private const double HvlToleranceMm = 1e-9;
    private const double HvlStartBracketMm = 1.0;
    private const int MaxBisections = 200;
    private const double Half = 0.5;
    private const double Quarter = 0.25;

    /// <summary>Air-kerma weight of each bin, φ(E)·E·(μen/ρ)_air(E) (relative units; dry air of <see cref="BuiltInMaterials.Air"/>).</summary>
    public static double[] AirKermaPerBin(this XraySpectrum spectrum)
    {
        CrossSectionTables tables = CrossSectionTables.Load();
        IReadOnlyList<double> energies = spectrum.EnergiesKeV, fluence = spectrum.Fluence;
        var k = new double[energies.Count];
        for (int i = 0; i < k.Length; i++)
            k[i] = fluence[i] == 0.0 ? 0.0
                : fluence[i] * energies[i] * MaterialMixing.MassEnergyAbsorption(BuiltInMaterials.Air.MassFractions, energies[i], tables);
        return k;
    }

    /// <summary>Air kerma of the spectrum (relative units): Σ φ E (μen/ρ)_air.</summary>
    public static double AirKerma(this XraySpectrum spectrum) => spectrum.AirKermaPerBin().Sum();

    /// <summary>First half-value layer, mm of <paramref name="material"/> (aluminium when null): the thickness that halves the air kerma.</summary>
    public static double Hvl1Mm(this XraySpectrum spectrum, PhantomMaterial? material = null) =>
        spectrum.KermaFractionThicknessMm(material ?? FilterMaterials.Aluminium, Half);

    /// <summary>Second half-value layer, mm: the extra thickness that halves the air kerma again (quarter-value layer minus HVL1).</summary>
    public static double Hvl2Mm(this XraySpectrum spectrum, PhantomMaterial? material = null)
    {
        PhantomMaterial m = material ?? FilterMaterials.Aluminium;
        return spectrum.KermaFractionThicknessMm(m, Quarter) - spectrum.KermaFractionThicknessMm(m, Half);
    }

    /// <summary>Homogeneity coefficient HVL1/HVL2 (aluminium when <paramref name="material"/> is null).</summary>
    public static double HomogeneityCoefficient(this XraySpectrum spectrum, PhantomMaterial? material = null) =>
        spectrum.Hvl1Mm(material) / spectrum.Hvl2Mm(material);

    /// <summary>Thickness (mm) of <paramref name="material"/> that leaves <paramref name="fraction"/> of the air kerma (bisection to 1e-9 mm).</summary>
    public static double KermaFractionThicknessMm(this XraySpectrum spectrum, PhantomMaterial material, double fraction)
    {
        if (!(fraction > 0.0 && fraction < 1.0)) throw new ArgumentOutOfRangeException(nameof(fraction), fraction, "Fraction must be in (0, 1).");
        double[] k = spectrum.AirKermaPerBin();
        double[] mu = spectrum.LinearAttenuationPerMm(material);
        double target = fraction * k.Sum();
        double Transmitted(double t)
        {
            double s = 0.0;
            for (int i = 0; i < k.Length; i++) if (k[i] > 0.0) s += k[i] * Math.Exp(-mu[i] * t);
            return s;
        }
        double lo = 0.0, hi = HvlStartBracketMm;
        while (Transmitted(hi) > target) { lo = hi; hi *= 2.0; }
        for (int i = 0; i < MaxBisections && hi - lo > HvlToleranceMm; i++)
        {
            double mid = Half * (lo + hi);
            if (Transmitted(mid) > target) lo = mid; else hi = mid;
        }
        return Half * (lo + hi);
    }
}
