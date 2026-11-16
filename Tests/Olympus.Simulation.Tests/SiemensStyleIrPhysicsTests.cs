using System.Globalization;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9b (explicit, physics tier): the iterative engine with its I-kernel on the generic unit (Realistic views and sub-rays) with
/// Br40 calibrated to it. Phantom: a 200 mm water cylinder (closed-form chords) with a 0.1 mm wire at the isocentre (the calibrator's
/// continuous-aperture wire sinogram), 120 kV; the noise map from 200 mAs nominal counts at 5 mm. With no prior (W = 1, β = 0):
/// the wire MTF's ρ50 and ρ10 (the wire <see cref="KernelCalibrator.WireOffsetMm"/> off the axis) equal FBP's with the window the engine
/// runs (Br40, or on 1.2 mm pixels, where ρ50 × pixel is 0.43, Br40 limited to the pixel Nyquist frequency) on the same grid within 2 % at pixel sizes 0.5, 0.8 and 1.2 mm (noise-free
/// sinogram), and the noise SD (noisy minus noise-free image, two seeds, a 60 mm central ROI) is within 2 % of FBP's. At S1 and S5 the
/// projector, backprojector and prior are called the same number of times. Every number goes to the test output and to
/// %TEMP%/olympus-siemens-ir-report.txt.
/// </summary>
public class SiemensStyleIrPhysicsTests
{
    private const double Tolerance = 0.02;
    private const double Kv = 120, MAs = 200, SliceMm = 5;
    private const double CylinderRadiusMm = 100;
    private const double GridFieldMm = 256; // covers the 200 mm cylinder: the projector needs the whole object
    private const double WireRoiRadiusMm = 10;
    private const double NoiseRoiRadiusMm = 60;
    private const ulong FirstSeed = 5910;
    private const int NoiseSeeds = 2;
    private static readonly double[] PixelSizesMm = [0.5, 0.8, 1.2];
    private static readonly string ReportPath = Path.Combine(Path.GetTempPath(), "olympus-siemens-ir-report.txt");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Setup(FanBeamGeometry Geometry, KernelCalibration Br40, Sinogram Mean, Sinogram FanVariance, DetectorQuanta Quanta, NoiseSettings Noise);

    private static readonly Lazy<Setup> Shared = new(Build);

    private static Setup Build()
    {
        SimulationRecipe recipe = SimulationRecipe.Realistic;
        FanBeamGeometry g = UnitGeometry(recipe.Views);
        var system = SystemMtf.For(g, recipe.DetectorSubRays, recipe.FocalSpotSubRays);
        KernelCalibration br40 = KernelCalibrator.Calibrate(SiemensStyleKernel.Parse("Br40"), system);
        double muWater = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Kv)) / FbpKernel.MmPerCm;
        Sinogram mean = FanSinogram(g, new Disc(0, 0, CylinderRadiusMm, muWater));
        Sinogram wire = KernelCalibrator.WireSinogram(system);
        for (int i = 0; i < mean.Values.Length; i++) mean.Values[i] += wire.Values[i];
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(Unit, Kv), g, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        var noise = new NoiseSettings(MAs, SliceMm, FirstSeed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);
        return new Setup(g, br40, mean, NoiseVarianceMap.FanVariance(mean, quanta, noise), quanta, noise);
    }

    private static ReconstructionGrid GridFor(double pixelMm)
    {
        int m = (int)Math.Ceiling(GridFieldMm / pixelMm / 2.0) * 2;
        return new ReconstructionGrid(m, pixelMm);
    }

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(ReportPath, line + Environment.NewLine);
    }

    private static string F(double v, string format = "0.000") => v.ToString(format, CultureInfo.InvariantCulture);

    private static SiemensStyleIrSettings NoPrior => new(Kappa: 0.0);

    private static MtfCurve WireMtf(float[] image, ReconstructionGrid grid)
    {
        double centre = (grid.Matrix - 1) / 2.0; // the wire sits KernelCalibrator.WireOffsetMm off the axis along +x (columns run along +x)
        return Mtf.Wire(image, grid.Matrix, grid.PixelSpacingMm, centre + KernelCalibrator.WireOffsetMm / grid.PixelSpacingMm, centre, WireRoiRadiusMm,
            KernelCalibrator.WireDiameterMm);
    }

    [Fact(Explicit = true)]
    public void No_prior_wire_mtf_equals_fbp_with_kernel_a_at_three_pixel_sizes()
    {
        Setup s = Shared.Value;
        Report($"5.9b MTF, Br40 ({KernelCalibrator.Describe(s.Br40)}), beta = 0 vs FBP: pixel, matrix, Ni, FBP rho50/rho10, IR rho50/rho10, ratios, largest q");
        var failures = new List<string>();
        foreach (double px in PixelSizesMm)
        {
            ReconstructionGrid grid = GridFor(px);
            IKernelWindow ran = SiemensStyleIr.EngineKernel(s.Br40, px); // Br40 itself, or limited to the pixel Nyquist frequency (1.2 mm: rho50 x pixel 0.43 > 0.3)
            MtfCurve fbpA = WireMtf(Fbp.ReconstructMu(s.Mean, s.Geometry, s.Br40, grid, cancellationToken: Ct), grid);
            MtfCurve fbp = WireMtf(PixelDrivenBackprojection.Backproject(RampFilter.Apply(FanToParallelRebinning.Rebin(s.Mean, s.Geometry, 0, Ct), ran, 0, Ct), grid, 0, null, Ct), grid);
            MtfCurve ir = WireMtf(SiemensStyleIr.ReconstructMu(s.Mean, s.Geometry, s.FanVariance, grid, s.Br40, NoPrior, cancellationToken: Ct), grid);
            double f50 = fbp.FrequencyAt(0.5), f10 = fbp.FrequencyAt(0.1), i50 = ir.FrequencyAt(0.5), i10 = ir.FrequencyAt(0.1);
            IrLoopPlan plan = SiemensStyleIr.Plan(s.Br40, grid, NoPrior);
            double q = IterativeKernel.For(ran, px, FanToParallelRebinning.Taps(s.Geometry).BinSpacingMm, plan.RawLoops).LargestQ;
            Report($"{F(px, "0.0")} mm  {grid.Matrix}  Ni {plan.ImageLoops}  FBP {F(f50)}/{F(f10)}  IR {F(i50)}/{F(i10)}  ratio {F(i50 / f50, "0.0000")}/{F(i10 / f10, "0.0000")}  q {F(q)}"
                + (ReferenceEquals(ran, s.Br40) ? "" : $"  (limited window; FBP with Br40 itself {F(fbpA.FrequencyAt(0.5))}/{F(fbpA.FrequencyAt(0.1))})"));
            if (!(Math.Abs(i50 / f50 - 1.0) <= Tolerance)) failures.Add($"{px} mm rho50");
            if (!(Math.Abs(i10 / f10 - 1.0) <= Tolerance)) failures.Add($"{px} mm rho10");
        }
        Assert.True(failures.Count == 0, "outside 2 %: " + string.Join(", ", failures));
    }

    [Fact(Explicit = true)]
    public void No_prior_noise_sd_equals_fbp_with_kernel_a_at_three_pixel_sizes()
    {
        Setup s = Shared.Value;
        Report($"5.9b noise, Br40, {MAs} mAs {SliceMm} mm, beta = 0 vs FBP (noisy minus noise-free, {NoiseSeeds} seeds, r < {NoiseRoiRadiusMm} mm): pixel, FBP SD HU, IR SD HU, ratio");
        double huPerMu = 1000.0 / (CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(Kv)) / FbpKernel.MmPerCm);
        Sinogram[] noisy = Enumerable.Range(0, NoiseSeeds)
            .Select(k => QuantumNoise.Apply(s.Mean, s.Quanta, s.Noise with { Seed = FirstSeed + (ulong)k }, 0, Ct)).ToArray();
        var failures = new List<string>();
        foreach (double px in PixelSizesMm)
        {
            ReconstructionGrid grid = GridFor(px);
            int[] roi = Roi(grid, NoiseRoiRadiusMm);
            IKernelWindow ran = SiemensStyleIr.EngineKernel(s.Br40, px); // FBP with the window the engine runs is its beta = 0 reference
            float[] FbpWith(Sinogram fan) => PixelDrivenBackprojection.Backproject(RampFilter.Apply(FanToParallelRebinning.Rebin(fan, s.Geometry, 0, Ct), ran, 0, Ct), grid, 0, null, Ct);
            float[] fbp0 = FbpWith(s.Mean);
            ParallelSinogram mean = FanToParallelRebinning.Rebin(s.Mean, s.Geometry, 0, Ct);
            float[] variance = SiemensStyleIr.NoiseVariance(s.FanVariance, s.Geometry, ran, grid, 0, Ct);
            float[] ir0 = SiemensStyleIr.ReconstructMu(mean, variance, grid, s.Br40, NoPrior, cancellationToken: Ct);
            double fbpSum = 0, irSum = 0;
            int n = 0;
            foreach (Sinogram sino in noisy)
            {
                float[] fbp = FbpWith(sino);
                float[] ir = SiemensStyleIr.ReconstructMu(FanToParallelRebinning.Rebin(sino, s.Geometry, 0, Ct), variance, grid, s.Br40, NoPrior, cancellationToken: Ct);
                foreach (int p in roi)
                {
                    double a = fbp[p] - fbp0[p], b = ir[p] - ir0[p];
                    fbpSum += a * a;
                    irSum += b * b;
                    n++;
                }
            }
            double fbpSd = Math.Sqrt(fbpSum / n) * huPerMu, irSd = Math.Sqrt(irSum / n) * huPerMu;
            Report($"{F(px, "0.0")} mm  FBP {F(fbpSd)}  IR {F(irSd)}  ratio {F(irSd / fbpSd, "0.0000")}");
            if (!(Math.Abs(irSd / fbpSd - 1.0) <= Tolerance)) failures.Add($"{px} mm");
        }
        Assert.True(failures.Count == 0, "outside 2 %: " + string.Join(", ", failures));
    }

    [Fact(Explicit = true)]
    public void Projector_backprojector_and_prior_calls_are_the_same_at_s1_and_s5()
    {
        Setup s = Shared.Value;
        ReconstructionGrid grid = GridFor(0.8);
        ParallelSinogram data = FanToParallelRebinning.Rebin(QuantumNoise.Apply(s.Mean, s.Quanta, s.Noise, 0, Ct), s.Geometry, 0, Ct);
        float[] variance = SiemensStyleIr.NoiseVariance(s.FanVariance, s.Geometry, s.Br40, grid, 0, Ct);
        var counts = new Dictionary<int, CountingIrOperators>();
        foreach (int strength in new[] { 1, 5 })
        {
            CountingIrOperators? counter = null;
            SiemensStyleIr.ReconstructMu(data, variance, grid, s.Br40, new SiemensStyleIrSettings(strength), 0, null, Ct,
                ops => counter = new CountingIrOperators(ops));
            counts[strength] = counter!;
            Report($"5.9b calls at S{strength} (0.8 mm): projector {counter!.Projector}, backprojector {counter.Backprojector}, prior {counter.Prior}");
        }
        IrLoopPlan plan = SiemensStyleIr.Plan(s.Br40, grid, new SiemensStyleIrSettings());
        Assert.Equal((counts[1].Projector, counts[1].Backprojector, counts[1].Prior), (counts[5].Projector, counts[5].Backprojector, counts[5].Prior));
        Assert.Equal((plan.RawLoops, plan.RawLoops + 1, plan.ImageLoops), (counts[5].Projector, counts[5].Backprojector, counts[5].Prior));
    }

    private static int[] Roi(ReconstructionGrid grid, double radiusMm)
    {
        var list = new List<int>();
        for (int row = 0; row < grid.Matrix; row++)
            for (int col = 0; col < grid.Matrix; col++)
            {
                double x = grid.X(col), y = grid.Y(row);
                if (x * x + y * y < radiusMm * radiusMm) list.Add(row * grid.Matrix + col);
            }
        return list.ToArray();
    }
}
