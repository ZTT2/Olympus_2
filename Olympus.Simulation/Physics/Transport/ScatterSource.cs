using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// The photon spectrum of a scatter source as a function of the in-plane position on its aperture: <see cref="Bins"/> equal bins of
/// the aperture's first half-width, each with discrete energies (keV), a sampling CDF and a relative fluence per steradian (bowtie
/// attenuation lowers it off axis). A uniform spectrum has one bin.
/// </summary>
public sealed class ScatterSpectrum
{
    private readonly double[][] _energies;
    private readonly double[][] _probabilities;
    private readonly double[][] _cdf;
    private readonly double[] _fluence;

    private ScatterSpectrum(IReadOnlyList<XraySpectrum> bins)
    {
        int n = bins.Count;
        _energies = new double[n][];
        _probabilities = new double[n][];
        _cdf = new double[n][];
        _fluence = new double[n];
        for (int b = 0; b < n; b++)
        {
            XraySpectrum s = bins[b];
            int[] keep = Enumerable.Range(0, s.EnergiesKeV.Count).Where(i => s.Fluence[i] > 0.0).ToArray();
            if (keep.Length == 0) throw new ArgumentException("A scatter spectrum bin has no fluence.", nameof(bins));
            double total = keep.Sum(i => s.Fluence[i]);
            _energies[b] = keep.Select(i => Math.Min(s.EnergiesKeV[i], TransportMaterial.MaxEnergyKeV)).ToArray();
            _probabilities[b] = keep.Select(i => s.Fluence[i] / total).ToArray();
            _cdf[b] = new double[keep.Length];
            double acc = 0.0;
            for (int i = 0; i < keep.Length; i++) _cdf[b][i] = acc += _probabilities[b][i];
            _cdf[b][^1] = 1.0;
            _fluence[b] = total;
        }
        double reference = _fluence.Max();
        for (int b = 0; b < n; b++) _fluence[b] /= reference;
    }

    /// <summary>Number of bins across the aperture.</summary>
    public int Bins => _fluence.Length;

    /// <summary>One spectrum over the whole aperture.</summary>
    public static ScatterSpectrum Uniform(XraySpectrum spectrum) => new([spectrum]);

    /// <summary>
    /// Spectra per bin of the in-plane aperture coordinate a ∈ [−A1, A1] at distance D: bin b uses <paramref name="atFanAngle"/>(γ_b)
    /// with γ_b = atan(a_b / D) at the bin centre a_b (e.g. <c>CtBeam.AtFanAngle</c>: the spectrum after the bowtie).
    /// </summary>
    public static ScatterSpectrum ByFanAngle(Func<double, XraySpectrum> atFanAngle, double apertureDistanceMm, double halfWidthMm, int bins)
    {
        ArgumentNullException.ThrowIfNull(atFanAngle);
        if (bins < 1) throw new ArgumentOutOfRangeException(nameof(bins), bins, "At least one bin is needed.");
        var list = new XraySpectrum[bins];
        for (int b = 0; b < bins; b++)
        {
            double a = -halfWidthMm + (b + 0.5) * 2.0 * halfWidthMm / bins;
            list[b] = atFanAngle(Math.Atan2(a, apertureDistanceMm));
        }
        return new ScatterSpectrum(list);
    }

    /// <summary>Energies (keV) of bin <paramref name="bin"/>.</summary>
    public ReadOnlySpan<double> Energies(int bin) => _energies[bin];

    /// <summary>Probabilities (sum 1) of bin <paramref name="bin"/>.</summary>
    public ReadOnlySpan<double> Probabilities(int bin) => _probabilities[bin];

    /// <summary>Relative fluence per steradian of bin <paramref name="bin"/> (the largest bin is 1).</summary>
    public double Fluence(int bin) => _fluence[bin];

    /// <summary>The sampling CDF of bin <paramref name="bin"/> (last value 1; read by the GPU twin).</summary>
    internal ReadOnlySpan<double> Cdf(int bin) => _cdf[bin];

    /// <summary>Samples an energy of bin <paramref name="bin"/>.</summary>
    internal double Sample(int bin, ref TransportRandom rng)
    {
        double[] cdf = _cdf[bin];
        double u = rng.Next();
        int lo = 0, hi = cdf.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (cdf[mid] < u) lo = mid + 1;
            else hi = mid;
        }
        return _energies[bin][lo];
    }
}

/// <summary>
/// A point x-ray source emitting into a rectangular aperture (half-widths <see cref="HalfWidth1Mm"/> × <see cref="HalfWidth2Mm"/>) on
/// the plane at <see cref="ApertureDistanceMm"/> along <see cref="Axis"/>, spanned by <see cref="Axis1"/> and <see cref="Axis2"/>.
/// Directions are sampled uniformly on the aperture with weight dΩ, so tallies are per photon per steradian on the axis (scaled by the
/// spectrum's relative fluence).
/// </summary>
public sealed record ScatterSource(Vec3 PositionMm, Vec3 Axis, Vec3 Axis1, Vec3 Axis2, double ApertureDistanceMm, double HalfWidth1Mm,
    double HalfWidth2Mm, ScatterSpectrum Spectrum)
{
    /// <summary>Aperture area, mm².</summary>
    public double ApertureAreaMm2 => 4.0 * HalfWidth1Mm * HalfWidth2Mm;

    /// <summary>The spectrum bin of aperture coordinate <paramref name="a"/> (mm along <see cref="Axis1"/>).</summary>
    internal int SpectrumBin(double a)
    {
        int n = Spectrum.Bins;
        if (n == 1) return 0;
        return Math.Clamp((int)((a + HalfWidth1Mm) / (2.0 * HalfWidth1Mm) * n), 0, n - 1);
    }

    /// <summary>True when direction <paramref name="omega"/> (unit) passes the aperture; returns its spectrum bin.</summary>
    internal bool InAperture(Vec3 omega, out int bin)
    {
        bin = 0;
        double along = omega.Dot(Axis);
        if (!(along > 0)) return false;
        double a = ApertureDistanceMm * omega.Dot(Axis1) / along, b = ApertureDistanceMm * omega.Dot(Axis2) / along;
        if (Math.Abs(a) > HalfWidth1Mm || Math.Abs(b) > HalfWidth2Mm) return false;
        bin = SpectrumBin(a);
        return true;
    }
}
