using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using Olympus.Simulation.Truth;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9i (explicit, physics tier): the iterative engine's efficiency measures (addendum §2.6) against their gates, each with its
/// saving measured on this PC. (1) The seed and first raw-data loop (SAFIRE-style) or the seed and both raw-data loops (ADMIRE-style's
/// master) computed once and the image loops rerun from a copy per strength: bit-identical to full runs at S1–S5. (2) The noise map on a
/// 4× coarser grid (<see cref="SiemensStyleIr.NoiseVarianceCoarse"/>; ADMIRE-style also once per output slice): the S3 noise ratio
/// within 0.01 of the full map's on the same noise. (3) ADMIRE-style on 1.25 mm sub-slices against 0.625 mm native rows: the S3 noise
/// ratio within 0.02, the edge-band noise next to ACR 464 module 1's bone insert within 3 % (lead's definition: 5.9f's edge metric, the
/// edge-band SD over the central SD, since the absolute noise level is gated by the S3 ratio), and the slice profile's FWHM within 0.1 mm.
/// <c>generic-ct-64@1</c> Realistic geometry, 120 kV quanta, Br40, 5 mm slices. Every number goes to the test output and to
/// %TEMP%/olympus-ir-efficiency-report.txt.
/// </summary>
public partial class IrEfficiencyGatePhysicsTests
{
    private const double Kv = 120, MAs = 200, SliceMm = 5, NativeRowMm = 0.625, FieldMm = 208.0, CylinderRadiusMm = 100.0, RoiRadiusMm = 70.0;
    private const double CoarseGate = 0.01, SubSliceRatioGate = 0.02, EdgeBandGate = 0.03, FwhmGateMm = 0.1;
    private const int Pairs = 2;
    private const ulong FirstSeed = 5_993_001;
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-ir-efficiency-report.txt");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Setup(FanBeamGeometry Geometry, KernelCalibration Br40, DetectorQuanta Quanta, double MuWaterPerMm, Sinogram Cylinder);

    private static readonly Lazy<Setup> Shared = new(() =>
    {
        SimulationRecipe recipe = SimulationRecipe.Realistic;
        FanBeamGeometry g = UnitGeometry(recipe.Views);
        KernelCalibration br40 = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse("Br40"), SystemMtf.For(g, recipe.DetectorSubRays, recipe.FocalSpotSubRays));
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        double mu = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Kv)) / FbpKernel.MmPerCm;
        return new Setup(g, br40, quanta, mu, FanSinogram(g, new Disc(0, 0, CylinderRadiusMm, mu)));
    });

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static NoiseSettings Noise(double sliceMm, ulong seed, double mAs = MAs) => new(mAs, sliceMm, seed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);

    private static ReconstructionGrid GridFor(double fieldMm, double pixelMm) => new((int)Math.Ceiling(fieldMm / pixelMm / 2.0) * 2, pixelMm);

    private static SiemensStyleIrSettings Admire(int strength, double? kappa = null) => new(strength, Kappa: kappa, Profile: IrProfile.AdmireStyle);

    /// <summary><paramref name="rows"/> copies of the one-row <paramref name="one"/> as rows <paramref name="spacingMm"/> apart (z-uniform objects).</summary>
    private static Sinogram Stack(Sinogram one, int rows, double spacingMm)
    {
        var stack = new Sinogram(Enumerable.Range(0, rows).Select(i => (i - (rows - 1) / 2.0) * spacingMm).ToArray(), one.Views, one.Channels);
        for (int k = 0; k < rows; k++) Array.Copy(one.Values, 0, stack.Values, (long)k * one.Values.Length, one.Values.Length);
        return stack;
    }

    /// <summary>
    /// Every <paramref name="perRow"/> rows of <paramref name="stack"/> averaged into one (line integrals: the same noise at a thicker row;
    /// variances: the rows' mean variance), rows <paramref name="perRow"/> × <paramref name="rowMm"/> (the input's spacing) apart.
    /// </summary>
    private static Sinogram Merge(Sinogram stack, int perRow, double rowMm = NativeRowMm)
    {
        int rowLength = stack.Views * stack.Channels, rows = stack.Values.Length / rowLength, merged0 = rows / perRow;
        var merged = new Sinogram(Enumerable.Range(0, merged0).Select(i => (i - (merged0 - 1) / 2.0) * perRow * rowMm).ToArray(), stack.Views, stack.Channels);
        for (int r = 0; r < rows; r++)
            for (int i = 0; i < rowLength; i++) merged.Values[(long)(r / perRow) * rowLength + i] += stack.Values[(long)r * rowLength + i] / perRow;
        return merged;
    }

    /// <summary>RMS of the noise-only images (pairs of <paramref name="images"/>) over the pixels within <paramref name="radiusMm"/> of (x, y) and, when <paramref name="innerMm"/> is given, outside it.</summary>
    private static double NoiseSd(IReadOnlyList<float[]> images, ReconstructionGrid grid, double x, double y, double radiusMm, double innerMm = 0.0)
    {
        double sum = 0.0;
        long n = 0;
        for (int k = 0; k + 1 < images.Count; k += 2)
        {
            float[] d = Nps.NoiseOnly(images[k], images[k + 1]);
            for (int row = 0; row < grid.Matrix; row++)
                for (int col = 0; col < grid.Matrix; col++)
                {
                    double dx = grid.X(col) - x, dy = grid.Y(row) - y, r2 = dx * dx + dy * dy;
                    if (r2 >= radiusMm * radiusMm || r2 < innerMm * innerMm) continue;
                    sum += (double)d[row * grid.Matrix + col] * d[row * grid.Matrix + col];
                    n++;
                }
        }
        return Math.Sqrt(sum / n);
    }

    [Fact(Explicit = true)]
    public void Reusing_the_start_across_strengths_is_bit_identical_to_full_runs()
    {
        Setup s = Shared.Value;
        const double px = 0.8;
        ReconstructionGrid grid = GridFor(FieldMm, px);
        int pixels = grid.Matrix * grid.Matrix, sub = AdmireNoiseProbe.SubSlicesPerSlice(SliceMm);
        int[] strengths = [1, 2, 3, 4, 5];
        var failures = new List<string>();

        Sinogram fan = QuantumNoise.Apply(s.Cylinder, s.Quanta, Noise(SliceMm, FirstSeed), 0, Ct);
        Sinogram fanVariance = NoiseVarianceMap.FanVariance(s.Cylinder, s.Quanta, Noise(SliceMm, 0), 0, Ct);
        ParallelSinogram data = FanToParallelRebinning.Rebin(fan, s.Geometry, 0, Ct);
        float[] variance = SiemensStyleIr.NoiseVariance(fanVariance, s.Geometry, SiemensStyleIr.EngineKernel(s.Br40, px), grid, 0, Ct);
        var clock = Stopwatch.StartNew();
        float[][] full = strengths.Select(st => SiemensStyleIr.ReconstructMu(data, variance, grid, s.Br40, new SiemensStyleIrSettings(st), cancellationToken: Ct)).ToArray();
        double fullSeconds = clock.Elapsed.TotalSeconds;
        clock.Restart();
        IterativeKernel c = SiemensStyleIr.IKernelFor(s.Br40, px, data.BinSpacingMm, SiemensStyleIrSettings.DefaultRawLoops);
        var ops = new JosephIrOperators(data, 0, new ParallelJosephProjector(data, grid, 0, Ct), c, grid, SiemensStyleIr.PriorFor(PriorNeighbourhood.InPlane8, px), 0);
        var start = new double[pixels];
        SiemensStyleIr.StartSlice(ops, start, () => { }, Ct);
        for (int i = 0; i < strengths.Length; i++)
        {
            double[] x = (double[])start.Clone();
            SiemensStyleIr.FinishSlice(ops, SiemensStyleIr.Plan(s.Br40, grid, new SiemensStyleIrSettings(strengths[i])), variance, x, () => { }, Ct);
            int differ = Enumerable.Range(0, pixels).Count(p => (float)x[p] != full[i][p]);
            if (differ != 0) failures.Add($"SAFIRE-style S{strengths[i]}: {differ} pixels differ");
        }
        double reuseSeconds = clock.Elapsed.TotalSeconds;
        Report($"5.9i start reuse, SAFIRE-style Br40 {px} mm, S1-S5: full runs {F(fullSeconds, "0.00")} s, seed and first raw-data loop once {F(reuseSeconds, "0.00")} s "
            + $"(x{F(fullSeconds / reuseSeconds, "0.00")}); bit-identical: {failures.Count == 0}");

        Sinogram thin = QuantumNoise.Apply(Stack(s.Cylinder, sub, SiemensStyleIr.AdmireSubSliceMm), s.Quanta, Noise(SiemensStyleIr.AdmireSubSliceMm, FirstSeed + 1), 0, Ct);
        Sinogram thinVariance = NoiseVarianceMap.FanVariance(Stack(s.Cylinder, sub, SiemensStyleIr.AdmireSubSliceMm), s.Quanta, Noise(SiemensStyleIr.AdmireSubSliceMm, 0), 0, Ct);
        ParallelSinogram stack = FanToParallelRebinning.Rebin(thin, s.Geometry, 0, Ct);
        float[] stackVariance = SiemensStyleIr.NoiseVariance(thinVariance, s.Geometry, SiemensStyleIr.EngineKernel(s.Br40, px), grid, 0, Ct);
        float[] weights = SiemensStyleIr.AdmireRayWeights(stack, FanToParallelRebinning.Rebin(thinVariance, s.Geometry, 0, Ct));
        int before = failures.Count;
        clock.Restart();
        float[][] admireFull = strengths.Select(st => SiemensStyleIr.ReconstructAdmireMu(stack, stackVariance, weights, grid, s.Br40, Admire(st), sub, cancellationToken: Ct)).ToArray();
        fullSeconds = clock.Elapsed.TotalSeconds;
        clock.Restart();
        var admireStart = new AdmireStart(stack, weights, grid, s.Br40, SiemensStyleIrSettings.DefaultRawLoops, 0, Ct);
        double[][] x0 = admireStart.Run(() => { }, Ct), master = admireStart.Master(x0);
        for (int i = 0; i < strengths.Length; i++)
        {
            double[][] x = x0.Select(v => (double[])v.Clone()).ToArray();
            double kappa = SiemensStyleIr.AdmireTableKappa(s.Br40, px, Admire(strengths[i]), sub, IrStrengthTable.BuiltIn);
            SiemensStyleIr.FinishAdmire(x, master, stackVariance, grid, SiemensStyleIr.PlanAdmire(s.Br40, grid, SiemensStyleIrSettings.DefaultRawLoops, null, kappa), 0, () => { }, Ct);
            float[] image = SiemensStyleIr.Combine(x, pixels, sub);
            int differ = Enumerable.Range(0, pixels).Count(p => image[p] != admireFull[i][p]);
            if (differ != 0) failures.Add($"ADMIRE-style S{strengths[i]}: {differ} pixels differ");
        }
        reuseSeconds = clock.Elapsed.TotalSeconds;
        Report($"5.9i start reuse, ADMIRE-style Br40 {px} mm, {sub} sub-slices, S1-S5: full runs {F(fullSeconds, "0.00")} s, seed and both raw-data loops once {F(reuseSeconds, "0.00")} s "
            + $"(x{F(fullSeconds / reuseSeconds, "0.00")}); bit-identical: {failures.Count == before}");
        Assert.True(failures.Count == 0, "reuse is not bit-identical: " + string.Join(", ", failures));
    }

    [Fact(Explicit = true)]
    public void The_coarse_noise_map_keeps_the_s3_noise_ratio_within_0_01()
    {
        Setup s = Shared.Value;
        int sub = AdmireNoiseProbe.SubSlicesPerSlice(SliceMm);
        var failures = new List<string>();
        Sinogram fanVariance = NoiseVarianceMap.FanVariance(s.Cylinder, s.Quanta, Noise(SliceMm, 0), 0, Ct);
        Sinogram thinMean = Stack(s.Cylinder, sub, SiemensStyleIr.AdmireSubSliceMm);
        Sinogram thinVariance = NoiseVarianceMap.FanVariance(thinMean, s.Quanta, Noise(SiemensStyleIr.AdmireSubSliceMm, 0), 0, Ct);
        Sinogram[] thick = Enumerable.Range(0, 2 * Pairs).Select(k => QuantumNoise.Apply(s.Cylinder, s.Quanta, Noise(SliceMm, FirstSeed + 10 + (ulong)k), 0, Ct)).ToArray();
        Sinogram[] thin = Enumerable.Range(0, 2 * Pairs).Select(k => QuantumNoise.Apply(thinMean, s.Quanta, Noise(SiemensStyleIr.AdmireSubSliceMm, FirstSeed + 20 + (ulong)k), 0, Ct)).ToArray();
        Report($"5.9i coarse noise map ({SiemensStyleIr.CoarseNoiseMapFactor}x coarser), Br40 S3, water cylinder {MAs} mAs, {Pairs} noise pairs: profile, pixel, map time full / coarse s, "
            + "largest |coarse/full - 1| in the 70 mm ROI, noise ratio full / coarse, difference");
        foreach (double px in new[] { 0.45, 0.8 })
        {
            ReconstructionGrid grid = GridFor(FieldMm, px);
            IKernelWindow window = SiemensStyleIr.EngineKernel(s.Br40, px);
            var clock = Stopwatch.StartNew();
            float[] fullMap = SiemensStyleIr.NoiseVariance(fanVariance, s.Geometry, window, grid, 0, Ct);
            double fullSeconds = clock.Elapsed.TotalSeconds;
            clock.Restart();
            float[] coarseMap = SiemensStyleIr.NoiseVarianceCoarse(fanVariance, s.Geometry, window, grid, 0, Ct);
            double coarseSeconds = clock.Elapsed.TotalSeconds;
            double worst = MapDifference(fullMap, coarseMap, grid);
            ParallelSinogram[] data = thick.Select(f => FanToParallelRebinning.Rebin(f, s.Geometry, 0, Ct)).ToArray();
            float[][] fbp = data.Select(d => PixelDrivenBackprojection.Backproject(RampFilter.Apply(d, window, 0, Ct), grid, 0, null, Ct)).ToArray();
            double fbpSd = NoiseSd(fbp, grid, 0, 0, RoiRadiusMm);
            double a = NoiseSd(data.Select(d => SiemensStyleIr.ReconstructMu(d, fullMap, grid, s.Br40, new SiemensStyleIrSettings(3), cancellationToken: Ct)).ToArray(), grid, 0, 0, RoiRadiusMm) / fbpSd;
            double b = NoiseSd(data.Select(d => SiemensStyleIr.ReconstructMu(d, coarseMap, grid, s.Br40, new SiemensStyleIrSettings(3), cancellationToken: Ct)).ToArray(), grid, 0, 0, RoiRadiusMm) / fbpSd;
            Report($"  SAFIRE-style {F(px, "0.00")} mm  map {F(fullSeconds, "0.00")} / {F(coarseSeconds, "0.00")} s  map error {F(worst, "0.0000")}  ratio {F(a, "0.0000")} / {F(b, "0.0000")}  {F(b - a, "+0.0000;-0.0000;0.0000")}");
            if (!(Math.Abs(b - a) <= CoarseGate)) failures.Add($"SAFIRE-style {px} mm: {F(b - a, "+0.0000;-0.0000;0.0000")}");
        }
        {
            const double px = 0.8;
            ReconstructionGrid grid = GridFor(FieldMm, px);
            IKernelWindow window = SiemensStyleIr.EngineKernel(s.Br40, px);
            int pixels = grid.Matrix * grid.Matrix;
            var clock = Stopwatch.StartNew();
            float[] fullMap = SiemensStyleIr.NoiseVariance(thinVariance, s.Geometry, window, grid, 0, Ct);
            double fullSeconds = clock.Elapsed.TotalSeconds;
            clock.Restart();
            float[] one = SiemensStyleIr.NoiseVarianceCoarse(Merge(thinVariance, sub, SiemensStyleIr.AdmireSubSliceMm), s.Geometry, window, grid, 0, Ct); // the slice's mean sub-slice variance
            var coarseMap = new float[(long)sub * pixels];
            for (int k = 0; k < sub; k++) Array.Copy(one, 0, coarseMap, (long)k * pixels, pixels);
            double coarseSeconds = clock.Elapsed.TotalSeconds;
            double worst = MapDifference(fullMap, coarseMap, grid);
            ParallelSinogram[] data = thin.Select(f => FanToParallelRebinning.Rebin(f, s.Geometry, 0, Ct)).ToArray();
            float[] weights = SiemensStyleIr.AdmireRayWeights(data[0], FanToParallelRebinning.Rebin(thinVariance, s.Geometry, 0, Ct));
            float[][] fbp = data.Select(d => MeanOfSlices(PixelDrivenBackprojection.Backproject(RampFilter.Apply(d, window, 0, Ct), grid, 0, null, Ct), pixels)).ToArray();
            double fbpSd = NoiseSd(fbp, grid, 0, 0, RoiRadiusMm);
            double a = NoiseSd(data.Select(d => SiemensStyleIr.ReconstructAdmireMu(d, fullMap, weights, grid, s.Br40, Admire(3), sub, cancellationToken: Ct)).ToArray(), grid, 0, 0, RoiRadiusMm) / fbpSd;
            double b = NoiseSd(data.Select(d => SiemensStyleIr.ReconstructAdmireMu(d, coarseMap, weights, grid, s.Br40, Admire(3), sub, cancellationToken: Ct)).ToArray(), grid, 0, 0, RoiRadiusMm) / fbpSd;
            Report($"  ADMIRE-style {F(px, "0.00")} mm, one coarse map per {SliceMm} mm slice for its {sub} sub-slices  map {F(fullSeconds, "0.00")} / {F(coarseSeconds, "0.00")} s  map error {F(worst, "0.0000")}  "
                + $"ratio {F(a, "0.0000")} / {F(b, "0.0000")}  {F(b - a, "+0.0000;-0.0000;0.0000")}");
            if (!(Math.Abs(b - a) <= CoarseGate)) failures.Add($"ADMIRE-style {px} mm: {F(b - a, "+0.0000;-0.0000;0.0000")}");
        }
        Assert.True(failures.Count == 0, "the coarse noise map moves the S3 noise ratio by more than 0.01: " + string.Join(", ", failures));
    }

    private static double MapDifference(float[] full, float[] coarse, ReconstructionGrid grid)
    {
        double worst = 0.0;
        int pixels = grid.Matrix * grid.Matrix;
        for (int p = 0; p < full.Length; p++)
        {
            int q = p % pixels;
            double x = grid.X(q % grid.Matrix), y = grid.Y(q / grid.Matrix);
            if (x * x + y * y < RoiRadiusMm * RoiRadiusMm) worst = Math.Max(worst, Math.Abs(coarse[p] / full[p] - 1.0));
        }
        return worst;
    }

    private static float[] MeanOfSlices(float[] rows, int pixels)
    {
        int slices = rows.Length / pixels;
        var mean = new float[pixels];
        for (int s = 0; s < slices; s++)
            for (int p = 0; p < pixels; p++) mean[p] += rows[(long)s * pixels + p] / slices;
        return mean;
    }
}
