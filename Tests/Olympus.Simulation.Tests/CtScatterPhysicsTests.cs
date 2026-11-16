using System.Diagnostics;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Explicit CT scatter checks on the generic 64-slice unit (120 kV, body bowtie, 64 × 0.625 mm, energy-integrating, no anti-scatter
/// grid): 5.2b kernel vs Monte Carlo SPR on the 200 mm water cylinder (15 %); 5.2 check 4 smoothing bias; 5.3b end-to-end correction
/// (cupping and ACR inserts, after the existing water beam-hardening correction). HU conversion of a low-frequency scatter-map error δs (a bias, which reaches ROI means): δHU = 1000·δs/(t·p_c) (the stopping rule's noise proxy is ramp-weighted instead, see <see cref="ScatterSmoothing"/>).
/// Results to %TEMP%/olympus-ct-scatter-report.txt (appended).
/// </summary>
public class CtScatterPhysicsTests
{
    private const ulong Seed = 515;
    private const int Rows = 64, CoarseRows = 16;
    private const double RowWidthMm = 0.625;
    private static readonly string Report = Path.Combine(Path.GetTempPath(), "olympus-ct-scatter-report.txt");
    private static readonly CtBeam Beam = CtBeam.ForUnit(Unit, 120);
    private static readonly Lazy<ScatterKernelTable> Table = new(() => TableFor("water-200@1"));

    private static void Log(string line) => File.AppendAllLines(Report, [line]);

    /// <summary>The length-aware kernel table of <paramref name="phantom"/> at the default placement (generated once, cached on disk).</summary>
    private static ScatterKernelTable TableFor(string phantom) => KernelScatter.GetOrGenerate(Spec(UnitGeometry(1000), phantom) with { GenerationSeed = Seed },
        new DirectoryScatterKernelCache(Path.Combine(Path.GetTempPath(), "olympus-scatter-kernels")));

    /// <summary>The kernel spec for <paramref name="phantom"/>: its own length along z either side of the field centre (water-200: 100 mm each side).</summary>
    private static ScatterKernelSpec Spec(FanBeamGeometry g, string phantom = "water-200@1")
    {
        (double below, double above) = KernelScatter.ObjectExtent(
            CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(phantom), PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn);
        return new(g, Rows, RowWidthMm, Beam.AtFanAngle, ScatterResponses.EnergyIntegrating, "generic-ct-64@1;120kV;body;energy-integrating")
        {
            ObjectBelowMm = below,
            ObjectAboveMm = above,
        };
    }

    private static TransportGrid Grid(string phantom) =>
        TransportGrid.FromPhantom(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(phantom), PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, 2.0);

    private static CtScatterResult Mc(string phantom, FanBeamGeometry g, CtScatterOptions o, CancellationToken ct) =>
        CtScatterSimulation.Run(Grid(phantom), g, Rows, RowWidthMm, Beam.AtFanAngle, ScatterResponses.EnergyIntegrating, Seed, o, cancellationToken: ct,
            kernelTable: o.RatioSmoothing ? TableFor(phantom) : null);

    /// <summary>Coarse bins whose ray passes between <paramref name="rMin"/> and <paramref name="rMax"/> mm of the isocentre.</summary>
    private static int[] Bins(FanBeamGeometry g, double rMin, double rMax, int n1, int n2, int channelsPerBin = 8)
    {
        var list = new List<int>();
        for (int b = 0; b < n1 * n2; b++)
        {
            int c = b % n1;
            double gamma = (g.ChannelAngleRad(c * channelsPerBin) + g.ChannelAngleRad(c * channelsPerBin + channelsPerBin - 1)) / 2;
            double d = Math.Abs(g.SourceToIsocentreMm * Math.Sin(gamma));
            if (d >= rMin && d <= rMax) list.Add(b);
        }
        return list.ToArray();
    }

    [Fact(Explicit = true)]
    public void Kernel_spr_is_within_15_percent_of_monte_carlo_on_water_200()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        FanBeamGeometry g = UnitGeometry(1000);
        var sw = Stopwatch.StartNew();
        ScatterKernelTable table = Table.Value;
        Log(FormattableString.Invariant($"Kernel table ready in {sw.Elapsed.TotalSeconds:F0} s ({table.WaterEquivalentThicknessMm.Count} thicknesses), amplitudes {string.Join("/", table.Amplitudes.Select(x => x.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)))} fitted on the {string.Join("/", table.AmplitudeSizesMm)} mm cylinders (worst RMS SPR error {table.CalibrationRmsError:P1})"));
        sw.Restart();
        CtScatterResult mc = Mc("water-200@1", g, new CtScatterOptions { SparseViews = 4, MinHistoriesPerView = 2_000_000, MaxHistoriesPerView = 2_000_000, FixedSigmaBins = 1.0 }, ct);
        Log(FormattableString.Invariant($"Water-200 MC: 4 views x {mc.HistoriesPerView[0]:N0} in {sw.Elapsed.TotalSeconds:F0} s"));
        int[] object100 = Bins(g, 0, 80, mc.Bins1, mc.Bins2);
        double maxDev = 0, sumMc = 0, sumK = 0;
        string worst = "";
        for (int v = 0; v < mc.Views; v++)
        {
            double[] t = mc.PrimaryTransmission[v].ToArray();
            double[] sk = KernelScatter.EstimateView(table, t);
            double[] mcSpr = mc.ScatterToPrimary(v);
            foreach (int b in object100)
            {
                double kSpr = sk[b] / t[b], dev = kSpr / mcSpr[b] - 1;
                sumMc += mcSpr[b];
                sumK += kSpr;
                if (Math.Abs(dev) > Math.Abs(maxDev)) { maxDev = dev; worst = FormattableString.Invariant($"view {v} bin ({b % mc.Bins1},{b / mc.Bins1}): kernel {kSpr:F4} vs MC {mcSpr[b]:F4}"); }
            }
        }
        int centre = (mc.Bins2 / 2) * mc.Bins1 + mc.Bins1 / 2;
        double[] k0 = KernelScatter.EstimateView(table, mc.PrimaryTransmission[0].ToArray()), m0 = mc.ScatterToPrimary(0);
        foreach (int row in new[] { 0, mc.Bins2 / 2 })
            Log("  SPR profile row " + row + " (channel bin: kernel/MC): " + string.Join(" ", Enumerable.Range(0, 15).Select(i => mc.Bins1 / 2 - 28 + 4 * i)
                .Select(c => FormattableString.Invariant($"{c}:{k0[row * mc.Bins1 + c] / mc.PrimaryTransmission[0][row * mc.Bins1 + c]:F3}/{m0[row * mc.Bins1 + c]:F3}"))));
        double kc = KernelScatter.EstimateView(table, mc.PrimaryTransmission[0].ToArray())[centre] / mc.PrimaryTransmission[0][centre];
        Log(FormattableString.Invariant($"Kernel vs MC SPR, water-200: centre kernel {kc:F4} vs MC {mc.ScatterToPrimary(0)[centre]:F4}; mean over rays within 80 mm kernel {sumK / (object100.Length * mc.Views):F4} vs MC {sumMc / (object100.Length * mc.Views):F4}; worst {maxDev:+0.0%;-0.0%} ({worst})"));
        Assert.True(Math.Abs(maxDev) <= 0.15, worst);
    }

    [Fact(Explicit = true)]
    public void Smoothing_bias_is_below_quarter_hu_centrally_and_one_hu_at_the_edge()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        FanBeamGeometry g = UnitGeometry(1000);
        var sw = Stopwatch.StartNew();
        CtScatterResult reference = Mc("water-200@1", g, new CtScatterOptions { SparseViews = 1, MinHistoriesPerView = 20_000_000, MaxHistoriesPerView = 20_000_000, FixedSigmaBins = 0.0 }, ct);
        double rate = reference.HistoriesPerView[0] / sw.Elapsed.TotalSeconds;
        // the Realistic recipe's stopping rule on one view standing for its 36 (the proxy's √V)
        CtScatterResult run = Mc("water-200@1", g, SimulationRecipe.Realistic.ScatterOptions with { SparseViews = 1, NoiseAveragingViews = 36 }, ct);
        int n1 = reference.Bins1, n2 = reference.Bins2, centre = (n2 / 2) * n1 + n1 / 2;
        double[] t = reference.PrimaryTransmission[0].ToArray(), sRef = reference.ScatterToBlank[0];
        // asserted at the largest σ the Realistic recipe can use, the history rule's σ at its floor (1.53 bins). The 6 × 10⁵-history run
        // (36 views) is reported: with the ramp-weighted noise proxy its stopping rule needs the cap σ(6e5) = 2 to meet 0.5 HU, whose bias
        // (0.36 HU central) misses the 0.25 HU of plan 5.2; that is why Realistic's floor is 10⁶ (the old proxy chose σ = 0 there)
        double pc = -Math.Log(t[centre]), sigma = ScatterSmoothing.AdaptiveSigmaBins(SimulationRecipe.RealisticMinHistoriesPerView),
            cap = ScatterSmoothing.AdaptiveSigmaBins(600_000);
        // the Realistic recipe smooths the ratio to the kernel estimate of the view (its shape from the same transmission), σ/√A across
        // channels and σ·√A across rows
        double[] shape = CtScatterSimulation.ModelShape(Table.Value, t, n1, n2);
        double aspect = Math.Sqrt(SimulationRecipe.Realistic.ScatterOptions.RowSmoothingAspect);
        double[] Smooth(double s) => SimulationRecipe.Realistic.ScatterOptions.RatioSmoothing
            ? ScatterSmoothing.RatioGaussian(sRef, shape, n1, n2, s / aspect, s * aspect) : ScatterSmoothing.Gaussian(sRef, n1, n2, s / aspect, s * aspect);
        double[] smoothedRef = Smooth(sigma), cappedRef = Smooth(cap);
        double Hu(double ds, int b) => 1000.0 * ds / (t[b] * pc);
        // The bias is what reaches an ROI mean: the central region's mean, and at the edge the worst channel column (rows averaged).
        // The reference's own per-bin noise (it is unsmoothed) would swamp a per-bin maximum, so the per-bin RMS is only reported.
        // the central slice is reconstructed from the two central coarse rows
        bool IsCentralRow(int b) => b / n1 == n2 / 2 - 1 || b / n1 == n2 / 2;
        int[] central = Bins(g, 0, 50, n1, n2).Where(IsCentralRow).ToArray(), edge = Bins(g, 80, 100, n1, n2).Where(IsCentralRow).ToArray();
        int[] allRows = Bins(g, 0, 50, n1, n2);
        double biasAllRows = allRows.Average(b => Hu(smoothedRef[b] - sRef[b], b));
        double biasC = Math.Abs(central.Average(b => Hu(smoothedRef[b] - sRef[b], b)));
        double biasE = edge.GroupBy(b => b % n1).Max(col => Math.Abs(col.Average(b => Hu(smoothedRef[b] - sRef[b], b))));
        double capC = Math.Abs(central.Average(b => Hu(cappedRef[b] - sRef[b], b)));
        double capE = edge.GroupBy(b => b % n1).Max(col => Math.Abs(col.Average(b => Hu(cappedRef[b] - sRef[b], b))));
        double binRms = Math.Sqrt(central.Average(b => Math.Pow(Hu(smoothedRef[b] - sRef[b], b), 2)));
        double runC = central.Average(b => Hu(run.ScatterToBlank[0][b] - sRef[b], b));
        double runAll = allRows.Average(b => Hu(run.ScatterToBlank[0][b] - sRef[b], b));
        int[] edgeAll = Bins(g, 80, 100, n1, n2);
        double biasEAll = edgeAll.GroupBy(b => b % n1).Max(col => Math.Abs(col.Average(b => Hu(smoothedRef[b] - sRef[b], b))));
        double runEAll = edgeAll.GroupBy(b => b % n1).Max(col => Math.Abs(col.Average(b => Hu(run.ScatterToBlank[0][b] - sRef[b], b))));
        double rmsC = Math.Sqrt(central.Average(b => Math.Pow(Hu(run.ScatterToBlank[0][b] - sRef[b], b), 2)));
        Log(FormattableString.Invariant($"Smoothing bias at the history cap sigma(6e5) {cap:F2}: central {capC:F3} HU, edge {capE:F3} HU"));
        Log(FormattableString.Invariant($"Smoothing bias (sigma {sigma:F2} bins, the cap at the Realistic floor; reference {reference.HistoriesPerView[0]:N0} unsmoothed at {rate:N0}/s): central rows, rays within 50 mm: mean {biasC:F3} HU (all 16 rows: {biasAllRows:+0.000;-0.000} HU), rays 80-100 mm worst column {biasE:F3} HU (per-bin RMS incl. reference noise {binRms:F3} HU); a 6e5 smoothed run vs reference: central mean {runC:+0.000;-0.000} HU, per-bin RMS {rmsC:F3} HU per view; proxy at stop {run.ProxyHu[0]:F3} HU, sigma chosen {run.SigmaBins[0]:F2} bins"));
        Log(FormattableString.Invariant($"  all 16 coarse rows: smoothing bias central {biasAllRows:+0.000;-0.000} HU, edge worst column {biasEAll:F3} HU; Realistic run vs dense reference central {runAll:+0.000;-0.000} HU, edge worst column {runEAll:F3} HU ({run.HistoriesPerView[0]:N0} histories, sigma {run.SigmaBins[0]:F2})"));
        var failures = new List<string>();
        foreach ((string what, double value, double limit) in new[]
                 {
                     ("central bias (central rows)", biasC, 0.25), ("edge bias (central rows)", biasE, 1.0), ("central bias (all 16 rows)", Math.Abs(biasAllRows), 0.25),
                     ("edge bias (all 16 rows)", biasEAll, 1.0), ("Realistic run - reference, central (all 16 rows)", Math.Abs(runAll), 0.25),
                     ("Realistic run - reference, edge (all 16 rows)", runEAll, 1.0),
                 })
            if (value >= limit) failures.Add(FormattableString.Invariant($"{what} {value:F3} HU (limit {limit})"));
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact(Explicit = true)]
    public void Kernel_correction_removes_monte_carlo_scatter_cupping()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        FanBeamGeometry g = UnitGeometry(500);
        double[] rowZ = Enumerable.Range(0, CoarseRows).Select(r => (r + 0.5) * Rows / CoarseRows * RowWidthMm - Rows * RowWidthMm / 2).ToArray();
        var grid = ReconstructionGrid.ForFieldOfView(256, Fbp.DefaultFieldOfViewMm);
        var options = new ProjectorOptions { DetectorSubRays = 1, FocalSpotSubRays = 1 };
        ProjectorSpectrum spectrum = ProjectorSpectrum.EnergyIntegrating(Beam);
        // the pipeline order: scatter correction before the log, then the (existing) water beam-hardening correction, then FBP
        var bhc = new WaterBeamHardeningCorrection(spectrum, CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(120)) / 10.0);
        var bone = new BoneBeamHardeningCorrection(spectrum, bhc, BuiltInMaterials.CorticalBone,
            CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.CorticalBone, CtNumberReference.Spectrum(120)) / 10.0);
        var lines = new List<string>();
        var images = new Dictionary<string, float[][]>();
        foreach (string phantom in new[] { "water-200@1", "acr-ct-464@1" })
        {
            var sw = Stopwatch.StartNew();
            Sinogram primary = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(phantom), PhantomPlacement.Default),
                PhantomMaterialLibrary.BuiltIn, g, spectrum, options).Project(rowZ, ct);
            CtScatterResult mc = Mc(phantom, g, new CtScatterOptions { SparseViews = 24 }, ct);
            Sinogram measured = ScatterCorrection.AddScatter(primary, mc.Interpolate(g, CoarseRows));
            // each phantom's own length-aware table, as the pipeline uses (the ACR at z = 0 ends 20 mm below the field centre)
            Sinogram corrected = ScatterCorrection.Apply(measured, TableFor(phantom), cancellationToken: ct);
            // the pipeline's two-pass bone correction after the water one (calibrated by the water cylinder's image of the same case):
            // without it the bone mimic reads about 819 HU in every case (water-only beam hardening, not scatter), below its ACR range
            float[] Recon(Sinogram s, int k)
            {
                Sinogram w = bhc.Apply(CentralRow(s), ct);
                float[] mu = Fbp.ReconstructMu(w, g, FbpKernel.Standard, grid, cancellationToken: ct);
                if (!images.TryGetValue("water-200@1", out float[][]? water)) return mu;
                Sinogram? b = bone.Apply(w, mu, grid, g, HuCalibration.Measure(water[k], grid), ct);
                return b is null ? mu : Fbp.ReconstructMu(b, g, FbpKernel.Standard, grid, cancellationToken: ct);
            }
            images[phantom] = [Recon(primary, 0), Recon(measured, 1), Recon(corrected, 2)];
            lines.Add(FormattableString.Invariant($"{phantom}: MC {mc.HistoriesPerView.Sum():N0} histories over 24 views (max sigma {mc.MaxSigmaBins:F2} bins, proxy max {mc.ProxyHu.Max():F3} HU), centre SPR {mc.ScatterToPrimary(0)[(mc.Bins2 / 2) * mc.Bins1 + mc.Bins1 / 2]:F3}; total {sw.Elapsed.TotalSeconds:F0} s"));
        }
        string[] names = ["primary only", "MC scatter, uncorrected", "MC scatter, kernel-corrected"];
        var cup = new double[3];
        var failures = new List<string>();
        (string Name, string Material, double X, double Y, double Lo, double Hi)[] inserts =
        [
            ("polyethylene", "ldpe", -44.3, -44.3, -107, -84), ("bone", "acr-bone-mimic", 44.3, -44.3, 850, 970), ("acrylic", "pmma", -44.3, 44.3, 110, 135),
            ("air", "air-dry", 44.3, 44.3, -1005, -970), ("water", "solid-water-ct", -62.649661, 0.0, -7, 7),
        ];
        double ToHu(int k, (string Name, string Material, double X, double Y, double Lo, double Hi) i) =>
            HuCalibration.Measure(images["water-200@1"][k], grid).ToHu(RoiMean(images["acr-ct-464@1"][k], grid, i.X, i.Y, 6.0));
        for (int k = 0; k < 3; k++)
        {
            HuCalibration cal = HuCalibration.Measure(images["water-200@1"][k], grid);
            cup[k] = cal.ToHu(RoiMean(images["water-200@1"][k], grid, 0, 0, 20)) - cal.ToHu(RingMean(images["water-200@1"][k], grid, 80, 90));
            string ins = string.Join(", ", inserts.Select(i => FormattableString.Invariant($"{i.Name} {cal.ToHu(RoiMean(images["acr-ct-464@1"][k], grid, i.X, i.Y, 6.0)):F1}")));
            lines.Add(FormattableString.Invariant($"{names[k]}: cupping (centre r<20 minus ring 80-90 mm) {cup[k]:F2} HU; ACR {ins}"));
            string range = string.Join(", ", inserts.Where(i => ToHu(k, i) < i.Lo || ToHu(k, i) > i.Hi).Select(i => i.Name));
            lines.Add("  outside the ACR range: " + (range.Length == 0 ? "none" : range));
        }
        // with the bone correction every corrected insert, bone included, must be inside its ACR 2017 range and within 10 HU of the
        // primary-only value (no grid: the kernel correction alone removes the scatter)
        foreach (var i in inserts)
        {
            if (Math.Abs(ToHu(2, i) - ToHu(0, i)) > 10.0)
                failures.Add(FormattableString.Invariant($"{i.Name} corrected {ToHu(2, i):F1} HU vs primary-only {ToHu(0, i):F1} HU"));
            if (ToHu(2, i) < i.Lo || ToHu(2, i) > i.Hi)
                failures.Add(FormattableString.Invariant($"{i.Name} corrected {ToHu(2, i):F1} HU outside the ACR range [{i.Lo}, {i.Hi}]"));
        }
        lines.Add(FormattableString.Invariant($"Scatter cupping (relative to primary only): uncorrected {cup[1] - cup[0]:F2} HU, corrected {cup[2] - cup[0]:F2} HU"));
        File.AppendAllLines(Report, lines);
        if (Math.Abs(cup[2] - cup[0]) > 5.0) failures.Add(FormattableString.Invariant($"corrected scatter cupping {cup[2] - cup[0]:F2} HU"));
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    private static Sinogram CentralRow(Sinogram s)
    {
        int row = s.RowZMm.Count / 2;
        var one = new Sinogram([s.RowZMm[row]], s.Views, s.Channels);
        Array.Copy(s.Values, s.Index(row, 0, 0), one.Values, 0, (long)s.Views * s.Channels);
        return one;
    }

    private static double RingMean(float[] image, ReconstructionGrid grid, double rMin, double rMax) =>
        HuCalibration.RoiMean(image, grid, rMin, rMax);
}
