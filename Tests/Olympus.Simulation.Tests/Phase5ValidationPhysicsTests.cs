using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Phase 5 "Verified when" (explicit; the plan's Phase 5 acceptance), on the ACR phantom with the Realistic recipe on the CPU
/// (512², 1000 views, 5 × 5 sub-rays, 1 keV spectrum, Monte Carlo scatter behind the unit's anti-scatter grid, kernel scatter
/// correction, water and bone beam-hardening corrections, quantum and electronic noise). The Adult Abdomen preset is 120 kV, 200 mAs
/// (the unit's default; CTDIvol,32 ≈ 18 mGy, under the ACR's 25 mGy reference), 5 mm slices, Standard kernel, 210 mm display field.
/// Slices: module 1 at z = 0 (inserts, BBs), module 2 at 40 (rods), module 3 at 80 (uniformity), module 4 at 119 (bars). The
/// reference is the same run noise-free and scatter-free (at each kV it is also what "expected from the spectrum" means). Bar patterns
/// are "visible" by a Rose-type criterion (<see cref="BarVisibility"/>): the bar–gap amplitude (HU, measured on the noisy image and
/// averaged along the bars) is at least <see cref="RoseFactor"/> × the pixel noise SD of the module-3 centre ROI (400 mm²) of the same
/// image, and the pattern is not aliased (its profile's dominant frequency is within <see cref="BarPatternMeasure.AliasToleranceLpPerCm"/> of its own);
/// a fixed modulation threshold (5 %) failed the Standard kernel at 6 lp/cm with a ±45 HU bar amplitude against 3.6 HU of noise,
/// which any observer sees. The slice width is read from the wire ramps on a dedicated noise-free run that samples the 5 mm slice
/// profile every 0.1 mm (the pipeline otherwise averages the 8 detector rows a 5 mm slice covers, each at its row centre, which
/// resolves the 0.25 mm wires only where a row centre falls on one). Every number goes to %TEMP%/olympus-phase5-report.txt (appended).
/// </summary>
public partial class Phase5ValidationPhysicsTests
{
    private const double PresetMAs = 200.0, PresetSliceMm = 5.0, PresetFovMm = 210.0, UserMAs = 110.0;
    private static readonly double[] PresetSlices = [0.0, 40.0, 80.0, 119.0];
    private static readonly double[] Kvs = [80.0, 100.0, 120.0, 140.0];

    [Fact(Explicit = true)]
    public void Ct_numbers_at_120_kV_match_the_reference_and_the_acr_ranges_and_cupping_is_at_most_5_hu()
    {
        var failures = new List<string>();
        var sw = Stopwatch.StartNew();
        CtImageVolume reference = Run(Request(120, PresetSlices, ReferenceRecipe));
        double tRef = sw.Elapsed.TotalSeconds;
        sw.Restart();
        CtImageVolume realistic = Run(Request(120, PresetSlices, SimulationRecipe.Realistic), out SimulationFingerprint f);
        double tReal = sw.Elapsed.TotalSeconds;
        CtImageVolume uncorrected = Run(Request(120, PresetSlices, SimulationRecipe.Realistic with { ScatterCorrection = new ScatterCorrectionOptions { Enabled = false } }));
        Dictionary<string, double> hRef = InsertMeans(reference, 0), hReal = InsertMeans(realistic, 0), hUnc = InsertMeans(uncorrected, 0);
        Log($"== 120 kV CT numbers (module 1, 200 mm² ROIs), reference {F(tRef, "F0")} s, realistic {F(tReal, "F0")} s ==");
        foreach (RotationScatterFingerprint r in f.Scatter!.Rotations)
            Log($"  scatter rotation z {F(r.CentreZMm)}: {r.SparseViews} views, histories/view {r.HistoriesPerView.Min():N0}-{r.HistoriesPerView.Max():N0}, sigma {F(r.SigmaBinsPerView.Min(), "F2")}-{F(r.SigmaBinsPerView.Max(), "F2")} bins, proxy max {F(r.ProxyHuPerView.Max(), "F3")} HU");
        Log($"  grid {f.Scatter.Grid}");
        foreach (string file in Directory.GetFiles(Path.Combine(Path.GetTempPath(), "olympus-scatter-kernels-p5"), "*.osk"))
        {
            ScatterKernelTable t;
            try
            {
                using FileStream stream = File.OpenRead(file);
                t = ScatterKernelTable.Read(stream);
            }
            catch (InvalidDataException)
            {
                continue; // a table of an older format (it is regenerated under its new key)
            }
            string kv = t.Key.Split(';').FirstOrDefault(x => x.StartsWith("kv=", StringComparison.Ordinal)) ?? "?";
            string length = t.Key.Split(';').FirstOrDefault(x => x.StartsWith("object=", StringComparison.Ordinal)) ?? "object=?";
            Log($"  kernel table {kv} {length} mm: amplitudes {string.Join(" / ", t.Amplitudes.Select(x => F(x, "F3")))} at {string.Join(" / ", t.AmplitudeSizesMm)} mm, worst calibration RMS {F(100 * t.CalibrationRmsError, "F1")} %");
        }
        Log($"  reference: {Describe(hRef)}");
        Log($"  realistic (MC + grid + correction, 200 mAs): {Describe(hReal)}");
        Log($"  realistic, correction off (teaching): {Describe(hUnc)}");
        foreach (var i in Inserts)
        {
            double d = hReal[i.Name] - hRef[i.Name], tol = i.Name == "bone" ? 15.0 : i.WaterLike ? 3.0 : double.NaN;
            bool inRange = hReal[i.Name] >= i.Lo && hReal[i.Name] <= i.Hi;
            Log($"  {i.Name}: realistic - reference {F(d, "+0.0;-0.0")} HU (tol {(double.IsNaN(tol) ? "-" : "±" + F(tol, "F0"))}) {(double.IsNaN(tol) || Math.Abs(d) <= tol ? "PASS" : "FAIL")}; ACR 2017 [{i.Lo}, {i.Hi}] {(inRange ? "PASS" : "FAIL")}");
            if (!double.IsNaN(tol) && Math.Abs(d) > tol) failures.Add($"{i.Name} differs from the reference by {F(d)} HU");
            if (!inRange) failures.Add($"{i.Name} {F(hReal[i.Name])} HU outside [{i.Lo}, {i.Hi}]");
        }
        foreach ((string name, CtImageVolume v) in new[] { ("reference", reference), ("realistic", realistic), ("correction off", uncorrected) })
        {
            (double centre, double[] edges) = Uniformity(v, 80);
            double ring = Roi(v, 80, 0, 0, 20).Mean - RingMean(v, 80, 80, 90);
            Log($"  uniformity (module 3) {name}: centre {F(centre)} HU, edge - centre 12/3/6/9 h {string.Join(" / ", edges.Select(e => F(e, "+0.0;-0.0")))}, centre(r<20) - ring(80-90) {F(ring, "+0.0;-0.0")} HU");
            if (name == "realistic" && edges.Max(Math.Abs) > 5.0) failures.Add($"cupping {F(edges.Max(Math.Abs))} HU > 5");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    private static double RingMean(CtImageVolume v, double z, double rMin, double rMax)
    {
        int s = SliceAt(v, z);
        double sum = 0;
        int n = 0;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double r = Math.Sqrt(X(v, col) * X(v, col) + Y(v, row) * Y(v, row));
                if (r < rMin || r >= rMax) continue;
                sum += v.At(s, row, col);
                n++;
            }
        return sum / n;
    }

    /// <summary>
    /// CT numbers and noise from 80 to 140 kV. The expected kV change of bone and acrylic is that of the reference reconstruction at each
    /// kV (noise-free, scatter-free; the plan's reference), and the Realistic change (Monte Carlo scatter, grid, correction, BHC; noise off,
    /// so a 0.8 HU acrylic tolerance is not swamped by the ROI's noise) must be within 3 % of the reference's 80–140 kV change; the noisy
    /// run's change is logged. Noise: the module-3 (uniformity) centre ROI of 400 mm² at 110 mAs, 5 mm, Standard, where the user's
    /// 9.4/6.4/4.6/4.1 HU were measured, as the SD of the noisy-minus-noise-free difference image (the quantum and electronic noise
    /// alone). The plain pixel SD there is logged too: while the slice was reconstructed from its central row, which cut the 0.28 mm
    /// distance beads at full strength (a real 5 mm slice dilutes them about 18 times), their streaks added ≈ 2.6 HU of noise-free
    /// structure to the ROI at every kV and compressed the ratio (1.59 against 1.93 for the noise alone, scatter off); the slice now
    /// averages the 8 detector rows it covers, whose centres (± 0.31 mm and further from the bead plane) miss the 0.14 mm-radius beads.
    /// </summary>
    [Fact(Explicit = true)]
    public void Ct_numbers_and_noise_follow_the_spectrum_from_80_to_140_kV()
    {
        var failures = new List<string>();
        var reference = new Dictionary<double, Dictionary<string, double>>();
        var realistic = new Dictionary<double, Dictionary<string, double>>();
        var noisyHu = new Dictionary<double, Dictionary<string, double>>();
        var sd = new Dictionary<double, double>();
        double roi = Math.Sqrt(400.0 / Math.PI);
        Log("== kV dependence (reference vs Realistic noise-free; noise: Realistic, 110 mAs, 5 mm, Standard, module-3 centre ROI 400 mm²) ==");
        foreach (double kv in Kvs)
        {
            double[] slices = kv == 120 ? PresetSlices : [0.0, 40.0, 80.0];
            reference[kv] = InsertMeans(Run(Request(kv, slices, ReferenceRecipe)), 0);
            CtImageVolume clean = Run(Request(kv, slices, SimulationRecipe.Realistic with { QuantumNoise = false }, UserMAs));
            CtImageVolume noisy = Run(Request(kv, slices, SimulationRecipe.Realistic, UserMAs));
            realistic[kv] = InsertMeans(clean, 0);
            noisyHu[kv] = InsertMeans(noisy, 0);
            sd[kv] = DifferenceSd(noisy, clean, 80, roi);
            Log($"  {F(kv, "F0")} kV: reference {Describe(reference[kv])}; realistic noise-free {Describe(realistic[kv])}; realistic noisy {Describe(noisyHu[kv])}");
            Log($"    noise SD module 3 centre 400 mm² {F(sd[kv], "F2")} HU (pixel SD of the image {F(Roi(noisy, 80, 0, 0, roi).Sd, "F2")}, of the noise-free image {F(Roi(clean, 80, 0, 0, roi).Sd, "F2")}); module 1 centre r 20 mm pixel SD {F(Roi(noisy, 0, 0, 0, 20).Sd, "F2")} HU");
        }
        foreach (string name in new[] { "bone", "acrylic" })
        {
            double span = Math.Abs(reference[80][name] - reference[140][name]), tol = 0.03 * span;
            foreach (double kv in new[] { 80.0, 100.0, 140.0 })
            {
                double exp = reference[kv][name] - reference[120][name], sim = realistic[kv][name] - realistic[120][name], noisy = noisyHu[kv][name] - noisyHu[120][name];
                bool ok = Math.Abs(sim - exp) <= tol;
                Log($"  {name} HU({F(kv, "F0")}) - HU(120): realistic {F(sim, "+0.0;-0.0")} (noisy {F(noisy, "+0.0;-0.0")}), reference {F(exp, "+0.0;-0.0")} (tol ±{F(tol, "F1")} = 3 % of the reference 80-140 kV change) {(ok ? "PASS" : "FAIL")}");
                if (!ok) failures.Add($"{name} {F(kv, "F0")} kV change {F(sim)} vs reference {F(exp)}");
            }
        }
        foreach ((string name, double target) in new[] { ("polyethylene", -37.8), ("acrylic", -25.5) })
            foreach ((string run, var h) in new[] { ("reference", reference), ("realistic", realistic) })
            {
                double d = h[80][name] - h[140][name];
                bool ok = Math.Abs(d - target) <= 5.0;
                Log($"  {name} HU(80) - HU(140) {run}: {F(d)} HU vs the user's {F(target)} ± 5 {(ok ? "PASS" : "FAIL")}");
                if (!ok) failures.Add($"{name} 80-140 kV change ({run}) {F(d)} vs {F(target)}");
            }
        foreach ((double kv, double target) in new[] { (80.0, 9.4 / 4.6), (100.0, 6.4 / 4.6), (140.0, 4.1 / 4.6) })
        {
            double ratio = sd[kv] / sd[120];
            bool ok = Math.Abs(ratio / target - 1) <= 0.2;
            Log($"  SD({F(kv, "F0")})/SD(120) = {F(ratio, "F3")} vs the user's {F(target, "F3")} ({F(100 * (ratio / target - 1), "+0;-0")} %, tol ±20 %) {(ok ? "PASS" : "FAIL")}");
            if (!ok) failures.Add($"SD ratio at {kv} kV {F(ratio, "F3")}");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Low_contrast_rod_contrast_is_6_hu_on_noise_free_data_at_80_120_and_140_kV()
    {
        var failures = new List<string>();
        (double rx, double ry) = Centre("m2/rod-25mm");
        (double bx, double by) = Background();
        double r = Math.Sqrt(100.0 / Math.PI);
        foreach (double kv in new[] { 80.0, 120.0, 140.0 })
        {
            CtImageVolume v = Run(Request(kv, kv == 120 ? PresetSlices : [0.0, 40.0], ReferenceRecipe));
            double rod = Roi(v, 40, rx, ry, r).Mean, bg = Roi(v, 40, bx, by, r).Mean;
            bool ok = Math.Abs(rod - bg - 6.0) <= 0.5;
            Log($"  rod contrast {F(kv, "F0")} kV (noise-free, 100 mm² ROIs): rod {F(rod, "F2")}, background {F(bg, "F2")}, contrast {F(rod - bg, "F2")} HU (6 ± 0.5) {(ok ? "PASS" : "FAIL")}");
            if (!ok) failures.Add($"rod contrast {F(rod - bg, "F2")} HU at {kv} kV");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>The CNR background ROI: on the rod ring, half-way (in angle) between the 25 mm rod and the 2 mm cluster.</summary>
    private static (double X, double Y) Background()
    {
        (double rx, double ry) = Centre("m2/rod-25mm");
        var small = Acr.AllRegions.Where(x => x.Id.StartsWith("m2/rod-2mm-", StringComparison.Ordinal)).Select(x => Centre(x.Id)).ToList();
        double a = Math.Atan2(ry, rx), b = Math.Atan2(small.Average(p => p.Y), small.Average(p => p.X));
        double d = Math.IEEERemainder(b - a, 2 * Math.PI), mid = a + d / 2, radius = Math.Sqrt(rx * rx + ry * ry);
        return (radius * Math.Cos(mid), radius * Math.Sin(mid));
    }

    [Fact(Explicit = true)]
    public void Adult_abdomen_preset_passes_the_acr_checks_a_good_scanner_passes()
    {
        var failures = new List<string>();
        CtImageVolume standard = Run(Request(120, PresetSlices, SimulationRecipe.Realistic));
        CtImageVolume bone = Run(Request(120, PresetSlices, SimulationRecipe.Realistic, kernel: FbpKernel.Bone));
        // CNR: 25 mm rod vs adjacent background, 100 mm² ROIs, SD of the background ROI (ACR 2017)
        (double rx, double ry) = Centre("m2/rod-25mm");
        (double bx, double by) = Background();
        double r = Math.Sqrt(100.0 / Math.PI);
        var rod = Roi(standard, 40, rx, ry, r);
        var bg = Roi(standard, 40, bx, by, r);
        double cnr = (rod.Mean - bg.Mean) / bg.Sd;
        Log($"== Adult Abdomen preset (120 kV, 200 mAs, 5 mm, Standard, DFOV 210 mm) ==");
        Log($"  CNR: rod {F(rod.Mean, "F2")}, background {F(bg.Mean, "F2")} ± {F(bg.Sd, "F2")} HU -> CNR {F(cnr, "F2")} (>= 1.0) {(cnr >= 1.0 ? "PASS" : "FAIL")}");
        if (cnr < 1.0) failures.Add($"CNR {F(cnr, "F2")}");
        // limiting resolution from the module-4 bars (Rose-type: bar–gap amplitude ≥ 3 × the module-3 pixel noise SD, not aliased)
        foreach ((string name, CtImageVolume v, double need) in new[] { ("Standard", standard, 6.0), ("Bone", bone, 8.0) })
        {
            double noise = Roi(v, 80, 0, 0, Math.Sqrt(400.0 / Math.PI)).Sd;
            List<BarVisibility> bars = Bars(v, 119, noise);
            double limit = Limiting(bars);
            Log($"  bars {name} (noise SD {F(noise, "F1")} HU, visible at bar-gap >= {F(RoseFactor * noise, "F1")} HU and not aliased): "
                + string.Join(", ", bars.Select(b => $"{F(b.LpPerCm, "F0")}: {F(b.AmplitudeHu, "F0")} HU @ {F(b.MeasuredLpPerCm, "F2")}{(b.Visible ? "" : b.Aliased ? " aliased" : " low")}"))
                + $" -> limiting {F(limit, "F0")} lp/cm (>= {F(need, "F0")}) {(limit >= need ? "PASS" : "FAIL")}");
            if (limit < need) failures.Add($"{name} limiting resolution {limit} lp/cm");
        }
        // BBs: peak within 2 mm of each BB vs a 6 mm ROI 8 mm further in; visible at ≥ 5 SD
        foreach (string h in new[] { "12", "3", "6", "9" })
        {
            (double x, double y) = Centre($"m1/bb-{h}");
            double len = Math.Sqrt(x * x + y * y), ix = x * (1 - 8 / len), iy = y * (1 - 8 / len);
            double peak = Enumerable.Range(-10, 21).SelectMany(i => Enumerable.Range(-10, 21).Select(j => Sample(standard, 0, x + 0.2 * i, y + 0.2 * j)))
                .Where(double.IsFinite).Max();
            var local = Roi(standard, 0, ix, iy, 3);
            bool visible = peak - local.Mean >= 5 * local.Sd;
            Log($"  BB {h} h: peak {F(peak, "F0")} HU vs local {F(local.Mean, "F1")} ± {F(local.Sd, "F1")} -> {(visible ? "visible PASS" : "not visible FAIL")}");
            if (!visible) failures.Add($"BB {h} not visible");
        }
        // slice width: dense slice-profile sampling on a noise-free, scatter-free run at the preset's kV, kernel and 5 mm
        SimulationRecipe dense = SimulationRecipe.Realistic with
        {
            Scatter = ScatterModel.Off, QuantumNoise = false, DetectorSubRays = 1, FocalSpotSubRays = 1, UseSpectralQuadrature = true, SliceProfileSamples = 50,
        };
        CtImageVolume thick = Run(Request(120, [0.0], dense));
        foreach (string ramp in new[] { "ramp-top", "ramp-bottom" })
        {
            (double width, int count) = SliceWidth(thick, 0, ramp);
            bool ok = Math.Abs(width - PresetSliceMm) <= 1.5;
            Log($"  slice width {ramp}: {count} wires at >= 50 % -> {F(width, "F1")} mm (nominal 5 ± 1.5) {(ok ? "PASS" : "FAIL")}");
            if (!ok) failures.Add($"slice width {ramp} {F(width)} mm");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// The reference job (plan §2.8, 1.2 budget 2–6 min) on this PC's CPU, cold (an empty kernel table folder: the "calibrate scatter
    /// correction" stage generates every table, as on a new install) and warm (the tables kept from the cold run; a fresh stage
    /// cache both times); both must finish within 6 minutes.
    /// </summary>
    [Fact(Explicit = true)]
    public void Reference_job_time_cold_and_warm_is_within_the_budget()
    {
        const double BudgetS = 6 * 60;
        string folder = Path.Combine(Path.GetTempPath(), "olympus-reference-job-kernels-" + Guid.NewGuid().ToString("N"));
        try
        {
            var tables = new DirectoryScatterKernelCache(folder);
            double cold = ReferenceJob("cold", tables), warm = ReferenceJob("warm", tables);
            Assert.True(cold <= BudgetS && warm <= BudgetS, $"reference job {F(cold, "F0")} s cold, {F(warm, "F0")} s warm (budget {BudgetS} s)");
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    private static double ReferenceJob(string label, IScatterKernelCache tables)
    {
        // four axial rotations of 40 mm (one per module), 5 mm slices: 32 slices from -17.5 to 137.5 mm, on a fresh stage cache
        double[] slices = Enumerable.Range(0, 32).Select(i => -17.5 + 5.0 * i).ToArray();
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0) { ScatterKernels = tables }),
            new InMemoryStageCache());
        var stages = new Dictionary<string, double>();
        var sw = Stopwatch.StartNew();
        string current = "";
        double last = 0;
        var progress = new CtTestHelpers.SyncProgress<PipelineProgress>(p =>
        {
            if (p.Stage == current) return;
            if (current.Length > 0) stages[current] = stages.GetValueOrDefault(current) + sw.Elapsed.TotalSeconds - last;
            current = p.Stage;
            last = sw.Elapsed.TotalSeconds;
        });
        CtAcquisitionResult r = pipeline.Run(Request(120, slices, SimulationRecipe.Realistic), progress, TestContext.Current.CancellationToken);
        double total = sw.Elapsed.TotalSeconds;
        stages[current] = stages.GetValueOrDefault(current) + total - last;
        Log($"== Reference job, {label} (ACR, 4 rotations x 40 mm, 32 x 5 mm slices, 512², 1000 views, Realistic, CPU {Environment.ProcessorCount} threads): {F(total, "F0")} s ({F(total / 60, "F1")} min; budget 2-6 min) ==");
        Log("  stages: " + string.Join(", ", stages.Select(p => $"{p.Key} {F(p.Value, "F0")} s")));
        Log($"  scatter: {string.Join("; ", r.Fingerprint.Scatter!.Rotations.Select(x => $"z {F(x.CentreZMm)} {x.HistoriesPerView.Sum():N0} histories"))}");
        return total;
    }
}
