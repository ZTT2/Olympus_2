using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9b: the measured Joseph response, the I-kernel (its loop identity, the formula where nothing aliases, its guards), the loop
/// count rule, the settings, the noise-map floor and water-correction fold, and the engine's independence from the thread count. The
/// β = 0 equality with FBP on the real unit is SiemensStyleIrPhysicsTests.
/// </summary>
public class SiemensStyleIrTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The measured response against the triangle's closed form: the 64-bin midpoint rule and 1° angle steps leave ≲ 1e-4.</summary>
    private const double Tolerance = 1e-3;

    private static double Sinc2(double x) => x == 0.0 ? 1.0 : Math.Pow(Math.Sin(Math.PI * x) / (Math.PI * x), 2);

    /// <summary>A constant window (gain <paramref name="gain"/> at every frequency).</summary>
    private sealed class FlatWindow(double gain) : IKernelWindow
    {
        public double WindowGain(double cyclesPerMm, double nyquistCyclesPerMm) => gain;
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.2)]
    public void Joseph_response_is_the_triangle_transform_along_each_direction_and_on_average(double pixelMm)
    {
        JosephResponse r = JosephResponse.For(pixelMm);
        Assert.Equal(1.0, r.At(0.0), 12);
        foreach (double fp in new[] { 0.1, 0.25, 0.5, 0.75, 1.0, 1.5 })
        {
            double f = fp / pixelMm, average = 0.0;
            for (int j = 0; j < JosephResponse.Views; j++)
            {
                double theta = Math.PI * j / JosephResponse.Views;
                average += Sinc2(fp * Math.Max(Math.Abs(Math.Cos(theta)), Math.Abs(Math.Sin(theta)))) / JosephResponse.Views;
            }
            Assert.Equal(average, r.At(f), Tolerance);
            Assert.Equal(Sinc2(fp), r.At(f, 0.0), Tolerance);
            Assert.Equal(Sinc2(fp), r.At(0.0, -f), Tolerance);
            Assert.Equal(Sinc2(fp / Math.Sqrt(2.0)), r.At(f / Math.Sqrt(2.0), f / Math.Sqrt(2.0)), Tolerance);
        }
        Assert.True(r.At(0.5 / pixelMm) > Sinc2(0.5), "the angle average is wider than the isotropic sinc²");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void Seed_and_raw_loops_reach_q_through_the_loop_transfer(int rawLoops)
    {
        var k = new IterativeKernel(new FlatWindow(0.5), 0.8, 0.29, rawLoops);
        foreach (double q in new[] { 1e-8, 0.05, 0.5, 0.99, 1.0, 1.3, 1.9 })
        {
            double g = k.LoopTransfer(q);
            Assert.Equal(q, 1.0 - Math.Pow(1.0 - g, rawLoops + 1), 12);
            Assert.InRange(g, 0.0, 2.0);
            Assert.Equal(0.5 * g / q, k.FormulaGain(0.5, q), 6);
        }
    }

    [Fact]
    public void Below_the_alias_band_the_i_kernel_is_the_addendum_formula()
    {
        var k = new IterativeKernel(FbpKernel.Standard, 0.5, 0.29, 2);
        double nyquist = k.NyquistCyclesPerMm, limit = IterativeKernel.FormulaBelowFraction * 0.5 / k.PixelSpacingMm;
        for (int i = 0; i <= IterativeKernel.RadialBins; i++)
        {
            double f = nyquist * i / IterativeKernel.RadialBins;
            if (f > limit) break;
            Assert.Equal(k.FormulaWindowGain(f), k.WindowGain(f, nyquist), 12);
        }
        double dc = k.WindowGain(0.0, nyquist); // q = 1 at DC: C·d = 1 up to the cube root of rounding, and the output gain is 1
        Assert.Equal(1.0, 1.0 - Math.Pow(1.0 - dc, k.RawLoops + 1), 12);
        Assert.True(k.LargestLoopTransfer < IterativeKernel.MaxQ);
    }

    [Fact]
    public void The_i_kernel_refuses_q_of_two_odd_loop_counts_and_other_bins()
    {
        Assert.Throws<InvalidOperationException>(() => new IterativeKernel(new FlatWindow(2.5), 0.8, 0.29, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new IterativeKernel(FbpKernel.Standard, 0.8, 0.29, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new IterativeKernel(FbpKernel.Standard, 0.8, 0.29, 0));
        var k = new IterativeKernel(FbpKernel.Standard, 0.8, 0.29, 2);
        Assert.Throws<ArgumentException>(() => k.WindowGain(0.1, 0.5 / 0.3));
    }

    [Theory]
    [InlineData(4.0, 0.8, 2, 8)] // the reference: ρ50 × pixel = 0.32
    [InlineData(4.0, 1.2, 2, 8)]
    [InlineData(3.569, 0.8, 2, 12)] // 8 × (0.32/0.2855)² = 10.05, up to a multiple of Nr
    [InlineData(4.0, 0.5, 2, 22)] // 20.48
    [InlineData(4.0, 0.5, 4, 24)]
    public void Image_loops_follow_the_rule_and_never_the_strength(double rho50, double pixelMm, int rawLoops, int expected) =>
        Assert.Equal(expected, SiemensStyleIr.ImageLoopsFor(rho50, pixelMm, rawLoops));

    [Fact]
    public void Settings_are_validated_and_keyed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SiemensStyleIrSettings(0).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new SiemensStyleIrSettings(6).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new SiemensStyleIrSettings(RawLoops: 3).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new SiemensStyleIrSettings(ImageLoops: 5).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new SiemensStyleIrSettings(Kappa: 2.5).Validate());
        new SiemensStyleIrSettings(Kappa: 0.0).Validate();
        Assert.Throws<ArgumentOutOfRangeException>(() => new SiemensStyleIrSettings(KappaScale: 0.0).Validate());
        Assert.NotEqual(new SiemensStyleIrSettings(1).KeyText(), new SiemensStyleIrSettings(5).KeyText());
        Assert.NotEqual(new SiemensStyleIrSettings().KeyText(), new SiemensStyleIrSettings(Kappa: 0.0).KeyText());
        Assert.NotEqual(new SiemensStyleIrSettings().KeyText(), new SiemensStyleIrSettings(KappaScale: 1.1).KeyText());
        Assert.Contains(IrStrengthTable.BuiltIn.KeyAtVersion, new SiemensStyleIrSettings().KeyText(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_noise_map_floor_lifts_unmeasured_pixels_per_slice_and_refuses_an_empty_slice()
    {
        var two = new float[] { 0f, 4f, 2f, float.NaN, 10f, 20f, 30f, 1e-9f };
        SiemensStyleIr.FloorVariance(two, 4);
        // the medians of the positive values: {2, 4} → 4 and {1e-9, 10, 20, 30} → 20
        float floor1 = (float)(SiemensStyleIr.VarianceFloorFraction * 4f), floor2 = (float)(SiemensStyleIr.VarianceFloorFraction * 20f);
        Assert.Equal([floor1, 4f, 2f, floor1, 10f, 20f, 30f, floor2], two);
        float[] emptySlice = [1f, 1f, 1f, 1f, 0f, 0f, float.NaN, 0f];
        Assert.Throws<ArgumentException>(() => SiemensStyleIr.FloorVariance(emptySlice, 4));
    }

    [Fact]
    public void Folding_the_water_correction_scales_each_ray_by_its_slope_squared()
    {
        ProjectorSpectrum s = SpectralQuadrature.Reduce(DetectorQuanta.DetectedSpectrum(CtBeam.ForUnit(Unit, 120), EnergyIntegratingDetector.GenericGos, null));
        double muRef = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(120)) / 10.0;
        var water = new WaterBeamHardeningCorrection(s, muRef);
        int channels = s.Channels;
        var mean = new Sinogram([0.0], 2, channels);
        var variance = new Sinogram([0.0], 2, channels);
        for (int i = 0; i < mean.Values.Length; i++)
        {
            mean.Values[i] = (float)(0.1 + 6.0 * i / mean.Values.Length);
            variance.Values[i] = 1e-4f;
        }
        Sinogram folded = SiemensStyleIr.FoldWaterCorrection(variance, mean, water);
        const double delta = 0.01;
        for (int i = 0; i < mean.Values.Length; i += 37)
        {
            int c = i % channels;
            double p = mean.Values[i];
            double slope = muRef * (water.WaterLengthMm(c, p + delta) - water.WaterLengthMm(c, p - delta)) / (2.0 * delta);
            Assert.Equal(1e-4 * slope * slope, folded.Values[i], 1e-4 * slope * slope * 0.02);
        }
    }

    [Fact]
    public void The_engine_gives_the_same_image_on_any_thread_count()
    {
        (ParallelSinogram data, ReconstructionGrid grid, KernelCalibration kernel, _) = SiemensStyleIrJobTests.TinyProblem(slices: 1);
        float[] variance = Enumerable.Range(0, grid.Matrix * grid.Matrix).Select(i => 1e-7f * (1 + i % 5)).ToArray();
        var settings = new SiemensStyleIrSettings(SiemensStyleIrSettings.MaxStrength);
        float[] one = SiemensStyleIr.ReconstructMu(data, variance, grid, kernel, settings, 1, null, Ct);
        float[] many = SiemensStyleIr.ReconstructMu(data, variance, grid, kernel, settings, 4, null, Ct);
        Assert.Equal(one, many);
        float[] noPrior = SiemensStyleIr.ReconstructMu(data, variance, grid, kernel, new SiemensStyleIrSettings(Kappa: 0.0), 1, null, Ct);
        Assert.NotEqual(one, noPrior);
    }
}
