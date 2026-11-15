using Olympus.Simulation.Materials;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// First-order (water) beam-hardening correction per detector channel. For each channel the polyenergetic line integral of a water
/// path, p_c(L) = −ln Σ_E w_c(E) exp(−(μ_water − μ_air)(E)·L) (air-calibrated like the projector), is tabulated for L from 0 to
/// <see cref="MaxWaterMm"/> in steps of <see cref="StepMm"/>; a measured value p is mapped to the water-equivalent length L_c(p) by
/// linear interpolation in that table (linear extrapolation past its end) and replaced by μ_ref·L. A water object then reconstructs to
/// μ_ref everywhere (no cupping, no bowtie-dependent shift), and denser materials keep their residual beam hardening.
/// </summary>
public sealed class WaterBeamHardeningCorrection
{
    /// <summary>Longest tabulated water path, mm.</summary>
    public const double MaxWaterMm = 600.0;

    /// <summary>Table step, mm.</summary>
    public const double StepMm = 2.0;

    private const double MmPerCm = 10.0;

    private readonly double[][] _table; // [channel][k] = p at L = k·StepMm
    private readonly int _maxThreads;

    /// <summary>
    /// Builds the tables for the detected <paramref name="spectrum"/>; <paramref name="referenceMuPerMm"/> is μ_ref (1/mm). At most
    /// <paramref name="maxThreads"/> threads build the tables and apply the correction (0 = all processors).
    /// </summary>
    public WaterBeamHardeningCorrection(ProjectorSpectrum spectrum, double referenceMuPerMm, PhantomMaterial? world = null, int maxThreads = 0)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        if (!(referenceMuPerMm > 0.0)) throw new ArgumentOutOfRangeException(nameof(referenceMuPerMm), "μ_ref must be positive (1/mm).");
        ReferenceMuPerMm = referenceMuPerMm;
        _maxThreads = maxThreads;
        PhantomMaterial air = world ?? BuiltInMaterials.Air;
        int steps = (int)Math.Round(MaxWaterMm / StepMm);
        _table = new double[spectrum.Channels][];
        Parallel.For(0, spectrum.Channels, new ParallelOptions { MaxDegreeOfParallelism = Threads(maxThreads) }, c =>
        {
            ReadOnlySpan<double> e = spectrum.ChannelEnergiesKeV(c), w = spectrum.Weights(c);
            var dmu = new double[e.Length];
            for (int i = 0; i < e.Length; i++)
                dmu[i] = (MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, e[i]) - MaterialMixing.LinearAttenuationPerCm(air, e[i])) / MmPerCm;
            var t = new double[steps + 1];
            for (int k = 0; k <= steps; k++) t[k] = SpectralQuadrature.LineIntegral(dmu, w, k * StepMm);
            _table[c] = t;
        });
    }

    /// <summary>μ_ref, 1/mm.</summary>
    public double ReferenceMuPerMm { get; }

    /// <summary>The water-equivalent length (mm) of channel <paramref name="channel"/>'s value <paramref name="p"/>.</summary>
    public double WaterLengthMm(int channel, double p)
    {
        double[] t = _table[channel];
        if (p <= 0.0) return p / (t[1] / StepMm);
        int lo = 0, hi = t.Length - 1;
        if (p >= t[hi]) return hi * StepMm + (p - t[hi]) / ((t[hi] - t[hi - 1]) / StepMm);
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (t[mid] <= p) lo = mid; else hi = mid;
        }
        return (lo + (p - t[lo]) / (t[hi] - t[lo])) * StepMm;
    }

    /// <summary>A corrected copy of <paramref name="sinogram"/>: every value p becomes μ_ref·L_c(p).</summary>
    public Sinogram Apply(Sinogram sinogram, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sinogram);
        if (sinogram.Channels != _table.Length) throw new ArgumentException("The sinogram's channels do not match the correction.", nameof(sinogram));
        Sinogram output = sinogram.Clone();
        int perView = sinogram.Channels;
        Parallel.For(0, sinogram.RowZMm.Count * sinogram.Views, new ParallelOptions { MaxDegreeOfParallelism = Threads(_maxThreads), CancellationToken = cancellationToken }, rv =>
        {
            long start = (long)rv * perView;
            for (int c = 0; c < perView; c++)
                output.Values[start + c] = (float)(ReferenceMuPerMm * WaterLengthMm(c, sinogram.Values[start + c]));
        });
        return output;
    }

    private static int Threads(int maxThreads) => maxThreads > 0 ? maxThreads : Environment.ProcessorCount;
}
