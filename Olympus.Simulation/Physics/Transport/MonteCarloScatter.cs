using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// Monte Carlo x-ray scatter on a coarse detector. Histories start at the point source (direction uniform on its aperture, weight dΩ,
/// energy from the aperture bin's spectrum), are tracked through the <see cref="TransportGrid"/> by Woodcock tracking with local
/// majorants, and at every real collision score by forced detection: the expected signal of the next scatter towards a random subset of
/// k bins (weight N/k, unbiased) — angular density (Klein–Nishina·S or Thomson·F², per material) × attenuation exp(−Σ μ_m(E')·A_m)
/// along a voxel march to the bin centre × cos(incidence)/r² × response(E'). The photon then survives with weight (μ_coh + μ_inc)/μ
/// (photoelectric absorption by survival biasing), scatters with the sampled angle and continues; Russian roulette below a weight
/// fraction. Each batch of histories draws from its own Philox stream (seed, view, batch), each history from its own substream of it
/// (so an A/B with the same seed is correlated history by history), and fills its own tally; batches are summed
/// in batch order, so the result is bit-identical for a seed whatever the thread count.
/// </summary>
public sealed partial class MonteCarloScatter
{
    /// <summary>Histories between cancellation checks inside a batch.</summary>
    private const int CancelCheckInterval = 256;

    /// <summary>Energy-grid step of the precomputed response table, keV.</summary>
    private const double ResponseStepKeV = TransportMaterial.EnergyStepKeV;

    private readonly double[] _response; // response on the transport energy grid
    private readonly int _bins;

    /// <summary>Creates a run for <paramref name="grid"/>, <paramref name="source"/> and <paramref name="detector"/>.</summary>
    public MonteCarloScatter(TransportGrid grid, ScatterSource source, ScatterDetector detector, ScatterResponse response,
        MonteCarloScatterOptions? options = null, ScatterAcceptance? acceptance = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(detector);
        ArgumentNullException.ThrowIfNull(response);
        Grid = grid;
        Source = source;
        Detector = detector;
        Options = options ?? new MonteCarloScatterOptions();
        if (Options.HistoriesPerBatch < 1) throw new ArgumentOutOfRangeException(nameof(options), "HistoriesPerBatch must be positive.");
        Acceptance = acceptance;
        Response = response;
        _response = new double[TransportMaterial.EnergyCount];
        for (int i = 0; i < _response.Length; i++) _response[i] = response(i * ResponseStepKeV);
        _bins = detector.BinCount;
    }

    /// <summary>The transport grid.</summary>
    public TransportGrid Grid { get; }

    /// <summary>The source.</summary>
    public ScatterSource Source { get; }

    /// <summary>The coarse detector.</summary>
    public ScatterDetector Detector { get; }

    /// <summary>The settings.</summary>
    public MonteCarloScatterOptions Options { get; }

    /// <summary>The detector response.</summary>
    public ScatterResponse Response { get; }

    /// <summary>The angular acceptance (anti-scatter grid), or null for none.</summary>
    public ScatterAcceptance? Acceptance { get; }

    /// <summary>
    /// Runs batches <paramref name="firstBatch"/> … <paramref name="firstBatch"/> + <paramref name="count"/> − 1 of stream group
    /// <paramref name="view"/> and returns one tally per batch, in batch order. Throws <see cref="OperationCanceledException"/>
    /// within <see cref="CancelCheckInterval"/> histories of cancellation.
    /// </summary>
    public ScatterTally[] RunBatches(ulong seed, int view, int firstBatch, int count, CancellationToken cancellationToken = default)
    {
        if (count < 0 || firstBatch < 0) throw new ArgumentOutOfRangeException(nameof(count), "Batch numbers must not be negative.");
        var tallies = new ScatterTally[count];
        var po = new ParallelOptions
        {
            MaxDegreeOfParallelism = Options.MaxDegreeOfParallelism > 0 ? Options.MaxDegreeOfParallelism : Environment.ProcessorCount,
            CancellationToken = cancellationToken,
        };
        try
        {
            Parallel.For(0, count, po, i =>
            {
                ulong stream = ((ulong)(uint)view << 32) | (uint)(firstBatch + i);
                tallies[i] = RunBatch(seed, stream, cancellationToken);
            });
        }
        catch (AggregateException e) when (cancellationToken.IsCancellationRequested && e.InnerExceptions.All(x => x is OperationCanceledException))
        {
            throw new OperationCanceledException(cancellationToken);
        }
        return tallies;
    }

    /// <summary>Runs <paramref name="batches"/> batches from batch 0 and sums them in order.</summary>
    public ScatterTally Run(ulong seed, int view, int batches, CancellationToken cancellationToken = default)
    {
        var sum = new ScatterTally(_bins);
        foreach (ScatterTally t in RunBatches(seed, view, 0, batches, cancellationToken)) sum.Add(t);
        return sum;
    }

    /// <summary>
    /// Blank (no object) primary signal per bin centre: Σ_E φ(E)·R(E) · fluence · cos(incidence)/r² × acceptance, in the units of the
    /// tallies (response per mm² per photon per steradian); 0 for a bin outside the field.
    /// </summary>
    public double[] BlankSignal() => Enumerable.Range(0, _bins).Select(b => PrimaryAt(Detector.Centre(b), b, false)).ToArray();

    /// <summary>
    /// Analytic primary per bin through the transport grid (attenuation exp(−Σ μ_m(E)·A_m) along the voxel march), averaged over
    /// <paramref name="subPoints"/>² points of each bin (to compare with the area-averaged uncollided tally).
    /// </summary>
    public double[] AnalyticPrimary(int subPoints = 1)
    {
        var result = new double[_bins];
        Parallel.For(0, _bins, b =>
        {
            double sum = 0.0;
            for (int i = 0; i < subPoints; i++)
                for (int j = 0; j < subPoints; j++)
                    sum += PrimaryAt(Detector.Point(b, (i + 0.5) / subPoints - 0.5, (j + 0.5) / subPoints - 0.5), b, true);
            result[b] = sum / (subPoints * subPoints);
        });
        return result;
    }

    private double PrimaryAt(Vec3 d, int bin, bool attenuate)
    {
        Vec3 v = d - Source.PositionMm;
        double r2 = v.Dot(v);
        Vec3 omega = v * (1.0 / Math.Sqrt(r2));
        if (!Source.InAperture(omega, out int sb)) return 0.0;
        double cosDet = -omega.Dot(Detector.FaceNormal(d));
        if (!(cosDet > 0)) return 0.0;
        Span<double> area = stackalloc double[Grid.Materials.Count];
        area.Clear();
        if (attenuate) Grid.ArealDensity(Source.PositionMm, d, area);
        ReadOnlySpan<double> e = Source.Spectrum.Energies(sb), p = Source.Spectrum.Probabilities(sb);
        double sum = 0.0;
        for (int k = 0; k < e.Length; k++)
        {
            double mu = 0.0;
            for (int m = 0; m < area.Length; m++) mu += area[m] * Grid.Materials[m].Total(e[k]);
            sum += p[k] * ResponseAt(e[k]) * Math.Exp(-mu);
        }
        double acc = Acceptance?.Invoke(bin, omega) ?? 1.0;
        return sum * Source.Spectrum.Fluence(sb) * cosDet / r2 * acc;
    }

    private double ResponseAt(double keV)
    {
        double t = keV / ResponseStepKeV;
        int i = (int)t;
        if (i >= _response.Length - 1) return _response[^1];
        return _response[i] + (t - i) * (_response[i + 1] - _response[i]);
    }

    /// <summary>Rotates unit <paramref name="u"/> by polar cos <paramref name="c"/> and azimuth <paramref name="phi"/>.</summary>
    internal static Vec3 Rotate(Vec3 u, double c, double phi)
    {
        double s = Math.Sqrt(Math.Max(0.0, 1.0 - c * c)), cp = Math.Cos(phi), sp = Math.Sin(phi);
        if (Math.Abs(u.Z) > 0.99999999)
        {
            double sg = u.Z > 0 ? 1.0 : -1.0;
            return new Vec3(s * cp, s * sp, c * sg);
        }
        double t = Math.Sqrt(1.0 - u.Z * u.Z);
        return new Vec3(u.X * c + s * (u.X * u.Z * cp - u.Y * sp) / t, u.Y * c + s * (u.Y * u.Z * cp + u.X * sp) / t, u.Z * c - s * cp * t);
    }
}
