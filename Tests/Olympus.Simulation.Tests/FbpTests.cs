using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Step 3.4: rebinning, ramp filter, backprojection and geometry of FBP against closed-form (disc) sinograms.</summary>
public class FbpTests
{
    private const double MuWater60 = 0.020; // a water-like attenuation, 1/mm (water is 0.0206/mm at 60 keV)
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Rebinning_matches_the_analytic_parallel_sinogram()
    {
        FanBeamGeometry g = UnitGeometry(720);
        Disc[] discs = [new(0, 0, 100, MuWater60), new(44.3, -44.3, 12.5, MuWater60), new(-60, 20, 8, 2 * MuWater60)];
        ParallelSinogram par = FanToParallelRebinning.Rebin(FanSinogram(g, discs), g, 0, Ct);
        // Quarter-offset unit: direct and complementary rays interleave onto half the channel pitch, over a half turn.
        Assert.Equal(g.SourceToIsocentreMm * g.ChannelPitchRad / 2.0, par.BinSpacingMm, 12);
        Assert.Equal(g.ViewsPerRotation / 2, par.Views);
        double worstSmooth = 0.0, sumSq = 0.0;
        int n = 0;
        for (int j = 0; j < par.Views; j++)
            for (int i = 0; i < par.Bins; i++)
            {
                double theta = par.AngleRad(j), s = par.FirstBinMm + i * par.BinSpacingMm;
                double err = Math.Abs(par[0, j, i] - ParallelValue(theta, s, discs));
                sumSq += err * err;
                n++;
                if (DistanceToEdges(theta, s, discs) > 3.0) worstSmooth = Math.Max(worstSmooth, err);
            }
        double rms = Math.Sqrt(sumSq / n);
        // Away from edges the error is the bilinear interpolation error h²/8·|p''| (≈ 2e-3 at 3 mm from the 100 mm disc's edge).
        Assert.True(worstSmooth < 3e-3, $"worst error away from edges {worstSmooth:E3}");
        // Overall the bins next to disc edges dominate (the chord's slope is unbounded there): measured 3.1e-3 rms on a peak of about 4.
        Assert.True(rms < 4e-3, $"rms error {rms:E3} (peak value about 4)");
    }

    /// <summary>
    /// D185: Keys cubic rebinning against the same closed-form sinogram: away from edges its error is a small fraction of the linear
    /// rebinning's (cubic interpolation's error is fourth order), and it keeps the layout.
    /// </summary>
    [Fact]
    public void Cubic_rebinning_is_closer_to_the_analytic_parallel_sinogram_than_linear()
    {
        FanBeamGeometry g = UnitGeometry(720);
        Disc[] discs = [new(0, 0, 100, MuWater60), new(44.3, -44.3, 12.5, MuWater60), new(-60, 20, 8, 2 * MuWater60)];
        Sinogram fan = FanSinogram(g, discs);
        ParallelSinogram linear = FanToParallelRebinning.Rebin(fan, g, 0, Ct);
        ParallelSinogram cubic = FanToParallelRebinning.Rebin(fan, g, 0, Ct, RebinInterpolation.Cubic);
        Assert.Equal(linear.Bins, cubic.Bins);
        Assert.Equal(linear.Views, cubic.Views);
        Assert.Equal(linear.BinSpacingMm, cubic.BinSpacingMm, 12);
        double worstLinear = 0.0, worstCubic = 0.0;
        for (int j = 0; j < cubic.Views; j++)
            for (int i = 0; i < cubic.Bins; i++)
            {
                double theta = cubic.AngleRad(j), s = cubic.FirstBinMm + i * cubic.BinSpacingMm;
                if (DistanceToEdges(theta, s, discs) <= 3.0) continue;
                double exact = ParallelValue(theta, s, discs);
                worstLinear = Math.Max(worstLinear, Math.Abs(linear[0, j, i] - exact));
                worstCubic = Math.Max(worstCubic, Math.Abs(cubic[0, j, i] - exact));
            }
        Assert.True(worstCubic < worstLinear / 4, $"away from edges: cubic {worstCubic:E3}, linear {worstLinear:E3}");
    }

    /// <summary>D185: the upsampled filter keeps every original filtered sample and the first bin, on bins 4 times finer.</summary>
    [Fact]
    public void Upsampled_filtering_passes_through_the_original_filtered_samples()
    {
        FanBeamGeometry g = UnitGeometry(720);
        Disc[] discs = [new(0, 0, 100, MuWater60), new(44.3, -44.3, 12.5, MuWater60), new(-60, 20, 8, 2 * MuWater60)];
        ParallelSinogram par = FanToParallelRebinning.Rebin(FanSinogram(g, discs), g, 0, Ct);
        ParallelSinogram plain = RampFilter.Apply(par, FbpKernel.Standard, 0, Ct);
        ParallelSinogram fine = RampFilter.Apply(par, FbpKernel.Standard, 0, Ct, upsampling: 4);
        Assert.Equal((plain.Bins - 1) * 4 + 1, fine.Bins);
        Assert.Equal(plain.FirstBinMm, fine.FirstBinMm, 12);
        Assert.Equal(plain.BinSpacingMm / 4, fine.BinSpacingMm, 12);
        double worst = 0.0, peak = plain.Values.Max(v => Math.Abs(v));
        for (int j = 0; j < plain.Views; j += 7)
            for (int i = 0; i < plain.Bins; i++) worst = Math.Max(worst, Math.Abs(plain[0, j, i] - fine[0, j, 4 * i]));
        Assert.True(worst < 1e-4 * peak, $"worst {worst:E3} against a peak of {peak:E3}");
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(0.9)]
    public void Keys_weights_sum_to_one_and_reproduce_a_straight_line(double f)
    {
        double[] w = FanToParallelRebinning.Keys(f);
        Assert.Equal(1.0, w.Sum(), 12);
        Assert.Equal(f, -w[0] + w[2] + 2 * w[3], 12); // samples of x at -1, 0, 1, 2
        if (f == 0.0) Assert.Equal([0.0, 1.0, 0.0, 0.0], w);
    }

    [Fact]
    public void Ramp_filter_has_the_exact_band_limited_response()
    {
        // The DFT of the sampled band-limited kernel follows |f|; at DC it keeps the small positive value of the truncated kernel's sum
        // (about 0.2/(NΔs), less than one frequency step) instead of the 0 of a naive |f|, which would offset the image.
        const int bins = 512;
        const double ds = 0.5;
        double[] h = RampFilter.Response(bins, ds, FbpKernel.RamLak);
        int n = h.Length;
        Assert.Equal(1024, n);
        Assert.True(h[0] > 0.0 && h[0] < 1.0 / (n * ds), $"DC gain {h[0]:E3}");
        for (int k = n / 16; k <= n / 2; k += n / 16)
        {
            double f = k / (n * ds);
            Assert.True(Math.Abs(h[k] - f) < 1e-3 * (0.5 / ds), $"k={k}: {h[k]:E4} vs |f| {f:E4}");
        }
    }

    [Fact]
    public void Windows_have_their_defined_gains()
    {
        Assert.Equal(1.0, FbpKernel.RamLak.WindowGain(0.8, 1.0));
        Assert.Equal(0.5, FbpKernel.Hann.WindowGain(0.5, 1.0), 12);
        Assert.Equal(2.0 / Math.PI, FbpKernel.SheppLogan.WindowGain(1.0, 1.0), 12);
        Assert.Equal(0.5, FbpKernel.Standard.WindowGain(FbpKernel.StandardHalfAmplitudeLpPerCm / 10.0, 1.0), 12);
        Assert.True(FbpKernel.Bone.WindowGain(0.5, 1.0) > FbpKernel.Standard.WindowGain(0.5, 1.0));
        var calibrated = FbpKernel.Standard with { HalfAmplitudeLpPerCm = 3.3, Shape = 2.0 };
        Assert.Equal(0.5, calibrated.WindowGain(0.33, 1.0), 12);
        Assert.Same(FbpKernel.Bone, FbpKernel.ByName("bone"));
    }

    [Fact]
    public void Centred_water_cylinder_reconstructs_to_mu_and_is_flat()
    {
        FanBeamGeometry g = UnitGeometry(1000);
        var grid = ReconstructionGrid.ForFieldOfView(256, Fbp.DefaultFieldOfViewMm);
        float[] img = Fbp.ReconstructMu(FanSinogram(g, new Disc(0, 0, 100, MuWater60)), g, FbpKernel.Standard, grid, cancellationToken: Ct);
        double centre = RoiMean(img, grid, 0, 0, 40);
        Assert.True(Math.Abs(centre / MuWater60 - 1.0) < 0.005, $"central ROI {centre:E5} vs {MuWater60}");
        var means = new List<double> { RoiMean(img, grid, 0, 0, 6) };
        foreach (double r in new[] { 30.0, 60.0, 80.0 })
            for (int k = 0; k < 4; k++)
                means.Add(RoiMean(img, grid, r * Math.Cos(k * Math.PI / 2), r * Math.Sin(k * Math.PI / 2), 6));
        double spreadHu = 1000.0 * (means.Max() - means.Min()) / MuWater60;
        Assert.True(spreadHu <= 1.0, $"ROI means spread {spreadHu:F2} HU");
        double air = RoiMean(img, grid, 0, 115, 4);
        Assert.True(Math.Abs(air) < 0.002 * MuWater60, $"air {air:E3}");
    }

    [Fact]
    public void Off_centre_insert_lands_at_its_scanner_position()
    {
        FanBeamGeometry g = UnitGeometry(720);
        var grid = ReconstructionGrid.ForFieldOfView(256, Fbp.DefaultFieldOfViewMm);
        const double x0 = 30.0, y0 = -50.0;
        float[] img = Fbp.ReconstructMu(FanSinogram(g, new Disc(x0, y0, 5, MuWater60)), g, FbpKernel.Standard, grid, cancellationToken: Ct);
        double sx = 0, sy = 0, sw = 0;
        for (int row = 0; row < grid.Matrix; row++)
            for (int col = 0; col < grid.Matrix; col++)
            {
                double v = img[row * grid.Matrix + col];
                if (v < 0.5 * MuWater60) continue;
                sx += v * grid.X(col);
                sy += v * grid.Y(row);
                sw += v;
            }
        double ex = (sx / sw - x0) / grid.PixelSpacingMm, ey = (sy / sw - y0) / grid.PixelSpacingMm;
        Assert.True(Math.Abs(ex) < 0.5 && Math.Abs(ey) < 0.5, $"centroid off by ({ex:F3}, {ey:F3}) pixels");
    }

    [Fact]
    public void Acr_bone_insert_is_at_plus_x_minus_y_for_head_first_supine()
    {
        // Phantom (44.3, 44.3) is the bone insert; HFS maps it to scanner (44.3, −44.3): display right and up (row index low).
        FanBeamGeometry g = UnitGeometry(300);
        var phantom = CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default);
        var proj = new AnalyticProjector(phantom, PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(70, g.Channels),
            new ProjectorOptions { DetectorSubRays = 1, FocalSpotSubRays = 1 });
        var grid = ReconstructionGrid.ForFieldOfView(128, Fbp.DefaultFieldOfViewMm);
        float[] img = Fbp.ReconstructMu(proj.Project([0.0], Ct), g, FbpKernel.Standard, grid, cancellationToken: Ct);
        const double d = 44.3;
        double bone = RoiMean(img, grid, d, -d, 6);
        foreach ((double x, double y) in new[] { (-d, -d), (d, d), (-d, d) })
            Assert.True(bone > RoiMean(img, grid, x, y, 6) + 0.005, $"bone ROI {bone:E3} not the brightest vs ({x}, {y})");
        Assert.True(grid.Y(0) < 0 && grid.X(0) < 0, "row 0 is at −y and column 0 at −x");
    }

    [Fact]
    public void Backprojection_is_independent_of_the_thread_count()
    {
        FanBeamGeometry g = UnitGeometry(90);
        var grid = ReconstructionGrid.ForFieldOfView(64, Fbp.DefaultFieldOfViewMm);
        Sinogram s = FanSinogram(g, new Disc(10, 20, 40, MuWater60));
        float[] a = Fbp.ReconstructMu(s, g, FbpKernel.Bone, grid, maxThreads: 1, cancellationToken: Ct);
        float[] b = Fbp.ReconstructMu(s, g, FbpKernel.Bone, grid, maxThreads: 7, cancellationToken: Ct);
        Assert.Equal(a, b);
    }
}
