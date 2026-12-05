using Olympus.Simulation.Geometry;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>The topogram projector and the scan-range arithmetic (D260).</summary>
public class TopogramTests
{
    /// <summary>A 200 mm water slab (x −100…100, y −50…50) in air, 100 mm long in z, with a bone rod (+1000 HU) along z at x = 40.</summary>
    private static CtVoxelVolume Slab()
    {
        const int nx = 100, ny = 60, nz = 50;
        var hu = new short[nx * ny * nz];
        for (var k = 0; k < nz; k++)
        for (var j = 0; j < ny; j++)
        for (var i = 0; i < nx; i++)
        {
            double x = -100 + i * 2 + 1, y = -60 + j * 2 + 1;
            short v = Math.Abs(y) < 50 ? (short)0 : CtVoxelVolume.AirHu;
            if (Math.Abs(x - 40) < 6 && Math.Abs(y) < 6) v = 1000;
            hu[(k * ny + j) * nx + i] = v;
        }
        return new CtVoxelVolume("slab", 1, nx, ny, nz, 2, 2, 2, new Vec3(-99, -59, 1), 120, hu);
    }

    [Fact]
    public void Water_gives_mu_times_its_thickness()
    {
        var t = Topogram.Project(Slab(), TopogramView.AnteriorPosterior, 2, TestContext.Current.CancellationToken);
        Assert.Equal(100, t.Width);
        Assert.Equal(50, t.Height);
        // 100 mm of water along y.
        Assert.Equal(Topogram.WaterMuPerMm * 100, t.At(10, 25), 3);
    }

    [Fact]
    public void Bone_shows_brighter_than_the_water_around_it()
    {
        var t = Topogram.Project(Slab(), TopogramView.AnteriorPosterior, 2, TestContext.Current.CancellationToken);
        var boneCol = (int)Math.Round((40 - t.LeftMm) / t.PixelMm);
        Assert.True(t.At(boneCol, 20) > t.At(10, 20) + 0.1);
    }

    [Fact]
    public void Rows_run_from_the_head_end_down()
    {
        var t = Topogram.Project(Slab(), TopogramView.AnteriorPosterior, 2, TestContext.Current.CancellationToken);
        Assert.True(t.ZOfRow(0) > t.ZOfRow(10));
        Assert.Equal(10, t.RowOfZ(t.ZOfRow(10)), 9);
        Assert.InRange(t.TopZMm, 98, 100);   // the top slice's centre is at z = 1 + 49·2 = 99
    }

    [Fact]
    public void A_lateral_view_looks_across_x()
    {
        var t = Topogram.Project(Slab(), TopogramView.Lateral, 2, TestContext.Current.CancellationToken);
        Assert.Equal(60, t.Width);
        Assert.Equal(Topogram.WaterMuPerMm * 200, t.At(40, 25), 3);   // y = +21: water only, no bone rod
        Assert.Equal(0, t.At(2, 25), 6);   // y = −55: air
    }

    [Fact]
    public void A_coarser_pixel_averages_and_shrinks_the_image()
    {
        var t = Topogram.Project(Slab(), TopogramView.AnteriorPosterior, 4, TestContext.Current.CancellationToken);
        Assert.Equal(50, t.Width);
        Assert.Equal(25, t.Height);
    }

    [Fact]
    public void A_scan_plan_rounds_the_images_up_and_counts_overscan()
    {
        var plan = new ScanPlan(20, -320.5, ScanTechnique.RoutineBody);
        Assert.Equal(340.5, plan.LengthMm, 9);
        Assert.Equal(341, plan.Images);
        Assert.Equal(19.2, plan.OverscanEachEndMm, 9);
        Assert.Equal((340.5 + 38.4) / 76.8, plan.ScanTimeS, 9);
        Assert.Equal(9.5 * (340.5 + 38.4) / 10, plan.DlpMGyCm, 9);
        Assert.Equal(plan.LengthMm, (plan with { StartMm = -320.5, EndMm = 20 }).LengthMm, 9);
    }

    [Fact]
    public void An_exact_range_needs_no_extra_image()
    {
        Assert.Equal(300, new ScanPlan(0, 300, ScanTechnique.RoutineBody).Images);
        Assert.Equal(60, new ScanPlan(0, 300, ScanTechnique.RoutineBody with { SliceMm = 5 }).Images);
    }
}
