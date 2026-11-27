using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Steps 5.9b (pixel limit, refusal), 5.9e and 5.9e2 (fast tier): the pixel-limited window, the engine's refusal, the ADMIRE-style count
/// weights and low-pass, its settings, and the support grid's growth and crop.
/// </summary>
public class AdmireStyleIrTests
{
    private static readonly Lazy<SystemMtf> System = new(() =>
    {
        SimulationRecipe r = SimulationRecipe.Realistic;
        return SystemMtf.For(UnitGeometry(r.Views), r.DetectorSubRays, r.FocalSpotSubRays);
    });

    private static KernelCalibration Analytic(string name) => KernelCalibrator.Analytic(SiemensStyleKernel.Parse(name), System.Value);

    [Fact]
    public void A_kernel_is_limited_only_above_rho50_times_pixel_0_3_and_its_window_tapers_from_0_75_to_1_of_the_pixel_nyquist_frequency()
    {
        KernelCalibration br40 = Analytic("Br40"), br64 = Analytic("Br64");
        // Both sides of the 0.3 rule: the pixel at which Br40's ρ50 × pixel is 0.3, and 0.1 % either side of it.
        double edge = PixelLimitedKernel.MaxRho50TimesPixel / (br40.AimRho50LpPerCm / FbpKernel.MmPerCm);
        Assert.Same(br40, SiemensStyleIr.EngineKernel(br40, edge * 0.999));
        Assert.IsType<PixelLimitedKernel>(SiemensStyleIr.EngineKernel(br40, edge * 1.001));
        Assert.Same(br40, SiemensStyleIr.EngineKernel(br40, 0.8));
        Assert.Null(SiemensStyleIr.LimitedNote(br40, 0.8));
        var limited = Assert.IsType<PixelLimitedKernel>(SiemensStyleIr.EngineKernel(br64, 0.8));
        double nyquist = 0.5 / 0.8, binNyquist = 1.7;
        // The Hann taper: the kernel's own gain up to 0.75 of the pixel Nyquist frequency, half of it at 0.875, falling in between, 0 at 1.
        double Taper(double fraction) => limited.WindowGain(fraction * nyquist, binNyquist) / br64.WindowGain(fraction * nyquist, binNyquist);
        Assert.Equal(1.0, Taper(0.5), 12);
        Assert.Equal(1.0, Taper(PixelLimitedKernel.TaperStartFraction), 12);
        Assert.Equal(0.5, Taper(0.875), 9);
        Assert.InRange(Taper(0.8), 0.5, 1.0);
        Assert.InRange(Taper(0.95), 0.0, 0.5);
        Assert.True(Taper(0.8) > Taper(0.9) && Taper(0.9) > Taper(0.95));
        Assert.Equal(0.0, limited.WindowGain(nyquist, binNyquist));
        Assert.Equal(0.0, limited.WindowGain(1.2 * nyquist, binNyquist));
        Assert.Equal(br64.WindowGain(0.2, binNyquist), limited.WindowGain(0.2, binNyquist));
        Assert.True(limited.ReachedRho50LpPerCm < nyquist * FbpKernel.MmPerCm);
        Assert.Equal(limited.ReachedRho50LpPerCm, SiemensStyleIr.EngineRho50LpPerCm(br64, 0.8));
        Assert.StartsWith("Br64 limited to MTF50 ", SiemensStyleIr.LimitedNote(br64, 0.8), StringComparison.Ordinal);
        Assert.Contains("0.8 mm pixels", limited.LimitedNote, StringComparison.Ordinal);
        Assert.NotEqual(limited.Key, br64.Key);
        Assert.Equal("FBP with Br40", SiemensStyleIr.NoiseRatioBasis(br40, 0.8)); // what the strength's noise ratio is against (decision E)
        Assert.StartsWith("FBP with Br64 limited to 0.8 mm pixels (MTF50 ", SiemensStyleIr.NoiseRatioBasis(br64, 0.8), StringComparison.Ordinal);
        Assert.Equal(SiemensStyleIr.NoiseRatioBasis(br64, 0.8), SiemensStyleIr.Plan(br64, new ReconstructionGrid(64, 0.8), new SiemensStyleIrSettings(Kappa: 0.1)).NoiseRatioBasis);
    }

    [Fact]
    public void The_prior_knee_is_on_the_gradient_1_5_noise_sds_per_0_45_mm()
    {
        Assert.Equal(EdgePreservingPrior.DefaultHuberDelta, SiemensStyleIr.HuberDeltaFor(0.45), 12);
        Assert.Equal(2 * EdgePreservingPrior.DefaultHuberDelta, SiemensStyleIr.HuberDeltaFor(0.9), 12);
        EdgePreservingPrior prior = SiemensStyleIr.PriorFor(PriorNeighbourhood.Volume26, 0.8);
        Assert.Equal((PriorNeighbourhood.Volume26, SiemensStyleIr.HuberDeltaFor(0.8)), (prior.Neighbourhood, prior.HuberDelta));
    }

    [Fact]
    public void A_kernel_the_loop_cannot_take_is_refused_with_its_name_and_pixel_size()
    {
        var e = new IrKernelRefusedException("Bl69", 0.6, "The I-kernel needs the lattice loop transfer below 2; it reaches 2.100 on 0.6 mm pixels.");
        Assert.Equal(("Bl69", 0.6), (e.Kernel, e.PixelMm));
        Assert.StartsWith("Bl69 cannot be reconstructed iteratively on 0.6 mm pixels: The I-kernel needs", e.Message, StringComparison.Ordinal);
        Assert.EndsWith("Use smaller pixels, a softer kernel or FBP.", e.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<InvalidOperationException>(e);
    }

    [Fact]
    public void Count_weights_are_the_square_root_of_counts_over_the_object_median_clipped_to_0_1_and_1()
    {
        var data = new ParallelSinogram([0.0], 1, 5, 1.0, 0.0);
        var variance = new ParallelSinogram([0.0], 1, 5, 1.0, 0.0);
        float[] p = [0f, 1f, 1f, 1f, 1f], v = [0.001f, 1f, 4f, 400f, 0.25f];
        p.CopyTo(data.Values, 0);
        v.CopyTo(variance.Values, 0);
        float[] w = SiemensStyleIr.AdmireRayWeights(data, variance);
        // Object rays (p > 0.02): variances 0.25, 1, 4, 400; the median (upper middle) is 4.
        Assert.Equal(1f, w[0]);
        Assert.Equal(1f, w[1]);
        Assert.Equal(1f, w[2], 6);
        Assert.Equal(0.1f, w[3], 6);
        Assert.Equal(1f, w[4]);
        Assert.All(w, x => Assert.InRange(x, 0.1f, 1f));
    }

    [Fact]
    public void A_slice_with_no_object_ray_passes_through_with_weight_1_and_the_other_slices_keep_their_own_median()
    {
        // A13-01: slice 1 is all air (a slice beyond the phantom's end); it used to throw and abort the whole run
        var data = new ParallelSinogram([0.0, 5.0], 1, 3, 1.0, 0.0);
        var variance = new ParallelSinogram([0.0, 5.0], 1, 3, 1.0, 0.0);
        float[] p = [1f, 1f, 1f, 0f, 0.01f, 0f], v = [1f, 1f, 4f, 0.001f, 0.002f, 0.001f];
        p.CopyTo(data.Values, 0);
        v.CopyTo(variance.Values, 0);
        float[] w = SiemensStyleIr.AdmireRayWeights(data, variance, 1);
        Assert.Equal([1f, 1f, 0.5f, 1f, 1f, 1f], w);
        Assert.Equal(SiemensStyleIr.AdmireRayWeights(data.Rows(0, 1), variance.Rows(0, 1)), w[..3]);
    }

    [Fact]
    public void The_low_pass_halves_at_1_5_rho10_and_passes_rho10()
    {
        Assert.Equal(0.5, SiemensStyleIr.AdmireLowPassGain(0.9, 6.0), 12);
        Assert.True(SiemensStyleIr.AdmireLowPassGain(0.6, 6.0) > 0.99);
        Assert.True(SiemensStyleIr.AdmireLowPassGain(1.35, 6.0) < 0.01);
    }

    [Fact]
    public void Admire_settings_take_the_lower_kappa_bound_and_their_own_key()
    {
        Assert.Equal(1.6, SiemensStyleIr.AdmireMaxKappa, 12);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SiemensStyleIrSettings(Kappa: 1.7, Profile: IrProfile.AdmireStyle).Validate());
        new SiemensStyleIrSettings(Kappa: 1.7).Validate();
        Assert.StartsWith("admire-style:", new SiemensStyleIrSettings(Profile: IrProfile.AdmireStyle).KeyText(), StringComparison.Ordinal);
        Assert.StartsWith("safire-style:", new SiemensStyleIrSettings().KeyText(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_support_grid_grows_the_field_symmetrically_to_cover_the_object_and_crops_back()
    {
        var data = new ParallelSinogram([0.0], 2, 101, 2.0, 0.0);
        data.Values[data.Index(0, 0, 50 + 40)] = 1f; // a ray 80 mm from the isocentre
        Assert.Equal(80.0, SupportGrid.SupportRadiusMm(data), 9);
        var field = new ReconstructionGrid(100, 1.0);
        ReconstructionGrid support = SupportGrid.For(data, field);
        Assert.Equal(168, support.Matrix); // 2 × (80 + 4) mm, same parity as the field
        Assert.Equal(field.X(0), support.X((support.Matrix - field.Matrix) / 2), 12);
        var big = new ReconstructionGrid(200, 1.0);
        Assert.Same(big, SupportGrid.For(data, big));
        var image = new float[support.Matrix * support.Matrix];
        int off = (support.Matrix - field.Matrix) / 2;
        image[(off + 3) * support.Matrix + off + 7] = 5f;
        float[] cropped = SupportGrid.Crop(image, support, field, 1);
        Assert.Equal(5f, cropped[3 * field.Matrix + 7]);
        Assert.Equal(5f, cropped.Sum());
        Assert.Throws<ArgumentException>(() => SupportGrid.Crop(image, support with { Matrix = 167 }, field, 1));
    }
}
