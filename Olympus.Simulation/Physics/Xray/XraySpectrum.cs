using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Xray;

/// <summary>
/// An x-ray spectrum as photon fluence per 1 keV bin (bin centres in keV, any consistent fluence unit). Immutable: filtering and
/// normalising return new spectra. Attenuation uses the XCOM total μ/ρ (with coherent scattering, i.e. narrow-beam geometry) at the
/// bin centre. Air kerma and half-value layers are measuring tools of the physics tests (test support, <c>XraySpectrumHvl</c>).
/// </summary>
public sealed class XraySpectrum
{
    /// <summary>Width of every bin, keV.</summary>
    public const double BinWidthKeV = 1.0;

    /// <summary>Millimetres per centimetre (μ is in 1/cm, thicknesses in mm).</summary>
    public const double MmPerCm = 10.0;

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
}
