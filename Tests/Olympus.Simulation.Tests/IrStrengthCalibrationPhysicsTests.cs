using System.Globalization;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Tools.IrStrengthCal;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9c acceptance (explicit, physics tier): the strength table <c>ir-strength.json</c> on the 200 mm water cylinder of
/// <c>generic-ct-64@1</c> (Realistic views and blur, 120 kV, 5 mm). (1) Held-out grid points: two points per shape group (3.97 lp/cm at
/// 0.6 mm, unlimited; 5.43 lp/cm at 0.8 mm, limited to the pixel Nyquist frequency since the limit moved to ρ50 × pixel 0.3), κ predicted
/// by the fit (unlimited or limited-kernel) of the group's other points, noise ratio within ± 0.02 of every strength's target. (2) End to end through the engine's own
/// table lookup at seeds and an exposure the calibration never used (50 mAs), 0.7 mm pixels and Br48: S1 / S3 / S5 within ± 0.05 of
/// 0.89 / 0.67 / 0.46 in each of three seed sets (S3 also against VA40's 0.57–0.85 band for iterative body kernels, reported). (3) An
/// edited unit (aperture 1.2 mm) with no table: the one-point water check's κ scale gives S3 within 0.67 ± 0.05 at fresh seeds. (4) S5
/// is reached at ≤ 80 % of the κ bound at ρ50 × pixel 0.10, 0.16 and 0.32 (and the table's own S5 κ there lands within ± 0.05). (5) The
/// generator (tools/IrStrengthCal) on a small grid writes byte-identical tables at 1 and 3 threads. Every number goes to the test output
/// and to %TEMP%/olympus-ir-strength-report.txt.
/// </summary>
public class IrStrengthCalibrationPhysicsTests
{
    private const double HeldOutTolerance = 0.02, EndToEndTolerance = 0.05;
    private const double EndToEndMAs = 50.0, EndToEndPixelMm = 0.7;
    private const string EndToEndKernel = "Br48";
    private const ulong EndToEndFirstSeed = 7_100_001, WaterCheckFirstSeed = 7_200_001;
    private const int SeedSets = 3, SeedsPerSet = 2;
    private const double EditedApertureMm = 1.2;
    private const double KappaBoundFraction = 0.8;
    private static readonly double Va40IterativeLow = 0.57, Va40IterativeHigh = 0.85; // VA40 kernel descriptions: body iterative σ over the FBP class
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-ir-strength-report.txt");
    private static readonly Lazy<IrWaterPhantom> Calibration = new(() => IrWaterPhantom.Build(Unit, IrCalibrationSettings.Default));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IrStrengthProfileTable Safire => IrStrengthTable.BuiltIn.Profile(IrProfile.SafireStyle);

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static string List(IEnumerable<double> values, string format = "0.000") => string.Join(" ", values.Select(v => F(v, format)));

    private static KernelCalibration Kernel(string name, SystemMtf system) => KernelCalibrator.Calibrate(SiemensStyleKernel.Parse(name), system, cancellationToken: Ct);

    [Fact(Explicit = true)]
    public void Held_out_grid_points_reach_every_target_within_0_02_with_the_fit_of_the_other_points()
    {
        IrWaterPhantom phantom = Calibration.Value;
        Report("5.9c held-out grid points (fit without the point): group, kernel, pixel, rho50 x pixel, predicted kappa S1-S5, ratio S1-S5");
        var failures = new List<string>();
        double worst = 0.0;
        foreach (IrStrengthGroup g in Safire.Groups)
        {
            double[] grid = Safire.Calibration.GridRho50LpPerCm.ToArray();
            foreach ((int rhoIndex, double px) in new[] { (2, 0.6), (4, 0.8) })
            {
                // A point the engine limits to the pixel Nyquist frequency (ρ50 × pixel above 0.3) is held out of the group's limited-kernel fit instead.
                static bool InLimitedFit(IrStrengthPoint p) => p.Limited && Math.Abs(p.RatioAtZero - 1.0) <= StrengthTableGenerator.MaxIdentityError;
                IrStrengthPoint? held = g.Points.FirstOrDefault(p => p.GridRho50LpPerCm == grid[rhoIndex] && p.PixelMm == px && (p.Excluded is null || InLimitedFit(p)));
                if (held is null) { Report($"  {g.Group}: no fitted point at grid {grid[rhoIndex]} lp/cm, {px} mm"); continue; }
                bool limited = InLimitedFit(held);
                var others = g.Points.Where(p => !ReferenceEquals(p, held) && (limited ? InLimitedFit(p) : p.Excluded is null)).ToList();
                double[] Phi(IrStrengthPoint p) => limited
                    ? IrLimitedFit.Basis(p.PixelMm, p.Rho50TimesPixel, p.AimRho50TimesPixel, g.Shapes.ToList().IndexOf(p.Shape), g.Shapes.Count)
                    : IrStrengthFit.Basis(Safire.FitForm, p.Rho50TimesPixel, p.PixelMm, g.Shapes.ToList().IndexOf(p.Shape), g.Shapes.Count);
                double[] kappa = Enumerable.Range(0, Safire.Targets.Count).Select(s => Math.Exp(IrStrengthFit.Dot(
                    IrStrengthFit.Fit(others.Select(p => (Phi(p), Math.Log(p.Kappa[s] * p.ImageLoops))).ToList()), Phi(held))) / held.ImageLoops).ToArray();
                var probe = new IrNoiseProbe(phantom, Kernel(held.Kernel, phantom.System), px, 0, Ct);
                double[] ratio = kappa.Select(k => probe.Ratio(k, Ct)).ToArray();
                Report($"  {g.Group,-14} {held.Kernel,-5} {F(px, "0.0")} mm  x {F(held.Rho50TimesPixel)}{(limited ? " (limited fit)" : "")}  kappa {List(kappa, "0.0000")}  ratio {List(ratio)}");
                for (int s = 0; s < ratio.Length; s++)
                {
                    double e = Math.Abs(ratio[s] - Safire.Targets[s]);
                    worst = Math.Max(worst, e);
                    if (!(e <= HeldOutTolerance)) failures.Add($"{g.Group} {held.Kernel} {px} mm S{s + 1}: {F(ratio[s])}");
                }
            }
        }
        Report($"  largest |ratio - target| {F(worst, "0.0000")}");
        Assert.True(failures.Count == 0, "outside ± 0.02: " + string.Join(", ", failures));
    }

    [Fact(Explicit = true)]
    public void End_to_end_br48_at_0_7_mm_and_50_mas_meets_s1_s3_s5_within_0_05_in_three_seed_sets()
    {
        IrCalibrationSettings settings = IrCalibrationSettings.Default with { MAs = EndToEndMAs, FirstSeed = EndToEndFirstSeed, Seeds = SeedSets * SeedsPerSet };
        IrWaterPhantom phantom = IrWaterPhantom.Build(Unit, settings, cancellationToken: Ct);
        KernelCalibration br48 = Kernel(EndToEndKernel, phantom.System);
        ReconstructionGrid grid = settings.GridFor(EndToEndPixelMm);
        int[] roi = IrNoiseProbe.RoiPixels(grid, settings.RoiRadiusMm);
        // FBP with the window the engine runs is the ratio's reference (the table's definition): Br48 at 0.7 mm has rho50 x pixel 0.324, so
        // the engine runs it limited to the pixel Nyquist frequency; the ratio against FBP with Br48 itself is reported beside it.
        IKernelWindow ran = SiemensStyleIr.EngineKernel(br48, EndToEndPixelMm);
        float[] variance = SiemensStyleIr.NoiseVariance(phantom.FanVariance, phantom.Geometry, ran, grid, 0, Ct);
        float[] reference = Fbp(phantom.MeanParallel, ran, grid), referenceA = Fbp(phantom.MeanParallel, br48, grid);
        int[] strengths = [1, 3, 5];
        Report($"5.9c end to end: {EndToEndKernel} ({KernelCalibrator.Describe(br48)}{(ReferenceEquals(ran, br48) ? "" : "; run limited to the pixel Nyquist frequency")}), {EndToEndPixelMm} mm, {EndToEndMAs} mAs, seeds from {EndToEndFirstSeed}: "
            + $"set, FBP SD HU, ratio S1 S3 S5 (table {IrStrengthTable.BuiltIn.KeyAtVersion}, kappa {List(strengths.Select(s => new SiemensStyleIrSettings(s).EffectiveKappa(br48, EndToEndPixelMm)), "0.0000")})");
        var failures = new List<string>();
        for (int set = 0; set < SeedSets; set++)
        {
            double fbp = 0.0, fbpA = 0.0;
            var ir = new double[strengths.Length];
            for (int k = set * SeedsPerSet; k < (set + 1) * SeedsPerSet; k++)
            {
                fbp += SumSquares(Fbp(phantom.Noisy[k], ran, grid), reference, roi);
                fbpA += SumSquares(Fbp(phantom.Noisy[k], br48, grid), referenceA, roi);
                for (int i = 0; i < strengths.Length; i++)
                    ir[i] += SumSquares(SiemensStyleIr.ReconstructMu(phantom.Noisy[k], variance, grid, br48, new SiemensStyleIrSettings(strengths[i]), cancellationToken: Ct), reference, roi);
            }
            double[] ratio = ir.Select(v => Math.Sqrt(v / fbp)).ToArray();
            double fbpSd = Math.Sqrt(fbp / (roi.Length * SeedsPerSet)) * phantom.HuPerMu;
            Report($"  set {set + 1}: FBP SD {F(fbpSd, "0.00")} HU  ratio {List(ratio)}  S3 inside VA40 0.57-0.85: {ratio[1] >= Va40IterativeLow && ratio[1] <= Va40IterativeHigh}"
                + $"  (against FBP with {EndToEndKernel} itself: {List(ir.Select(v => Math.Sqrt(v / fbpA)))})");
            for (int i = 0; i < strengths.Length; i++)
                if (!(Math.Abs(ratio[i] - Safire.Targets[strengths[i] - 1]) <= EndToEndTolerance)) failures.Add($"set {set + 1} S{strengths[i]}: {F(ratio[i])}");
        }
        Assert.True(failures.Count == 0, "outside ± 0.05: " + string.Join(", ", failures));
    }

    [Fact(Explicit = true)]
    public void An_edited_unit_without_a_table_gets_s3_within_0_05_after_the_one_point_water_check()
    {
        CtUnitParameters ct = Unit.Ct!;
        SimulatedUnitDefinition edited = Unit with { Ct = ct with { Detector = ct.Detector with { ApertureMm = EditedApertureMm } } };
        IrWaterPhantom check = IrWaterPhantom.Build(edited, IrCalibrationSettings.Default, cancellationToken: Ct);
        Assert.False(IrStrengthCalibration.IsCalibratedFor(IrStrengthTable.BuiltIn, IrProfile.SafireStyle, check.System));
        KernelCalibration br40 = Kernel("Br40", check.System);
        IrWaterCheckResult result = IrStrengthCalibration.WaterCheck(check, br40, EndToEndPixelMm, cancellationToken: Ct);
        Report($"5.9c water check, aperture {EditedApertureMm} mm, Br40, {EndToEndPixelMm} mm: table kappa {F(result.TableKappa, "0.0000")} -> ratio {F(result.RatioAtTable)}; "
            + $"solved kappa {F(result.SolvedKappa, "0.0000")} -> {F(result.RatioAtSolved)}; scale {F(result.Scale, "0.0000")}; {result.Trials} runs");

        IrCalibrationSettings fresh = IrCalibrationSettings.Default with { FirstSeed = WaterCheckFirstSeed, Seeds = SeedsPerSet };
        IrWaterPhantom verify = IrWaterPhantom.Build(edited, fresh, cancellationToken: Ct);
        ReconstructionGrid grid = fresh.GridFor(EndToEndPixelMm);
        int[] roi = IrNoiseProbe.RoiPixels(grid, fresh.RoiRadiusMm);
        float[] variance = SiemensStyleIr.NoiseVariance(verify.FanVariance, verify.Geometry, br40, grid, 0, Ct);
        float[] reference = Fbp(verify.MeanParallel, br40, grid);
        double fbp = 0, scaled = 0, unscaled = 0;
        foreach (ParallelSinogram data in verify.Noisy)
        {
            fbp += SumSquares(Fbp(data, br40, grid), reference, roi);
            scaled += SumSquares(SiemensStyleIr.ReconstructMu(data, variance, grid, br40, new SiemensStyleIrSettings(KappaScale: result.Scale), cancellationToken: Ct), reference, roi);
            unscaled += SumSquares(SiemensStyleIr.ReconstructMu(data, variance, grid, br40, new SiemensStyleIrSettings(), cancellationToken: Ct), reference, roi);
        }
        double withCheck = Math.Sqrt(scaled / fbp), without = Math.Sqrt(unscaled / fbp);
        Report($"  fresh seeds from {WaterCheckFirstSeed}: S3 ratio with the check {F(withCheck)}, with the generic-ct-64 table alone {F(without)}");
        Assert.InRange(withCheck, Safire.Targets[2] - EndToEndTolerance, Safire.Targets[2] + EndToEndTolerance);
    }

    [Theory(Explicit = true)]
    [InlineData("Br32", 0.10)]
    [InlineData("Br40", 0.16)]
    [InlineData("Br40", 0.32)]
    public void S5_is_reached_at_most_80_percent_of_the_kappa_bound(string kernel, double rho50TimesPixel)
    {
        IrWaterPhantom phantom = Calibration.Value;
        KernelCalibration k = Kernel(kernel, phantom.System);
        double px = rho50TimesPixel / (k.AimRho50LpPerCm / FbpKernel.MmPerCm);
        var probe = new IrNoiseProbe(phantom, k, px, 0, Ct);
        IrStrengthSolution solved = IrStrengthCalibration.Solve(probe, Safire.Targets, phantom.Settings.Bisections, Ct);
        double tableKappa = IrStrengthTable.BuiltIn.Kappa(IrProfile.SafireStyle, k, px, 5), tableRatio = probe.Ratio(tableKappa, Ct);
        Report($"5.9c kappa bound: {kernel} at {F(px)} mm (rho50 x pixel {F(rho50TimesPixel, "0.00")}, Ni {probe.ImageLoops}): solved kappa {List(solved.Kappa, "0.0000")} "
            + $"(S5 at {F(100 * solved.Kappa[4] / SiemensStyleIrSettings.MaxKappa, "0.0")} % of the bound), ratio {List(solved.Ratio)}; table S5 kappa {F(tableKappa, "0.0000")} -> ratio {F(tableRatio)}");
        Assert.True(solved.Kappa[4] <= KappaBoundFraction * SiemensStyleIrSettings.MaxKappa, $"S5 needs κ {solved.Kappa[4]}");
        Assert.True(tableKappa <= KappaBoundFraction * SiemensStyleIrSettings.MaxKappa, $"the table's S5 κ is {tableKappa}");
        Assert.InRange(tableRatio, Safire.Targets[4] - EndToEndTolerance, Safire.Targets[4] + EndToEndTolerance);
    }

    /// <summary>A small grid for the generator's own test: a 60 mm cylinder, 360 views, 0.6–1 mm pixels, four regular kernels, analytic kernels.</summary>
    private static readonly IrCalibrationSettings SmallGrid = new(60.0, 120.0, 200.0, 5.0, 360, 1, 1, 1, 2, 20.0, 4.0, 2, 2, [2.9, 3.3, 3.8, 4.3], [0.6, 0.8, 1.0]);

    [Fact(Explicit = true)]
    public void The_generator_writes_byte_identical_tables_at_any_thread_count()
    {
        string dir = Directory.CreateTempSubdirectory("irstrengthcal-").FullName;
        try
        {
            string Generate(int threads, StringWriter log)
            {
                string output = Path.Combine(dir, $"t{threads}.json");
                Olympus.Tools.IrStrengthCal.StrengthTableGenerator.Run(
                    new Olympus.Tools.IrStrengthCal.GeneratorOptions(output, Olympus.Tools.IrStrengthCal.GeneratorOptions.DefaultUnit, threads, SmallGrid, ["regular"], WireCheck: false), log);
                return File.ReadAllText(output);
            }
            var log = new StringWriter();
            string one = Generate(1, log), three = Generate(3, new StringWriter());
            Report("5.9c generator, small grid, 1 thread:" + Environment.NewLine + log);
            Assert.Equal(one, three);
            Assert.Equal(12, IrStrengthTable.Read(one).Profile(IrProfile.SafireStyle).Groups.Single().Points.Count);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static float[] Fbp(ParallelSinogram data, IKernelWindow kernel, ReconstructionGrid grid) =>
        PixelDrivenBackprojection.Backproject(RampFilter.Apply(data, kernel, 0, Ct), grid, 0, null, Ct);

    private static double SumSquares(float[] image, float[] reference, int[] roi)
    {
        double sum = 0.0;
        foreach (int p in roi)
        {
            double d = image[p] - reference[p];
            sum += d * d;
        }
        return sum;
    }
}
