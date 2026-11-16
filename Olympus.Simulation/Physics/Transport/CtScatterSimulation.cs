using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>Settings of a CT Monte Carlo scatter estimate.</summary>
public sealed record CtScatterOptions
{
    /// <summary>Simulated views per rotation (24–72; scatter varies slowly with angle and is interpolated between them).</summary>
    public int SparseViews { get; init; } = 36;

    /// <summary>Detector channels per coarse bin.</summary>
    public int ChannelsPerBin { get; init; } = 8;

    /// <summary>Detector rows per coarse bin.</summary>
    public int RowsPerBin { get; init; } = 4;

    /// <summary>Stop when the noise proxy (<see cref="ScatterSmoothing"/>: the reconstructed pixel SD the Monte Carlo error adds) is at or below this, HU.</summary>
    public double TargetHu { get; init; } = 0.5;

    /// <summary>Fewest histories per view.</summary>
    public long MinHistoriesPerView { get; init; } = 200_000;

    /// <summary>Most histories per view.</summary>
    public long MaxHistoriesPerView { get; init; } = 100_000_000;

    /// <summary>Batches run between two checks of the stopping rule (even and odd batches form the two halves).</summary>
    public int BatchesPerRound { get; init; } = 32;

    /// <summary>The central region of the stopping rule: coarse channel bins whose ray passes within this distance of the isocentre, mm.</summary>
    public double CentralRadiusMm { get; init; } = 50.0;

    /// <summary>Views whose independent errors average in the reconstruction (the proxy's √V); null = <see cref="SparseViews"/>.</summary>
    public int? NoiseAveragingViews { get; init; }

    /// <summary>Fixed σ (coarse bins) instead of the history-adaptive one; null = adaptive.</summary>
    public double? FixedSigmaBins { get; init; }

    /// <summary>
    /// Smooth the ratio of the Monte Carlo to the kernel estimate of the same view (from its primary transmission, the unit's kernel
    /// table) and multiply back by the kernel estimate, so the smoothing removes noise without blurring the structure the kernel model
    /// already holds (the scatter's dip behind bone, its fall-off at the object's edge); needs the kernel table (<see cref="CtScatterSimulation.Run"/>).
    /// </summary>
    public bool RatioSmoothing { get; init; }

    /// <summary>
    /// Aspect of the smoothing: the σ of the stopping rule is applied as σ/√A across channel bins and σ·√A across row bins (the same
    /// noise reduction for A ≥ 1, less blur across the channels, where inserts and bone put the scatter's structure); 1 = isotropic.
    /// </summary>
    public double RowSmoothingAspect { get; init; } = 1.0;

    /// <summary>Transport settings (forced-detection subset, batch size, threads, cut-off).</summary>
    public MonteCarloScatterOptions Transport { get; init; } = new();
}

/// <summary>
/// A CT scatter estimate on the coarse detector at sparse views: scatter-to-blank ratio s = S / I₀ per (view, bin), i.e. the
/// detected intensity is I/I₀ = exp(−p) + s; with the σ used and the histories run per view.
/// </summary>
public sealed class CtScatterResult
{
    /// <summary>
    /// A result from its maps: per [view][bin] the scatter-to-blank ratio and the primary transmission, and per view the σ (coarse bins),
    /// histories and noise proxy (HU) of the run that made it (zeros for a kernel estimate).
    /// </summary>
    public CtScatterResult(int views, int bins1, int bins2, int channelsPerBin, int rowsPerBin, double[][] scatterToBlank, double[][] primaryTransmission,
        double[] sigmaBins, long[] histories, double[] proxyHu)
    {
        ArgumentNullException.ThrowIfNull(scatterToBlank);
        ArgumentNullException.ThrowIfNull(primaryTransmission);
        if (views < 1 || scatterToBlank.Length != views || primaryTransmission.Length != views || sigmaBins.Length != views || histories.Length != views
            || proxyHu.Length != views || scatterToBlank.Any(m => m.Length != bins1 * bins2) || primaryTransmission.Any(m => m.Length != bins1 * bins2))
            throw new ArgumentException("Every map needs one value per coarse bin and every per-view list one value per view.", nameof(scatterToBlank));
        Views = views;
        Bins1 = bins1;
        Bins2 = bins2;
        ChannelsPerBin = channelsPerBin;
        RowsPerBin = rowsPerBin;
        ScatterToBlank = scatterToBlank;
        PrimaryTransmission = primaryTransmission;
        SigmaBins = sigmaBins;
        HistoriesPerView = histories;
        ProxyHu = proxyHu;
    }

    /// <summary>Simulated views per rotation (view v at β = 2π v / Views).</summary>
    public int Views { get; }

    /// <summary>Coarse channel bins.</summary>
    public int Bins1 { get; }

    /// <summary>Coarse row bins.</summary>
    public int Bins2 { get; }

    /// <summary>Channels per coarse bin.</summary>
    public int ChannelsPerBin { get; }

    /// <summary>Rows per coarse bin.</summary>
    public int RowsPerBin { get; }

    /// <summary>Detector rows of the field (the last row bin is partial when they do not divide by <see cref="RowsPerBin"/>); default Bins2 × RowsPerBin.</summary>
    public int DetectorRows
    {
        get => _detectorRows ?? Bins2 * RowsPerBin;
        init
        {
            if (CoarseBins.Count(value, RowsPerBin) != Bins2) throw new ArgumentOutOfRangeException(nameof(value), value, $"{value} rows do not make {Bins2} bins of {RowsPerBin}.");
            _detectorRows = value;
        }
    }

    private readonly int? _detectorRows;

    /// <summary>Smoothed scatter-to-blank ratio per [view][bin] (bin = row bin · Bins1 + channel bin).</summary>
    public IReadOnlyList<double[]> ScatterToBlank { get; }

    /// <summary>Analytic primary transmission (through the transport grid) per [view][bin].</summary>
    public IReadOnlyList<double[]> PrimaryTransmission { get; }

    /// <summary>σ of the smoothing applied per view, coarse bins (for the fingerprint).</summary>
    public IReadOnlyList<double> SigmaBins { get; }

    /// <summary>Histories run per view.</summary>
    public IReadOnlyList<long> HistoriesPerView { get; }

    /// <summary>Noise proxy at stop per view, HU.</summary>
    public IReadOnlyList<double> ProxyHu { get; }

    /// <summary>Largest σ used over the views, coarse bins.</summary>
    public double MaxSigmaBins => SigmaBins.Max();

    /// <summary>A copy with the scatter-to-blank maps replaced by <paramref name="scatterToBlank"/> (e.g. a correction's estimate).</summary>
    public CtScatterResult WithScatter(double[][] scatterToBlank) => new(Views, Bins1, Bins2, ChannelsPerBin, RowsPerBin, scatterToBlank,
        PrimaryTransmission.ToArray(), SigmaBins.ToArray(), HistoriesPerView.ToArray(), ProxyHu.ToArray()) { DetectorRows = DetectorRows };

    /// <summary>
    /// The scatter-to-blank ratio at every (row, view, channel) of a sinogram of <paramref name="geometry"/> whose rows lie at
    /// <paramref name="rowZMm"/> (isocentre z relative to the field centre) in a field of rows of <paramref name="rowWidthMm"/>: linear
    /// between coarse row centres in z, cubic (Catmull-Rom) between coarse channel-bin centres (held at the edges) and between sparse
    /// views (periodic). Layout as <see cref="Sinogram"/>.
    /// </summary>
    public float[] InterpolateAt(FanBeamGeometry geometry, IReadOnlyList<double> rowZMm, double rowWidthMm)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(rowZMm);
        if (CoarseBins.Count(geometry.Channels, ChannelsPerBin) != Bins1 || rowZMm.Count < 1 || !(rowWidthMm > 0))
            throw new ArgumentException($"The result has {Bins1} channel bins of {ChannelsPerBin} and needs at least one row of positive width.", nameof(geometry));
        double z0 = -DetectorRows * rowWidthMm / 2.0;
        return InterpolateRows(geometry, rowZMm.Select(z => CoarseBins.Coordinate((z - z0) / rowWidthMm, DetectorRows, RowsPerBin)).ToArray());
    }

    /// <summary>Scatter-to-primary ratio per [view][bin].</summary>
    public double[] ScatterToPrimary(int view) => ScatterToBlank[view].Select((s, b) => s / Math.Max(PrimaryTransmission[view][b], 1e-30)).ToArray();

    /// <summary>
    /// The scatter-to-blank ratio interpolated to every (row, view, channel) of a sinogram of <paramref name="geometry"/> with
    /// <paramref name="rows"/> rows spanning the same field, as <see cref="InterpolateAt"/>. Layout as <see cref="Sinogram"/>: index =
    /// (row · Views + view) · Channels + channel.
    /// </summary>
    public float[] Interpolate(FanBeamGeometry geometry, int rows)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        if (CoarseBins.Count(geometry.Channels, ChannelsPerBin) != Bins1 || rows < 1)
            throw new ArgumentException($"The result has {Bins1} channel bins of {ChannelsPerBin} and needs at least one row.", nameof(geometry));
        double detectorRowsPerRow = (double)DetectorRows / rows; // the sinogram's rows span the same field (e.g. 64 rows, or 16 at the coarse-bin centres)
        return InterpolateRows(geometry, Enumerable.Range(0, rows).Select(row => CoarseBins.Coordinate((row + 0.5) * detectorRowsPerRow, DetectorRows, RowsPerBin)).ToArray());
    }

    /// <summary>The interpolation of <see cref="InterpolateAt"/> at coarse row coordinates <paramref name="rowCoordinates"/> (0 = the first row bin's centre).</summary>
    private float[] InterpolateRows(FanBeamGeometry geometry, double[] rowCoordinates)
    {
        int nv = geometry.ViewsPerRotation, nc = geometry.Channels, rows = rowCoordinates.Length;
        var channelTaps = new (int[] Index, double[] Weight)[nc];
        for (int ch = 0; ch < nc; ch++) channelTaps[ch] = CubicTaps(CoarseBins.Coordinate(ch + 0.5, nc, ChannelsPerBin), Bins1, periodic: false);
        var result = new float[(long)rows * nv * nc];
        Parallel.For(0, nv, view =>
        {
            (int[] vi, double[] vw) = CubicTaps((double)view * Views / nv, Views, periodic: true);
            var line = new double[Bins1];
            for (int row = 0; row < rows; row++)
            {
                (int r0, int r1, double fr) = Axis(rowCoordinates[row], Bins2);
                // the coarse channel line at this row and view: linear in z, cubic over the sparse views
                Array.Clear(line);
                for (int k = 0; k < 4; k++)
                {
                    double[] m = ScatterToBlank[vi[k]];
                    for (int i = 0; i < Bins1; i++) line[i] += vw[k] * ((1 - fr) * m[r0 * Bins1 + i] + fr * m[r1 * Bins1 + i]);
                }
                for (int ch = 0; ch < nc; ch++)
                {
                    (int[] ci, double[] cw) = channelTaps[ch];
                    result[((long)row * nv + view) * nc + ch] = (float)(cw[0] * line[ci[0]] + cw[1] * line[ci[1]] + cw[2] * line[ci[2]] + cw[3] * line[ci[3]]);
                }
            }
        });
        return result;
    }

    /// <summary>
    /// The four Catmull-Rom taps (Keys' cubic convolution, a = −½) at <paramref name="x"/> on samples 0 … n − 1: indices wrapped when
    /// <paramref name="periodic"/>, otherwise clamped (x itself clamped to [0, n − 1], so the edges are held).
    /// </summary>
    private static (int[] Index, double[] Weight) CubicTaps(double x, int n, bool periodic)
    {
        if (!periodic) x = Math.Clamp(x, 0.0, n - 1.0);
        int i = (int)Math.Floor(x);
        double t = x - i, t2 = t * t, t3 = t2 * t;
        double[] w = [0.5 * (-t3 + 2 * t2 - t), 0.5 * (3 * t3 - 5 * t2 + 2), 0.5 * (-3 * t3 + 4 * t2 + t), 0.5 * (t3 - t2)];
        var index = new int[4];
        for (int k = 0; k < 4; k++) index[k] = periodic ? ((i - 1 + k) % n + n) % n : Math.Clamp(i - 1 + k, 0, n - 1);
        return (index, w);
    }

    private static (int Lo, int Hi, double F) Axis(double x, int n)
    {
        if (x <= 0) return (0, 0, 0.0);
        if (x >= n - 1) return (n - 1, n - 1, 0.0);
        int lo = (int)Math.Floor(x);
        return (lo, lo + 1, x - lo);
    }
}

/// <summary>
/// Runs the Monte Carlo scatter of a CT acquisition at sparse views with the stopping rule: per view, batches run in rounds; after
/// each round the two seed-halves (even / odd batches) are smoothed and the noise proxy is computed (<see cref="ScatterSmoothing"/>).
/// σ is the least smoothing (0, 0.25, 0.5 … bins) whose proxy meets the target, capped by the history rule's σ(N) (N held at the floor
/// once past it, so more histories always lower the proxy at the cap); the view stops
/// once it has the floor of histories and meets the target, or at the cap. Cancellation is checked inside every batch.
/// </summary>
public static partial class CtScatterSimulation
{
    /// <summary>Step of the σ search below the history rule's σ, coarse bins.</summary>
    public const double SigmaLadderStepBins = 0.25;

    /// <summary>
    /// Scatter of <paramref name="grid"/> for <paramref name="geometry"/> with <paramref name="rows"/> rows of <paramref name="rowWidthMm"/>
    /// (at isocentre) centred on z = 0; <paramref name="spectrumAtFanAngle"/> gives the spectrum after the bowtie (e.g. CtBeam.AtFanAngle);
    /// <paramref name="acceptance"/> gives each view's detector its anti-scatter grid (e.g. <see cref="GridAcceptance.For"/>; none when null);
    /// <paramref name="kernelTable"/> is the unit's kernel table for <see cref="CtScatterOptions.RatioSmoothing"/>, and
    /// <paramref name="sliceThicknessMm"/> the reconstructed slice thickness the noise proxy averages over (0 = thin slices).
    /// </summary>
    public static CtScatterResult Run(TransportGrid grid, FanBeamGeometry geometry, int rows, double rowWidthMm, Func<double, XraySpectrum> spectrumAtFanAngle,
        ScatterResponse response, ulong seed, CtScatterOptions? options = null, Func<ArcScatterDetector, ScatterAcceptance>? acceptance = null,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default, ScatterKernelTable? kernelTable = null, double sliceThicknessMm = 0.0) =>
        Run(grid, geometry, rows, rowWidthMm, spectrumAtFanAngle, response, seed, options, acceptance, progress, cancellationToken, kernelTable, sliceThicknessMm,
            null);

    /// <summary>
    /// <see cref="Run(TransportGrid, FanBeamGeometry, int, double, Func{double, XraySpectrum}, ScatterResponse, ulong, CtScatterOptions?, Func{ArcScatterDetector, ScatterAcceptance}?, IProgress{double}?, CancellationToken, ScatterKernelTable?, double)"/>
    /// with the Monte Carlo batches run by the runner <paramref name="batches"/> makes for the sparse views (each view's
    /// <see cref="MonteCarloScatter.RunBatches"/> on the CPU when null; the GPU twin's runner otherwise). The stopping rule, the smoothing
    /// and the noise proxy are the same either way.
    /// </summary>
    public static CtScatterResult Run(TransportGrid grid, FanBeamGeometry geometry, int rows, double rowWidthMm, Func<double, XraySpectrum> spectrumAtFanAngle,
        ScatterResponse response, ulong seed, CtScatterOptions? options, Func<ArcScatterDetector, ScatterAcceptance>? acceptance,
        IProgress<double>? progress, CancellationToken cancellationToken, ScatterKernelTable? kernelTable, double sliceThicknessMm, ScatterBatchRunnerFactory? batches)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(spectrumAtFanAngle);
        CtScatterOptions o = options ?? new CtScatterOptions();
        if (o.RatioSmoothing && kernelTable is null) throw new ArgumentException("Ratio smoothing needs the unit's kernel table.", nameof(kernelTable));
        if (o.SparseViews < 1 || o.BatchesPerRound < 2) throw new ArgumentOutOfRangeException(nameof(options), "At least one view and two batches per round.");
        FanBeamGeometry sparse = SparseGeometry(geometry, o.SparseViews);
        ScatterSpectrum? spectrum = null;
        double waterMuPerMm = WaterMuPerMm(spectrumAtFanAngle);
        var maps = new double[o.SparseViews][];
        var transmissions = new double[o.SparseViews][];
        var sigmas = new double[o.SparseViews];
        var histories = new long[o.SparseViews];
        var proxies = new double[o.SparseViews];
        var detectors = new ArcScatterDetector[o.SparseViews];
        var runs = new MonteCarloScatter[o.SparseViews];
        for (int view = 0; view < o.SparseViews; view++)
        {
            var det = new ArcScatterDetector(sparse, view, rows, rowWidthMm, o.ChannelsPerBin, o.RowsPerBin);
            if (spectrum is null)
            {
                ScatterSource probe = det.Source(ScatterSpectrum.Uniform(spectrumAtFanAngle(0.0)));
                spectrum = ScatterSpectrum.ByFanAngle(spectrumAtFanAngle, probe.ApertureDistanceMm, probe.HalfWidth1Mm, det.Count1);
            }
            detectors[view] = det;
            runs[view] = new MonteCarloScatter(grid, det.Source(spectrum), det, response, o.Transport, acceptance?.Invoke(det));
        }
        IScatterBatchRunner runner = batches?.Invoke(runs, seed, o) ?? new CpuScatterBatchRunner(runs, seed);
        int finished = 0;
        void View(int view)
        {
            (maps[view], transmissions[view], sigmas[view], histories[view], proxies[view]) = RunView(runs[view], detectors[view], sparse, o, view,
                waterMuPerMm, o.RatioSmoothing ? kernelTable : null, sliceThicknessMm / (rowWidthMm * o.RowsPerBin), runner, cancellationToken);
            progress?.Report((Interlocked.Increment(ref finished) + 0.0) / o.SparseViews);
        }
        try
        {
            if (runner.ConcurrentViews <= 1)
                for (int view = 0; view < o.SparseViews; view++) View(view);
            else
                ForEachView(o.SparseViews, runner.ConcurrentViews, View, cancellationToken);
        }
        finally
        {
            (runner as IDisposable)?.Dispose();
        }
        return new CtScatterResult(o.SparseViews, detectors[0].Count1, detectors[0].Count2, o.ChannelsPerBin, o.RowsPerBin, maps, transmissions, sigmas,
            histories, proxies) { DetectorRows = rows };
    }

    /// <summary>
    /// Runs <paramref name="view"/> for views 0 … <paramref name="views"/> − 1 on up to <paramref name="threads"/> threads, in view order of
    /// starting; the first exception (a lost device, cancellation) is rethrown as itself, not wrapped.
    /// </summary>
    private static void ForEachView(int views, int threads, Action<int> view, CancellationToken ct)
    {
        try
        {
            Parallel.For(0, views, new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = ct }, view);
        }
        catch (AggregateException e)
        {
            Exception first = e.Flatten().InnerExceptions.FirstOrDefault(x => x is not OperationCanceledException) ?? e.InnerExceptions[0];
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
        }
    }

    /// <summary>
    /// μ_w (1/mm) of the noise proxy's HU scale: water's effective attenuation for the central beam hardened by
    /// <see cref="CtNumberReference.HardeningWaterMm"/> of water (the reference spectrum's convention; within a few % of the image's own
    /// water calibration, which is all a stopping rule needs).
    /// </summary>
    private static double WaterMuPerMm(Func<double, XraySpectrum> spectrumAtFanAngle) => CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water,
        spectrumAtFanAngle(0.0).Filter(BuiltInMaterials.Water, CtNumberReference.HardeningWaterMm)) / MmPerCm;

    /// <summary>Millimetres per centimetre.</summary>
    private const double MmPerCm = 10.0;

    private static (double[] Map, double[] Transmission, double Sigma, long Histories, double ProxyHu) RunView(MonteCarloScatter mc, ArcScatterDetector det,
        FanBeamGeometry g, CtScatterOptions o, int view, double waterMuPerMm, ScatterKernelTable? model, double sliceRowBins, IScatterBatchRunner runner,
        CancellationToken ct)
    {
        int bins = det.BinCount;
        double[] blank = mc.BlankSignal(), primary = mc.AnalyticPrimary();
        double[] t = primary.Select((p, b) => blank[b] > 0 ? p / blank[b] : 1.0).ToArray();
        double[]? shape = model is null ? null : ModelShape(model, t, det.Count1, det.Count2);
        double aspect = Math.Sqrt(o.RowSmoothingAspect);
        if (!(aspect > 0)) throw new ArgumentOutOfRangeException(nameof(o), o.RowSmoothingAspect, "The smoothing aspect must be positive.");
        double[] Smooth(double[] raw, double sigma) => shape is null
            ? ScatterSmoothing.Gaussian(raw, det.Count1, det.Count2, sigma / aspect, sigma * aspect)
            : ScatterSmoothing.RatioGaussian(raw, shape, det.Count1, det.Count2, sigma / aspect, sigma * aspect);
        int[] central = Enumerable.Range(0, det.Count1)
            .Where(i => Math.Abs(g.SourceToIsocentreMm * Math.Sin(det.BinGammaRad(i))) <= o.CentralRadiusMm).ToArray();
        if (central.Length == 0) central = [det.Count1 / 2];
        double tauMm = g.SourceToIsocentreMm * g.ChannelPitchRad;
        var a = new ScatterTally(bins);
        var bTally = new ScatterTally(bins);
        int next = 0;
        long perBatch = o.Transport.HistoriesPerBatch;
        double sigma = 0, proxy = double.PositiveInfinity;
        double[] mapA = new double[bins], mapB = new double[bins];
        while (true)
        {
            runner.AddBatches(view, next, o.BatchesPerRound, a, bTally, ct);
            next += o.BatchesPerRound;
            long n = a.Histories + bTally.Histories;
            double[] rawA = Ratio(a.MeanScatter(), blank), rawB = Ratio(bTally.MeanScatter(), blank);
            // the history rule's σ at the histories so far, but not below its value at the floor: σ(N) ∝ N^−¼ holds the per-bin noise
            // about constant, and the ramp-weighted reconstructed noise at the cap does not fall with N either, so a cap that kept falling
            // past the floor could keep the proxy above the target until the history cap; at a fixed σ it falls as N^−½
            double cap = o.FixedSigmaBins ?? ScatterSmoothing.AdaptiveSigmaBins(Math.Min(n, o.MinHistoriesPerView));
            // the least smoothing that meets the target, up to the cap (a fixed σ is used as given)
            for (double trial = o.FixedSigmaBins is null ? 0.0 : cap; ; trial = Math.Min(cap, trial + SigmaLadderStepBins))
            {
                sigma = trial;
                mapA = Smooth(rawA, sigma);
                mapB = Smooth(rawB, sigma);
                proxy = ScatterSmoothing.NoiseProxyHu(mapA, mapB, t, det.Count1, det.Count2, o.ChannelsPerBin, tauMm, central, waterMuPerMm,
                    o.NoiseAveragingViews ?? o.SparseViews, sliceRowBins);
                if (proxy <= o.TargetHu || trial >= cap) break;
            }
            if (n >= o.MinHistoriesPerView && proxy <= o.TargetHu) break;
            if (n + o.BatchesPerRound * perBatch > o.MaxHistoriesPerView) break;
        }
        var map = new double[bins];
        for (int b = 0; b < bins; b++) map[b] = 0.5 * (mapA[b] + mapB[b]);
        return (map, t, sigma, a.Histories + bTally.Histories, proxy);
    }

    private static double[] Ratio(double[] s, double[] blank) => s.Select((v, b) => blank[b] > 0 ? v / blank[b] : 0.0).ToArray();

    /// <summary>
    /// The geometry the scatter detectors are built on: <paramref name="geometry"/> at <paramref name="sparseViews"/> views, with the unit's
    /// channels and detector aperture (the scatter detector's cell width; null, the pitch, for a unit without apertureMm).
    /// </summary>
    internal static FanBeamGeometry SparseGeometry(FanBeamGeometry geometry, int sparseViews) => geometry.With(geometry.Channels, sparseViews);

    /// <summary>The kernel estimate's floor for ratio smoothing, as a fraction of its largest value in the view (bins outside the object, where it is near zero).</summary>
    private const double RatioFloorFraction = 0.05;

    /// <summary>
    /// The kernel scatter estimate of a view from its analytic primary transmission <paramref name="t"/> (the shape the ratio smoothing
    /// keeps), floored at <see cref="RatioFloorFraction"/> of its maximum so the ratio stays finite where the estimate vanishes.
    /// </summary>
    internal static double[] ModelShape(ScatterKernelTable table, double[] t, int n1, int n2)
    {
        if (table.Bins1 != n1 || table.Bins2 != n2)
            throw new ArgumentException($"The kernel table ({table.Bins1} × {table.Bins2} bins) does not match the coarse detector ({n1} × {n2}).", nameof(table));
        double[] k = KernelScatter.EstimateView(table, t);
        double floor = RatioFloorFraction * Math.Max(k.Max(), double.Epsilon);
        return k.Select(v => Math.Max(v, floor)).ToArray();
    }
}
