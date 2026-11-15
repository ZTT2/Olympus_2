using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Pipeline;

/// <summary>One rotation's scatter: its centre (scanner z, mm), the sinogram rows (slices) it covers and the coarse estimate.</summary>
public sealed record RotationScatter(double CentreZMm, IReadOnlyList<int> Rows, CtScatterResult Estimate);

/// <summary>The scatter stage's result: the primary-plus-scatter line integrals and each rotation's coarse estimate (for the correction).</summary>
public sealed record ScatterStageResult(Sinogram Signal, IReadOnlyList<RotationScatter> Rotations);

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
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>Seed stride between rotations of one acquisition (an odd 64-bit constant, the golden ratio's fraction), so rotations draw independent streams.</summary>
    private const ulong RotationSeedStride = 0x9E3779B97F4A7C15UL;

    /// <summary>Lowest energy of the cross-section tables, keV (the detector response is evaluated from there up).</summary>
    private const double MinResponseKeV = 1.0;

    private Sinogram ProjectPrimary(RunContext run, IProgress<double> progress)
    {
        int samples = run.Request.Recipe.SliceProfileSamples;
        if (samples < 1) throw new ArgumentOutOfRangeException(nameof(run), samples, "SliceProfileSamples must be at least 1.");
        if (samples == 1) return _operators.ForwardProjector.Project(run.ProjectionRequest(run.Phantom, run.SlicesZMm), progress, run.CancellationToken);
        double t = run.SliceThicknessMm;
        double[] rows = run.SlicesZMm.SelectMany(z => Enumerable.Range(0, samples).Select(k => z + t * ((k + 0.5) / samples - 0.5))).ToArray();
        Sinogram fine = _operators.ForwardProjector.Project(run.ProjectionRequest(run.Phantom, rows), progress, run.CancellationToken);
        var result = new Sinogram(run.SlicesZMm, fine.Views, fine.Channels);
        Parallel.For(0, run.SlicesZMm.Length * fine.Views, i =>
        {
            int slice = i / fine.Views, view = i % fine.Views;
            for (int c = 0; c < fine.Channels; c++)
            {
                double sum = 0.0;
                for (int k = 0; k < samples; k++) sum += Math.Exp(-fine[slice * samples + k, view, c]);
                result.Values[result.Index(slice, view, c)] = (float)-Math.Log(sum / samples);
            }
        });
        return result;
    }

    private static string SliceProfileText(RunContext run) => run.Request.Recipe.SliceProfileSamples <= 1 ? "centre-row"
        : FormattableString.Invariant($"{run.Request.Recipe.SliceProfileSamples}x{run.SliceThicknessMm:R}");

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
        else key.Add("kernels", run.KernelSpec().Key);
        return key.Hash();
    }

    /// <summary>Every setting of <paramref name="o"/> that changes the estimate (not the thread count), invariant culture.</summary>
    internal static string ScatterOptionsText(CtScatterOptions o)
    {
        MonteCarloScatterOptions t = o.Transport;
        return FormattableString.Invariant(
            $"views={o.SparseViews};bins={o.ChannelsPerBin}x{o.RowsPerBin};target={o.TargetHu:R};n={o.MinHistoriesPerView}-{o.MaxHistoriesPerView};rounds={o.BatchesPerRound};central={o.CentralRadiusMm:R};avg={o.NoiseAveragingViews?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"};sigma={o.FixedSigmaBins?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "adaptive"};fd={t.ForcedDetectionBins};cut={t.CutoffKeV:R};batch={t.HistoriesPerBatch};rr={t.RouletteWeightFraction:R}/{t.RouletteSurvival:R};unc={t.TallyUncollided}");
    }

    private ScatterStageResult ComputeScatter(RunContext run, Sinogram primary, IProgress<double> progress)
    {
        CtAcquisitionRequest r = run.Request;
        ScatterKernelTable? table = r.Recipe.Scatter == ScatterModel.Kernel ? run.KernelTable() : null;
        List<(double CentreZMm, int[] Rows)> groups = RotationGroups(run.SlicesZMm, run.Rows * run.RowWidthMm, run.SliceThicknessMm);
        Sinogram result = primary.Clone();
        var rotations = new List<RotationScatter>();
        for (int g = 0; g < groups.Count; g++)
        {
            (double centre, int[] rows) = groups[g];
            CompiledPhantom placed = CompiledPhantom.Compile(r.Phantom, r.Placement with { OffsetZMm = r.Placement.OffsetZMm - centre });
            var request = new ScatterRequest(placed, r.Materials, run.Geometry, run.Rows, run.RowWidthMm, run.Beam.AtFanAngle, run.ScatterResponse,
                run.AcceptanceFor, r.Recipe.Scatter, r.Recipe.ScatterOptions, ScatterVoxelMm, unchecked(r.Seed + (ulong)g * RotationSeedStride), table);
            CtScatterResult estimate = _operators.PhotonTransport.Estimate(request, new ScaledProgress(progress, (double)g / groups.Count, 1.0 / groups.Count),
                run.CancellationToken);
            float[] s = estimate.InterpolateAt(run.Geometry, RelativeRows(run, rows, centre), run.RowWidthMm);
            Combine(result, rows, (row, i, value) => (float)-Math.Log(Math.Exp(-primary.Values[i]) + Math.Max(0f, s[row])), run.CancellationToken);
            rotations.Add(new RotationScatter(centre, rows, estimate));
        }
        return new ScatterStageResult(result, rotations);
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

    private static string ScatterCorrectionText(RunContext run)
    {
        if (!UsesScatterCorrection(run)) return "none";
        ScatterCorrectionOptions o = run.Request.Recipe.ScatterCorrection;
        return FormattableString.Invariant($"kernels={StageKey.Sha256(run.KernelSpec().Key)};iterations={o.Iterations};min={o.MinCorrectedFraction:R}");
    }

    /// <summary>The measured sinogram with the kernel scatter estimate of each rotation subtracted before the log (see the type).</summary>
    private static Sinogram CorrectScatter(RunContext run, Sinogram measured, ScatterStageResult scatter)
    {
        ScatterCorrectionOptions o = run.Request.Recipe.ScatterCorrection;
        if (o.Iterations < 1 || !(o.MinCorrectedFraction > 0 && o.MinCorrectedFraction < 1))
            throw new ArgumentOutOfRangeException(nameof(run), "Scatter correction iterations must be positive and the minimum fraction in (0, 1).");
        ScatterKernelTable table = run.KernelTable();
        Sinogram result = measured.Clone();
        foreach (RotationScatter rotation in scatter.Rotations)
        {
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
        }
        return result;
    }

    private sealed partial class RunContext
    {
        private ScatterKernelSpec? _kernelSpec;
        private ScatterKernelTable? _kernelTable;

        /// <summary>Detector rows of the unit (the scatter field).</summary>
        public int Rows { get; }

        /// <summary>Row width at the isocentre, mm.</summary>
        public double RowWidthMm { get; }

        /// <summary>The scatter stage's result of this run (null when the stage is off).</summary>
        public ScatterStageResult? Scatter { get; set; }

        /// <summary>
        /// The detector's response per photon for the scatter: its first moment M1(E), keV (the projector's energy weight); 0 below
        /// <see cref="MinResponseKeV"/> (the transport tabulates the response from 0 keV; no photon below its 5 keV cut-off scores).
        /// </summary>
        public ScatterResponse ScatterResponse => e => e >= MinResponseKeV ? Request.Detector.Response(e).FirstMomentKeV : 0.0;

        /// <summary>The unit's anti-scatter grid on a coarse detector (null without a grid).</summary>
        public Func<ArcScatterDetector, ScatterAcceptance>? AcceptanceFor => Grid is { } g ? det => GridAcceptance.For(det, g) : null;

        /// <summary>The unit's kernel table spec at the request's kV, bowtie, detector and grid.</summary>
        public ScatterKernelSpec KernelSpec() => _kernelSpec ??= new ScatterKernelSpec(Geometry, Rows, RowWidthMm, Beam.AtFanAngle, ScatterResponse,
            FormattableString.Invariant($"{UnitHash(Request.Unit)};kv={Request.Kv:R};bowtie={BowtieName};detector={Request.Detector.Description};response=first-moment"))
        {
            ChannelsPerBin = Request.Recipe.ScatterOptions.ChannelsPerBin,
            RowsPerBin = Request.Recipe.ScatterOptions.RowsPerBin,
            Acceptance = AcceptanceFor,
            AcceptanceKey = Grid is null ? "none" : Grid.Description + ":geometric",
        };

        /// <summary>The kernel table of <see cref="KernelSpec"/> from the photon-transport operator (generated once per unit, beam and field).</summary>
        public ScatterKernelTable KernelTable() => _kernelTable ??= _owner._operators.PhotonTransport.KernelTable(KernelSpec(), CancellationToken);

        public ScatterFingerprint ScatterFingerprint() => new()
        {
            Model = Request.Recipe.Scatter,
            Correction = UsesScatterCorrection(this),
            Grid = Grid?.Description ?? "none",
            KernelTableKeySha256 = _kernelTable is null ? null : StageKey.Sha256(_kernelTable.Key),
            KernelAmplitudeFactor = _kernelTable?.AmplitudeFactor,
            Rotations = Scatter?.Rotations.Select(r => new RotationScatterFingerprint(r.CentreZMm, r.Rows.Select(i => SlicesZMm[i]).ToArray(),
                r.Estimate.Views, r.Estimate.SigmaBins.ToArray(), r.Estimate.HistoriesPerView.ToArray(), r.Estimate.ProxyHu.ToArray())).ToArray() ?? [],
        };
    }
}
