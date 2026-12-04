using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Pipeline;

/// <summary>One rotation's scatter: its centre (scanner z, mm), the sinogram rows (slices) it covers and the coarse estimate.</summary>
public sealed record RotationScatter(double CentreZMm, IReadOnlyList<int> Rows, CtScatterResult Estimate);

/// <summary>The scatter stage's result: the primary-plus-scatter line integrals and each rotation's coarse estimate (for the correction).</summary>
public sealed record ScatterStageResult(Sinogram Signal, IReadOnlyList<RotationScatter> Rotations);

/// <summary>One rotation's kernel table: the rotation centre (scanner z, mm), the table's key and its amplitude factor at the body size.</summary>
public sealed record RotationKernelTable(double CentreZMm, string TableKey, double AmplitudeFactor);

/// <summary>
/// The result of the "calibrate scatter correction" stage: the kernel table of every rotation (its key and amplitude), stored with the
/// stage so the fingerprint is the same whether the tables were generated, read from the kernel cache or not needed by a cached run.
/// </summary>
public sealed record ScatterKernelCalibration(IReadOnlyList<RotationKernelTable> Rotations)
{
    /// <summary>SHA-256 of the distinct table keys, ordinal order (the fingerprint's kernel table key).</summary>
    public string KeySha256 => StageKey.Sha256(string.Join("|", Distinct().Select(t => t.TableKey).Order(StringComparer.Ordinal)));

    /// <summary>Mean amplitude factor of the distinct tables.</summary>
    public double MeanAmplitudeFactor => Distinct().Average(t => t.AmplitudeFactor);

    private IEnumerable<RotationKernelTable> Distinct() => Rotations.DistinctBy(t => t.TableKey, StringComparer.Ordinal);
}

/// <summary>
/// The scatter stage and the scatter correction. Slices are grouped into axial rotations: sorted by z, each rotation takes the next
/// slices whose span fits the unit's field (rows × row width) less one slice thickness, centred on their mid-point, so every slice lies
/// inside its rotation's collimated field. Per rotation the photon-transport operator estimates the scatter-to-blank ratio s on the
/// coarse detector at sparse views (phantom placed with the rotation centre at z = 0, the beam after the bowtie, the detector's
/// first-moment response, the unit's anti-scatter grid as <see cref="GridAcceptance"/>); s is interpolated to every slice, view and
/// channel and added to the primary in intensity, p' = −ln(e^(−p) + s). The correction (reconstruct stage) needs the measured
/// transmission of every coarse bin, but the simulation projects only the requested slices, so it uses the stage's coarse measured
/// transmission T = t + s (t the analytic primary through the transport grid): per sparse view the iterated kernel estimate ŝ(T)
/// (<see cref="ScatterCorrection.EstimateScatter"/>, the unit's kernel tables with the same grid), interpolated like s and subtracted
/// before the log, I_c = max(I − ŝ, f·I). With the scatter stage off there is nothing to correct and the correction does not apply.
/// The kernel tables follow each rotation's object length along z (<see cref="KernelScatter.ObjectExtent"/>), so a rotation at the end of
/// a phantom and one in its middle may use different tables.
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>Seed stride between rotations of one acquisition (an odd 64-bit constant, the golden ratio's fraction), so rotations draw independent streams.</summary>
    private const ulong RotationSeedStride = 0x9E3779B97F4A7C15UL;

    /// <summary>Lowest energy of the cross-section tables, keV (the detector response is evaluated from there up).</summary>
    private const double MinResponseKeV = 1.0;

    private Sinogram ProjectPrimary(RunContext run, IProgress<double> progress)
    {
        int samples = SliceProfileSamples(run);
        if (samples < 1) throw new ArgumentOutOfRangeException(nameof(run), samples, "SliceProfileSamples must be at least 1.");
        if (samples == 1) return ProjectSharingZInvariantRows(run, run.SlicesZMm, progress);
        double t = run.SliceThicknessMm;
        (double[] offsets, double[]? weights) = SliceProfileTaps(run.Request.Recipe, samples, t, run.RowWidthMm);
        int taps = offsets.Length;
        if (UsesProfileInBasis(run)) // D178: the rows weighted on the basis images, one projection per slice
        {
            ForwardProjectionRequest perSlice = run.PrimaryRequest(run.SlicesZMm);
            return _operators.ForwardProjector.Project(perSlice with { Voxel = perSlice.Voxel! with { Profile = new VoxelRowProfile(offsets, weights!) } },
                progress, run.CancellationToken);
        }
        double[] rows = run.SlicesZMm.SelectMany(z => offsets.Select(o => z + o)).ToArray();
        Sinogram fine = ProjectSharingZInvariantRows(run, rows, progress);
        var result = new Sinogram(run.SlicesZMm, fine.Views, fine.Channels);
        Parallel.For(0, run.SlicesZMm.Length * fine.Views, i =>
        {
            int slice = i / fine.Views, view = i % fine.Views;
            for (int c = 0; c < fine.Channels; c++)
            {
                double sum = 0.0;
                for (int k = 0; k < taps; k++) sum += weights is null ? Math.Exp(-fine[slice * taps + k, view, c]) : weights[k] * fine[slice * taps + k, view, c];
                // Box: one wide row sees the slice, averaged in intensity; Gaussian: thin rows combined after the log (a multi-row scanner)
                result.Values[result.Index(slice, view, c)] = (float)(weights is null ? -Math.Log(sum / taps) : sum);
            }
        });
        return result;
    }

    /// <summary>
    /// The z offsets (from the slice centre, mm) and normalised weights of the rows averaged per slice: <paramref name="samples"/> equal
    /// rows across the thickness (Box; null weights = equal), or a Gaussian of FWHM ratio × thickness sampled at the row width over ±1.25 FWHM (odd count, centred).
    /// </summary>
    internal static (double[] Offsets, double[]? Weights) SliceProfileTaps(SimulationRecipe recipe, int samples, double thicknessMm, double rowWidthMm)
    {
        if (recipe.SliceProfile == SliceProfileShape.Gaussian)
        {
            double fwhm = recipe.GaussianSliceFwhmRatio * thicknessMm, sigma = fwhm / (2.0 * Math.Sqrt(2.0 * Math.Log(2.0)));
            double step = Math.Min(rowWidthMm, thicknessMm / samples);
            int half = (int)Math.Ceiling(1.25 * fwhm / step);
            double[] o = Enumerable.Range(-half, 2 * half + 1).Select(k => k * step).ToArray();
            double[] w = o.Select(x => Math.Exp(-0.5 * x * x / (sigma * sigma))).ToArray();
            double sw = w.Sum();
            return (o, w.Select(x => x / sw).ToArray());
        }
        return (Enumerable.Range(0, samples).Select(k => thicknessMm * ((k + 0.5) / samples - 0.5)).ToArray(), null); // equal weights: summed, then divided (bit-identical to before D170)
    }

    /// <summary>
    /// Projects <paramref name="rowsZMm"/> casting only one row per z-invariant cross-section (<see cref="ZInvariantRows"/>) and copying
    /// it to the rows that share it: bit-identical to casting every row.
    /// </summary>
    private Sinogram ProjectSharingZInvariantRows(RunContext run, IReadOnlyList<double> rowsZMm, IProgress<double> progress)
    {
        if (run.Request.VoxelBase is not null) // a patient changes from row to row: every row is cast
            return _operators.ForwardProjector.Project(run.PrimaryRequest(rowsZMm), progress, run.CancellationToken);
        int[] representative = ZInvariantRows.Representatives(run.Request.Phantom, run.Request.Placement, rowsZMm);
        int[] cast = representative.Distinct().Order().ToArray();
        if (cast.Length == rowsZMm.Count) return _operators.ForwardProjector.Project(run.ProjectionRequest(run.Phantom, rowsZMm), progress, run.CancellationToken);
        Sinogram unique = _operators.ForwardProjector.Project(run.ProjectionRequest(run.Phantom, cast.Select(i => rowsZMm[i]).ToArray()), progress, run.CancellationToken);
        var result = new Sinogram(rowsZMm, unique.Views, unique.Channels);
        int length = unique.Views * unique.Channels;
        for (int row = 0; row < rowsZMm.Count; row++)
            Array.Copy(unique.Values, unique.Index(Array.IndexOf(cast, representative[row]), 0, 0), result.Values, result.Index(row, 0, 0), length);
        return result;
    }

    /// <summary>
    /// Rows averaged per slice: the recipe's count, or (null) the detector rows the slice covers, round(thickness / row width), at least 1
    /// (see <see cref="SimulationRecipe.SliceProfileSamples"/>).
    /// </summary>
    private static int SliceProfileSamples(RunContext run) => EffectiveSliceProfileSamples(run.Request.Recipe, run.SliceThicknessMm, run.RowWidthMm);

    /// <summary>The rows averaged per slice for <paramref name="recipe"/>: its own count, or (null) round(slice thickness / row width), at least 1.</summary>
    public static int EffectiveSliceProfileSamples(SimulationRecipe recipe, double sliceThicknessMm, double rowWidthMm)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return recipe.SliceProfileSamples ?? Math.Max(1, (int)Math.Round(sliceThicknessMm / rowWidthMm, MidpointRounding.AwayFromZero));
    }

    /// <summary>The rows averaged per slice when <paramref name="request"/> runs (the run's own count: sub-slices of an ADMIRE-style run are thinner).</summary>
    public static int EffectiveSliceProfileSamples(CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        Olympus.Simulation.Phantoms.CtUnitParameters ct = request.Unit.Ct ?? throw new ArgumentException($"Simulated unit '{request.Unit.KeyAtVersion}' is not a CT unit.", nameof(request));
        double rowWidthMm = ct.Detector.RowWidthAtIsocentreMm, outputMm = request.SliceThicknessMm ?? rowWidthMm;
        int subSlices = UsesSubSlices(request.Recipe) ? IterativeSubSlicesPerSlice(outputMm) : 1;
        return EffectiveSliceProfileSamples(request.Recipe, outputMm / subSlices, rowWidthMm);
    }

    /// <summary>True when the run weights its Gaussian profile on the voxel basis images (<see cref="SimulationRecipe.SliceProfileInBasis"/>).</summary>
    private static bool UsesProfileInBasis(RunContext run) => run.Request.VoxelBase is not null && run.Request.Recipe.SliceProfileInBasis
        && run.Request.Recipe.SliceProfile == SliceProfileShape.Gaussian && SliceProfileSamples(run) > 1;

    private static string SliceProfileText(RunContext run) => SliceProfileSamples(run) <= 1 ? "centre-row"
        : run.Request.Recipe.SliceProfile == SliceProfileShape.Gaussian
            ? FormattableString.Invariant($"gauss{run.Request.Recipe.GaussianSliceFwhmRatio:R}x{run.SliceThicknessMm:R}@{run.RowWidthMm:R}/{SliceProfileSamples(run)}")
              + (UsesProfileInBasis(run) ? "/basis" : "")
            : FormattableString.Invariant($"{SliceProfileSamples(run)}x{run.SliceThicknessMm:R}");

    /// <summary>
    /// Groups slices into rotations: each takes the next slices (by z) whose span is at most <paramref name="fieldMm"/> −
    /// <paramref name="sliceMm"/> (at least 0); the centre is the mid-point of its first and last slice.
    /// </summary>
    internal static List<(double CentreZMm, int[] Rows)> RotationGroups(IReadOnlyList<double> slicesZMm, double fieldMm, double sliceMm)
    {
        int[] order = Enumerable.Range(0, slicesZMm.Count).OrderBy(i => slicesZMm[i]).ToArray();
        double span = Math.Max(0.0, fieldMm - sliceMm);
        var groups = new List<(double, int[])>();
        for (int start = 0; start < order.Length;)
        {
            int end = start;
            while (end + 1 < order.Length && slicesZMm[order[end + 1]] - slicesZMm[order[start]] <= span + 1e-9) end++;
            groups.Add(((slicesZMm[order[start]] + slicesZMm[order[end]]) / 2.0, order[start..(end + 1)]));
            start = end + 1;
        }
        return groups;
    }

    private string ScatterKey(RunContext run, string primaryKey)
    {
        SimulationRecipe recipe = run.Request.Recipe;
        var key = new StageKey("scatter").Add("upstream", primaryKey).Add("model", recipe.Scatter.ToString());
        if (recipe.Scatter == ScatterModel.Off) return key.Hash();
        key.Add("options", ScatterOptionsText(recipe.ScatterOptions)).Add("voxelMm", ScatterVoxelMm)
            .Add("field", FormattableString.Invariant($"{run.Rows}x{run.RowWidthMm:R}")).Add("sliceMm", run.SliceThicknessMm)
            .Add("grid", run.Grid?.Description ?? "no-grid").Add("detector", run.Request.Detector.Description)
            .Add("operator", OperatorText(_operators.PhotonTransport));
        if (recipe.Scatter == ScatterModel.MonteCarlo) key.Add("seed", (long)run.Request.Seed);
        if (UsesKernelInScatterStage(run)) key.Add("kernels", run.KernelKeysText());
        if (run.Request.VoxelBase is not null) key.Add("voxelTissue", VoxelScatterText(run)); // D218: voxel runs only (they had no scatter before)
        return key.Hash();
    }

    /// <summary>Every setting of <paramref name="o"/> that changes the estimate (not the thread count), invariant culture.</summary>
    internal static string ScatterOptionsText(CtScatterOptions o)
    {
        MonteCarloScatterOptions t = o.Transport;
        return FormattableString.Invariant(
            $"views={o.SparseViews};bins={o.ChannelsPerBin}x{o.RowsPerBin};target={o.TargetHu:R};n={o.MinHistoriesPerView}-{o.MaxHistoriesPerView};rounds={o.BatchesPerRound};central={o.CentralRadiusMm:R};avg={o.NoiseAveragingViews?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"};sigma={o.FixedSigmaBins?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "adaptive"};fd={t.ForcedDetectionBins};cut={t.CutoffKeV:R};batch={t.HistoriesPerBatch};rr={t.RouletteWeightFraction:R}/{t.RouletteSurvival:R};unc={t.TallyUncollided};ratio={o.RatioSmoothing};aspect={o.RowSmoothingAspect:R}");
    }

    private ScatterStageResult ComputeScatter(RunContext run, Sinogram primary, IProgress<double> progress) =>
        AddScatter(run, primary, EstimateScatter(run, progress, run.CancellationToken));

    /// <summary>Every rotation's coarse estimate and its scatter-to-blank ratio at the rotation's slices, views and channels (no primary needed).</summary>
    private List<(RotationScatter Rotation, float[] Ratio)> EstimateScatter(RunContext run, IProgress<double> progress, CancellationToken cancellationToken)
    {
        CtAcquisitionRequest r = run.Request;
        List<(double CentreZMm, int[] Rows)> groups = run.RotationGroups();
        var rotations = new List<(RotationScatter, float[])>();
        for (int g = 0; g < groups.Count; g++)
        {
            (double centre, int[] rows) = groups[g];
            CompiledPhantom placed = run.PlacedAt(centre);
            ScatterKernelTable? table = UsesKernelInScatterStage(run) ? run.KernelTable(centre) : null;
            var request = new ScatterRequest(placed, r.Materials, run.Geometry, run.Rows, run.RowWidthMm, run.Beam.AtFanAngle, run.ScatterResponse,
                run.AcceptanceFor, r.Recipe.Scatter, r.Recipe.ScatterOptions, ScatterVoxelMm, unchecked(r.Seed + (ulong)g * RotationSeedStride), table)
            {
                SliceThicknessMm = run.SliceThicknessMm,
                AcceptanceGrid = run.Grid,
                Grid = r.VoxelBase is null ? null : run.VoxelGridAt(centre), // D218
            };
            CtScatterResult estimate = _operators.PhotonTransport.Estimate(request, new ScaledProgress(progress, (double)g / groups.Count, 1.0 / groups.Count),
                cancellationToken);
            float[] s = estimate.InterpolateAt(run.Geometry, RelativeRows(run, rows, centre), run.RowWidthMm);
            rotations.Add((new RotationScatter(centre, rows, estimate), s));
        }
        return rotations;
    }

    /// <summary>The primary with each rotation's scatter added in intensity, p' = −ln(e^(−p) + s) (rotations cover disjoint rows).</summary>
    private static ScatterStageResult AddScatter(RunContext run, Sinogram primary, List<(RotationScatter Rotation, float[] Ratio)> rotations)
    {
        Sinogram result = primary.Clone();
        foreach ((RotationScatter rotation, float[] s) in rotations)
            Combine(result, rotation.Rows, (row, i, value) => (float)-Math.Log(Math.Exp(-primary.Values[i]) + Math.Max(0f, s[row])), run.CancellationToken);
        return new ScatterStageResult(result, rotations.Select(x => x.Rotation).ToList());
    }

    /// <summary>
    /// True when the scatter stage of <paramref name="run"/> will be computed (not cached) with a photon transport off the CPU (D222): its
    /// estimate then runs beside the primary projection (<see cref="ScatterAhead"/>). A CPU transport would only share the cores the
    /// projection uses, so it keeps its place after the primary.
    /// </summary>
    private bool ScatterRunsAhead(RunContext run, string scatterKey) => run.Request.Recipe.Scatter != ScatterModel.Off
        && _operators.PhotonTransport.Backend != ComputeBackend.Cpu && !(_cache.TryGet(scatterKey, out object? cached) && cached is ScatterStageResult);

    /// <summary>
    /// The scatter stage's estimate started before the primary projection (D222) on a worker thread, in a compute-call log of its own that the
    /// scatter stage then takes over (so the stage's fingerprint names where the transport ran). Its progress reaches the run once the scatter
    /// stage has started. The run's shared state it reads (rotations, beam, response, transport grid) is made before it starts.
    /// </summary>
    private sealed class ScatterAhead : IDisposable
    {
        private readonly CancellationTokenSource _cancel;
        private readonly LateProgress _progress = new();
        private readonly Task<(List<(RotationScatter Rotation, float[] Ratio)> Rotations, ComputeCallLog Log)> _work;
        private readonly RunContext _run;

        private ScatterAhead(CtAcquisitionPipeline owner, RunContext run)
        {
            _run = run;
            _cancel = CancellationTokenSource.CreateLinkedTokenSource(run.CancellationToken);
            CancellationToken token = _cancel.Token;
            _work = Task.Run(() =>
            {
                using ComputeCallLog log = ComputeCallLog.Begin();
                return (owner.EstimateScatter(run, _progress, token), log);
            }, token);
        }

        /// <summary>Makes the run's shared state on this thread, then starts the estimate.</summary>
        public static ScatterAhead Start(CtAcquisitionPipeline owner, RunContext run)
        {
            foreach ((double centre, _) in run.RotationGroups()) _ = run.ExtentAt(centre);
            _ = run.Beam;
            _ = run.ScatterResponse;
            if (run.Request.VoxelBase is not null) _ = run.VoxelTransportGrid();
            return new ScatterAhead(owner, run);
        }

        /// <summary>The scatter stage's work: waits for the estimate, records its calls in the stage's log and adds it to <paramref name="primary"/>.</summary>
        public ScatterStageResult Finish(Sinogram primary, IProgress<double> progress)
        {
            _progress.Forward(progress);
            (List<(RotationScatter Rotation, float[] Ratio)> rotations, ComputeCallLog log) = _work.GetAwaiter().GetResult();
            log.ReplayInCurrent();
            return AddScatter(_run, primary, rotations);
        }

        /// <summary>Stops an estimate the run no longer needs (the primary failed or was cancelled) and waits for it.</summary>
        public void Dispose()
        {
            if (!_work.IsCompleted) _cancel.Cancel();
            try
            {
                _work.Wait();
            }
            catch (AggregateException)
            {
                // the run already failed or was cancelled; its own exception is the one that surfaces
            }
            _cancel.Dispose();
        }
    }

    /// <summary>Progress dropped until <see cref="Forward"/> names where it goes, then passed on (the latest value first).</summary>
    private sealed class LateProgress : IProgress<double>
    {
        private readonly Lock _gate = new();
        private IProgress<double>? _target;
        private double _latest;

        public void Forward(IProgress<double> target)
        {
            lock (_gate)
            {
                _target = target;
                target.Report(_latest);
            }
        }

        public void Report(double value)
        {
            lock (_gate)
            {
                _latest = value;
                _target?.Report(value);
            }
        }
    }

    private static double[] RelativeRows(RunContext run, IReadOnlyList<int> rows, double centre) => rows.Select(i => run.SlicesZMm[i] - centre).ToArray();

    /// <summary>Sets every sample of <paramref name="rows"/> of <paramref name="target"/> to f(index in the rotation's map, sinogram index, value).</summary>
    private static void Combine(Sinogram target, IReadOnlyList<int> rows, Func<long, long, float, float> f, CancellationToken ct)
    {
        int nv = target.Views, nc = target.Channels;
        Parallel.For(0, rows.Count * nv, new ParallelOptions { CancellationToken = ct }, k =>
        {
            int local = k / nv, view = k % nv;
            for (int c = 0; c < nc; c++)
            {
                long i = target.Index(rows[local], view, c);
                target.Values[i] = f(((long)local * nv + view) * nc + c, i, target.Values[i]);
            }
        });
    }

    private static bool UsesScatterCorrection(RunContext run) => run.Request.Recipe.Scatter != ScatterModel.Off && run.Request.Recipe.ScatterCorrection.Enabled;

    /// <summary>True when the scatter stage itself uses the kernel tables: the Kernel model, or the Monte Carlo's ratio smoothing.</summary>
    private static bool UsesKernelInScatterStage(RunContext run) => run.Request.Recipe.Scatter == ScatterModel.Kernel
        || (run.Request.Recipe.Scatter == ScatterModel.MonteCarlo && run.Request.Recipe.ScatterOptions.RatioSmoothing);

    /// <summary>True when the run needs the unit's kernel tables: the scatter stage (Kernel model, ratio smoothing) or the scatter correction.</summary>
    private static bool NeedsKernelTables(RunContext run) => UsesKernelInScatterStage(run) || UsesScatterCorrection(run);

    /// <summary>The "calibrate scatter correction" stage: loads or generates the kernel table of every rotation (distinct tables once).</summary>
    private static ScatterKernelCalibration CalibrateScatter(RunContext run, IProgress<double> progress)
    {
        List<(double CentreZMm, int[] Rows)> groups = run.RotationGroups();
        var distinct = groups.Select(g => run.ExtentAt(g.CentreZMm)).Distinct().ToList();
        var rotations = new List<RotationKernelTable>();
        foreach ((double centre, _) in groups)
        {
            int i = distinct.IndexOf(run.ExtentAt(centre));
            ScatterKernelTable table = run.KernelTable(centre, new ScaledProgress(progress, (double)i / distinct.Count, 1.0 / distinct.Count));
            rotations.Add(new RotationKernelTable(centre, table.Key, table.AmplitudeFactor));
        }
        return new ScatterKernelCalibration(rotations);
    }

    private static string ScatterCorrectionText(RunContext run)
    {
        if (!UsesScatterCorrection(run)) return "none";
        ScatterCorrectionOptions o = run.Request.Recipe.ScatterCorrection;
        return FormattableString.Invariant($"kernels={StageKey.Sha256(run.KernelKeysText())};iterations={o.Iterations};min={o.MinCorrectedFraction:R}");
    }

    /// <summary>The reconstruct stage's scatter correction of <paramref name="measured"/> for <paramref name="request"/> and its scatter stage result (for tests).</summary>
    internal Sinogram CorrectScatterForTests(CtAcquisitionRequest request, Sinogram measured, ScatterStageResult scatter) =>
        CorrectScatter(new RunContext(request, this, null, CancellationToken.None), measured, scatter);

    /// <summary>The measured sinogram with the kernel scatter estimate of each rotation subtracted before the log (see the type).</summary>
    private static Sinogram CorrectScatter(RunContext run, Sinogram measured, ScatterStageResult scatter)
    {
        ScatterCorrectionOptions o = run.Request.Recipe.ScatterCorrection;
        if (o.Iterations < 1 || !(o.MinCorrectedFraction > 0 && o.MinCorrectedFraction < 1))
            throw new ArgumentOutOfRangeException(nameof(run), "Scatter correction iterations must be positive and the minimum fraction in (0, 1).");
        Sinogram result = measured.Clone();
        var estimates = new List<(IReadOnlyList<int> Rows, float[] ScatterHat)>();
        foreach (RotationScatter rotation in scatter.Rotations)
        {
            ScatterKernelTable table = run.KernelTable(rotation.CentreZMm);
            CtScatterResult e = rotation.Estimate;
            var maps = new double[e.Views][];
            for (int v = 0; v < e.Views; v++)
            {
                run.CancellationToken.ThrowIfCancellationRequested();
                double[] t = e.PrimaryTransmission[v], s = e.ScatterToBlank[v];
                maps[v] = ScatterCorrection.EstimateScatter(table, t.Select((x, b) => x + s[b]).ToArray(), o);
            }
            float[] sHat = e.WithScatter(maps).InterpolateAt(run.Geometry, RelativeRows(run, rotation.Rows, rotation.CentreZMm), run.RowWidthMm);
            Combine(result, rotation.Rows, (row, _, value) =>
            {
                double intensity = Math.Exp(-value);
                return (float)-Math.Log(Math.Max(intensity - sHat[row], o.MinCorrectedFraction * intensity));
            }, run.CancellationToken);
            estimates.Add((rotation.Rows, sHat));
        }
        run.ScatterEstimates = estimates;
        return result;
    }

    /// <summary>
    /// The rays' variance and noise-free line integrals after the scatter correction (5B review finding 5): p' = −ln(I − Ŝ) with I = e^(−p)
    /// has dp'/dp = I/(I − Ŝ), so Var(p') = (I/(I − Ŝ))²·Var(p) at the noise-free mean (Ŝ, the stored estimate of
    /// <see cref="CorrectScatter"/>, does not depend on the ray's own noise); where the correction is clamped at the minimum fraction the gain
    /// is 1. The corrected mean is where the water correction's slope is then taken.
    /// </summary>
    private static (Sinogram Variance, Sinogram Mean) FoldScatterCorrection(RunContext run, Sinogram variance, Sinogram mean)
    {
        IReadOnlyList<(IReadOnlyList<int> Rows, float[] ScatterHat)> estimates = run.ScatterEstimates
            ?? throw new InvalidOperationException("The scatter correction runs before its variance is folded.");
        double minFraction = run.Request.Recipe.ScatterCorrection.MinCorrectedFraction;
        Sinogram folded = variance.Clone(), corrected = mean.Clone();
        foreach ((IReadOnlyList<int> rows, float[] sHat) in estimates)
        {
            Combine(folded, rows, (row, i, value) =>
            {
                double intensity = Math.Exp(-mean.Values[i]), remaining = intensity - sHat[row];
                return remaining >= minFraction * intensity ? (float)(value * (intensity / remaining) * (intensity / remaining)) : value;
            }, run.CancellationToken);
            Combine(corrected, rows, (row, i, value) =>
            {
                double intensity = Math.Exp(-mean.Values[i]);
                return (float)-Math.Log(Math.Max(intensity - sHat[row], minFraction * intensity));
            }, run.CancellationToken);
        }
        return (folded, corrected);
    }

    private sealed partial class RunContext
    {
        private readonly Dictionary<double, (double BelowMm, double AboveMm)> _extents = [];
        private readonly Dictionary<(double, double), ScatterKernelTable> _kernelTables = [];
        private List<(double CentreZMm, int[] Rows)>? _groups;

        /// <summary>Detector rows of the unit (the scatter field).</summary>
        public int Rows { get; }

        /// <summary>Row width at the isocentre, mm.</summary>
        public double RowWidthMm { get; }

        /// <summary>The scatter stage's result of this run (null when the stage is off).</summary>
        public ScatterStageResult? Scatter { get; set; }

        /// <summary>The scatter correction's estimate Ŝ per rotation (its rows, and Ŝ per sample of them), once the correction has run.</summary>
        public IReadOnlyList<(IReadOnlyList<int> Rows, float[] ScatterHat)>? ScatterEstimates { get; set; }

        /// <summary>The "calibrate scatter correction" stage's result (null when the run needs no kernel tables).</summary>
        public ScatterKernelCalibration? KernelCalibration { get; set; }

        /// <summary>
        /// The detector's response per photon for the scatter: its first moment M1(E), keV (the projector's energy weight); 0 below
        /// <see cref="MinResponseKeV"/> (the transport tabulates the response from 0 keV; no photon below its 5 keV cut-off scores). It is
        /// worked out once per energy and run: every view of every rotation and the kernel tables read the same energy grid, and each
        /// evaluation integrates the K escape over depth (~1 s per view of the voxel body, serially per rotation); the values are unchanged.
        /// </summary>
        public ScatterResponse ScatterResponse => _scatterResponse ??= Memoised(e => e >= MinResponseKeV ? Request.Detector.Response(e).FirstMomentKeV : 0.0);

        private ScatterResponse? _scatterResponse;

        private static ScatterResponse Memoised(ScatterResponse response)
        {
            var values = new System.Collections.Concurrent.ConcurrentDictionary<double, double>();
            return e => values.GetOrAdd(e, x => response(x));
        }

        /// <summary>The unit's anti-scatter grid on a coarse detector (null without a grid).</summary>
        public Func<ArcScatterDetector, ScatterAcceptance>? AcceptanceFor => Grid is { } g ? det => GridAcceptance.For(det, g) : null;

        /// <summary>The rotations of this run (<see cref="CtAcquisitionPipeline.RotationGroups"/> over the unit's field).</summary>
        public List<(double CentreZMm, int[] Rows)> RotationGroups() =>
            _groups ??= CtAcquisitionPipeline.RotationGroups(SlicesZMm, Rows * RowWidthMm, SliceThicknessMm);

        /// <summary>The phantom placed with the rotation centre <paramref name="centreZMm"/> at z = 0.</summary>
        public CompiledPhantom PlacedAt(double centreZMm) =>
            CompiledPhantom.Compile(Request.Phantom, Request.Placement with { OffsetZMm = Request.Placement.OffsetZMm - centreZMm });

        /// <summary>The object's water-equivalent length below and above the rotation centre (<see cref="KernelScatter.ObjectExtent"/>).</summary>
        public (double BelowMm, double AboveMm) ExtentAt(double centreZMm)
        {
            if (!_extents.TryGetValue(centreZMm, out var extent))
                _extents[centreZMm] = extent = Request.VoxelBase is null ? KernelScatter.ObjectExtent(PlacedAt(centreZMm), Request.Materials)
                    : KernelScatter.ObjectExtent(VoxelGridAt(centreZMm)); // D218
            return extent;
        }

        /// <summary>The unit's kernel table spec at the request's kV, bowtie, detector and grid, for the object length <paramref name="extent"/>.</summary>
        public ScatterKernelSpec KernelSpec((double BelowMm, double AboveMm) extent) => new(Geometry, Rows, RowWidthMm, Beam.AtFanAngle, ScatterResponse,
            FormattableString.Invariant($"{UnitHash(Request.Unit)};kv={Request.Kv:R};bowtie={BowtieName};detector={Request.Detector.Description};response=first-moment"))
        {
            ChannelsPerBin = Request.Recipe.ScatterOptions.ChannelsPerBin,
            RowsPerBin = Request.Recipe.ScatterOptions.RowsPerBin,
            Acceptance = AcceptanceFor,
            AcceptanceKey = Grid is null ? "none" : Grid.Description + ":geometric",
            ObjectBelowMm = extent.BelowMm,
            ObjectAboveMm = extent.AboveMm,
        };

        /// <summary>The keys of the kernel tables of every rotation, in rotation order (part of the scatter and correction keys).</summary>
        public string KernelKeysText() => string.Join("|", RotationGroups().Select(g => KernelSpec(ExtentAt(g.CentreZMm)).Key));

        /// <summary>
        /// The kernel table of the rotation centred at <paramref name="centreZMm"/> from the photon-transport operator (generated once per unit,
        /// beam, field and object length; normally already loaded by the "calibrate scatter correction" stage).
        /// </summary>
        public ScatterKernelTable KernelTable(double centreZMm, IProgress<double>? progress = null)
        {
            (double, double) extent = ExtentAt(centreZMm);
            if (!_kernelTables.TryGetValue(extent, out ScatterKernelTable? table))
                _kernelTables[extent] = table = _owner._operators.PhotonTransport.KernelTable(KernelSpec(extent), progress, CancellationToken);
            return table;
        }

        public ScatterFingerprint ScatterFingerprint() => new()
        {
            Model = Request.Recipe.Scatter,
            Correction = UsesScatterCorrection(this),
            Grid = Grid?.Description ?? "none",
            KernelTableKeySha256 = KernelCalibration?.KeySha256,
            KernelAmplitudeFactor = KernelCalibration?.MeanAmplitudeFactor,
            Rotations = Scatter?.Rotations.Select(r => new RotationScatterFingerprint(r.CentreZMm, r.Rows.Select(i => SlicesZMm[i]).ToArray(),
                r.Estimate.Views, r.Estimate.SigmaBins.ToArray(), r.Estimate.HistoriesPerView.ToArray(), r.Estimate.ProxyHu.ToArray())).ToArray() ?? [],
        };
    }
}
