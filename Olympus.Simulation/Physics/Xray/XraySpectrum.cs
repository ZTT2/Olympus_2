using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Xray;

/// <summary>
/// An x-ray spectrum as photon fluence per 1 keV bin (bin centres in keV, any consistent fluence unit). Immutable: filtering and
/// normalising return new spectra. Attenuation uses the XCOM total μ/ρ (with coherent scattering, i.e. narrow-beam geometry) at the
/// bin centre; air kerma uses the NISTIR 5632 μen/ρ of dry air (<see cref="BuiltInMaterials.Air"/>).
/// </summary>
public sealed class XraySpectrum
{
    /// <summary>Width of every bin, keV.</summary>
    public const double BinWidthKeV = 1.0;

    /// <summary>Millimetres per centimetre (μ is in 1/cm, thicknesses in mm).</summary>
    public const double MmPerCm = 10.0;

    private const double HvlToleranceMm = 1e-9;
    private const double HvlStartBracketMm = 1.0;
    private const int MaxBisections = 200;
    private const double Half = 0.5;
    private const double Quarter = 0.25;

    private readonly double[] _energies;
    private readonly double[] _fluence;

    /// <summary>Creates a spectrum; energies strictly increasing and positive, fluences finite and ≥ 0, at least one positive.</summary>
    public XraySpectrum(IReadOnlyList<double> energiesKeV, IReadOnlyList<double> fluence)
    {
        ArgumentNullException.ThrowIfNull(energiesKeV);
        ArgumentNullException.ThrowIfNull(fluence);
        if (energiesKeV.Count == 0 || energiesKeV.Count != fluence.Count)
            throw new ArgumentException("A spectrum needs as many fluence values as energies, and at least one.", nameof(fluence));
        for (int i = 0; i < energiesKeV.Count; i++)
        {
            if (!(energiesKeV[i] > 0.0) || (i > 0 && !(energiesKeV[i] > energiesKeV[i - 1])))
                throw new ArgumentException("Spectrum energies must be positive and strictly increasing (keV).", nameof(energiesKeV));
            if (!(fluence[i] >= 0.0) || !double.IsFinite(fluence[i]))
                throw new ArgumentException($"Fluence at {energiesKeV[i]} keV must be finite and non-negative.", nameof(fluence));
        }
        _energies = energiesKeV.ToArray();
        _fluence = fluence.ToArray();
        if (!(_fluence.Sum() > 0.0)) throw new ArgumentException("A spectrum needs some positive fluence.", nameof(fluence));
    }

    /// <summary>Bin centres, keV.</summary>
    public IReadOnlyList<double> EnergiesKeV => _energies;

    /// <summary>Photon fluence per bin.</summary>
    public IReadOnlyList<double> Fluence => _fluence;

    /// <summary>Total photon fluence (sum over bins).</summary>
    public double TotalFluence => _fluence.Sum();

    /// <summary>Fluence-weighted mean photon energy, keV.</summary>
    public double MeanEnergyKeV
    {
        get
        {
            double n = 0.0, e = 0.0;
            for (int i = 0; i < _energies.Length; i++) { n += _fluence[i]; e += _fluence[i] * _energies[i]; }
            return e / n;
        }
    }

    /// <summary>The spectrum scaled to a total fluence of 1.</summary>
    public XraySpectrum Normalise()
    {
        double total = TotalFluence;
        return new XraySpectrum(_energies, _fluence.Select(f => f / total).ToArray());
    }

    /// <summary>The spectrum with every bin's fluence multiplied by <paramref name="factor"/> (same shape; e.g. a tube output factor).</summary>
    public XraySpectrum Scale(double factor)
    {
        if (!(factor > 0.0) || !double.IsFinite(factor)) throw new ArgumentOutOfRangeException(nameof(factor), factor, "The scale factor must be finite and positive.");
        return new XraySpectrum(_energies, _fluence.Select(f => f * factor).ToArray());
    }

    /// <summary>The spectrum after <paramref name="thicknessMm"/> of <paramref name="material"/> at its own density (narrow beam).</summary>
    public XraySpectrum Filter(PhantomMaterial material, double thicknessMm)
    {
        ArgumentNullException.ThrowIfNull(material);
        if (!(thicknessMm >= 0.0) || !double.IsFinite(thicknessMm))
            throw new ArgumentOutOfRangeException(nameof(thicknessMm), thicknessMm, "Filter thickness must be finite and non-negative (mm).");
        double[] mu = LinearAttenuationPerMm(material);
        var f = new double[_fluence.Length];
        for (int i = 0; i < f.Length; i++) f[i] = _fluence[i] * Math.Exp(-mu[i] * thicknessMm);
        return new XraySpectrum(_energies, f);
    }

    /// <summary>The spectrum after <paramref name="thicknessMm"/> of the pure element <paramref name="z"/> (aluminium, copper, tungsten or lead, <see cref="FilterMaterials.Element"/>).</summary>
    public XraySpectrum Filter(int z, double thicknessMm) => Filter(FilterMaterials.Element(z), thicknessMm);

    /// <summary>Linear attenuation coefficient of <paramref name="material"/> at each bin centre, 1/mm.</summary>
    public double[] LinearAttenuationPerMm(PhantomMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        CrossSectionTables tables = CrossSectionTables.Load();
        double rho = material.DensityGPerCm3.Value;
        return _energies.Select(e => MaterialMixing.MassAttenuation(material.MassFractions, e, tables) * rho / MmPerCm).ToArray();
    }

    /// <summary>Energy-integrating detector weights E·φ(E), normalised to sum 1 (one per bin).</summary>
    public double[] EnergyIntegratingWeights()
    {
        var w = new double[_energies.Length];
        double sum = 0.0;
        for (int i = 0; i < w.Length; i++) { w[i] = _energies[i] * _fluence[i]; sum += w[i]; }
        for (int i = 0; i < w.Length; i++) w[i] /= sum;
        return w;
    }

    /// <summary>Air-kerma weight of each bin, φ(E)·E·(μen/ρ)_air(E) (relative units; dry air of <see cref="BuiltInMaterials.Air"/>).</summary>
    public double[] AirKermaPerBin()
    {
        CrossSectionTables tables = CrossSectionTables.Load();
        var k = new double[_energies.Length];
        for (int i = 0; i < k.Length; i++)
            k[i] = _fluence[i] == 0.0 ? 0.0
                : _fluence[i] * _energies[i] * MaterialMixing.MassEnergyAbsorption(BuiltInMaterials.Air.MassFractions, _energies[i], tables);
        return k;
    }

    /// <summary>Air kerma of the spectrum (relative units): Σ φ E (μen/ρ)_air.</summary>
    public double AirKerma() => AirKermaPerBin().Sum();

    /// <summary>First half-value layer, mm of <paramref name="material"/> (aluminium when null): the thickness that halves the air kerma.</summary>
    public double Hvl1Mm(PhantomMaterial? material = null) => KermaFractionThicknessMm(material ?? FilterMaterials.Aluminium, Half);

    /// <summary>Second half-value layer, mm: the extra thickness that halves the air kerma again (quarter-value layer minus HVL1).</summary>
    public double Hvl2Mm(PhantomMaterial? material = null)
    {
        PhantomMaterial m = material ?? FilterMaterials.Aluminium;
        return KermaFractionThicknessMm(m, Quarter) - KermaFractionThicknessMm(m, Half);
    }

    /// <summary>Homogeneity coefficient HVL1/HVL2 (aluminium when <paramref name="material"/> is null).</summary>
    public double HomogeneityCoefficient(PhantomMaterial? material = null) => Hvl1Mm(material) / Hvl2Mm(material);

    /// <summary>Thickness (mm) of <paramref name="material"/> that leaves <paramref name="fraction"/> of the air kerma (bisection to 1e-9 mm).</summary>
    public double KermaFractionThicknessMm(PhantomMaterial material, double fraction)
    {
        if (!(fraction > 0.0 && fraction < 1.0)) throw new ArgumentOutOfRangeException(nameof(fraction), fraction, "Fraction must be in (0, 1).");
        double[] k = AirKermaPerBin();
        double[] mu = LinearAttenuationPerMm(material);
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
