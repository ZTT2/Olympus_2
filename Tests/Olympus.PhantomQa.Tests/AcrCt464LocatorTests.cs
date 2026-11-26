using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Tests;

/// <summary>The ACR CT phantom locator on volumes painted at known poses (step 1.2–1.3 of the phantom-analysis plan).</summary>
public class AcrCt464LocatorTests
{
    private static readonly IReadOnlyList<double> Helical = AcrPainter.Range(-20, 140, 5);

    private static AcrCtLocation Locate(Olympus.Simulation.Physics.Ct.CtImageVolume volume, IReadOnlyDictionary<int, int>? pins = null) =>
        AcrCt464Locator.Locate(volume, pins, TestContext.Current.CancellationToken);

    [Fact]
    public void A_centred_phantom_is_found_module_by_module()
    {
        var location = Locate(AcrPainter.Paint(AcrPainter.Pose(), Helical));
        Assert.False(location.Reversed);
        Assert.InRange(location.RotationDeg, -0.5, 0.5);
        Assert.Equal([0.0, 40, 80, 120], location.Modules.Select(m => location.Volume.SliceCentresZMm[m.Slice!.Value]));
        Assert.Equal([StationState.Found, StationState.Placed, StationState.Placed, StationState.Found], location.Modules.Select(m => m.State));
        foreach (var m in location.Modules)
        {
            Assert.InRange(m.Centre!.Value.XMm, -0.5, 0.5);
            Assert.InRange(m.Centre!.Value.YMm, -0.5, 0.5);
            Assert.InRange(m.Centre!.Value.RadiusMm, 99, 101);
        }
        Assert.InRange(location.BarRingRadiusMm, AcrPainter.RealBarRingMm - 1.5, AcrPainter.RealBarRingMm + 1.5);
    }

    [Theory]
    [InlineData(25, -18, 12, 9)]
    [InlineData(-30, 20, -7, -14)]
    public void An_offset_rotated_phantom_is_found(double x, double y, double z, double rotation)
    {
        var location = Locate(AcrPainter.Paint(AcrPainter.Pose(x, y, z, rotation), AcrPainter.Range(-25, 145, 5)));
        Assert.False(location.Reversed);
        Assert.InRange(location.RotationDeg, rotation - 1, rotation + 1);
        var m1 = location.Modules[0];
        Assert.InRange(location.Module1ZMm!.Value, z - 3, z + 3);
        Assert.InRange(location.Volume.SliceCentresZMm[m1.Slice!.Value], z - 5, z + 5); // the nearest 5 mm slice
        Assert.InRange(m1.Centre!.Value.XMm, x - 0.7, x + 0.7);
        Assert.InRange(m1.Centre!.Value.YMm, y - 0.7, y + 0.7);
        Assert.All(location.Modules, m => Assert.NotNull(m.Slice));
    }

    [Fact]
    public void Four_axial_slices_at_the_module_centres_are_enough()
    {
        var location = Locate(AcrPainter.Paint(AcrPainter.Pose(5, -5, 0, 3), [0.0, 40, 80, 120], sliceMm: 10));
        Assert.Equal([0, 1, 2, 3], location.Modules.Select(m => m.Slice!.Value));
        Assert.InRange(location.RotationDeg, 2, 4);
    }

    [Fact]
    public void A_series_without_module_1_or_4_finds_nothing_until_a_module_is_pinned()
    {
        var volume = AcrPainter.Paint(AcrPainter.Pose(), [75.0, 80, 85]);
        var nothing = Locate(volume);
        Assert.All(nothing.Modules, m => Assert.Equal(StationState.Missing, m.State));
        Assert.Contains(AcrCt464Locator.NothingFoundText, nothing.Notes);

        var pinned = Locate(volume, new Dictionary<int, int> { [3] = 1 });
        Assert.Equal(StationState.Pinned, pinned.Modules[2].State);
        Assert.Equal(1, pinned.Modules[2].Slice);
        Assert.Equal(StationState.Missing, pinned.Modules[0].State);
        Assert.InRange(pinned.Modules[2].Centre!.Value.XMm, -0.5, 0.5);
    }

    [Fact]
    public void A_pin_wins_over_what_was_found()
    {
        var volume = AcrPainter.Paint(AcrPainter.Pose(), Helical);
        int at10 = Helical.ToList().IndexOf(10);
        var location = Locate(volume, new Dictionary<int, int> { [1] = at10 });
        Assert.Equal(StationState.Pinned, location.Modules[0].State);
        Assert.Equal(at10, location.Modules[0].Slice);
        Assert.Equal(50.0, location.Volume.SliceCentresZMm[location.Modules[1].Slice!.Value]); // the others follow the pin
    }

    [Fact]
    public void A_module_1_pin_on_a_slice_without_inserts_keeps_the_rotation_from_the_inserts_found()
    {
        var volume = AcrPainter.Paint(AcrPainter.Pose(0, 0, 0, 9), Helical);
        int at80 = Helical.ToList().IndexOf(80);
        var location = Locate(volume, new Dictionary<int, int> { [1] = at80 });
        Assert.Equal(StationState.Pinned, location.Modules[0].State);
        Assert.InRange(location.RotationDeg, 8, 10);
        Assert.DoesNotContain(location.Notes, n => n.StartsWith("Rotation taken as 0", StringComparison.Ordinal));
    }

    [Fact]
    public void A_reversed_phantom_is_seen_end_over_end()
    {
        var location = Locate(AcrPainter.Paint(AcrPainter.Pose(-10, 6, 0, 5, reversed: true), AcrPainter.Range(-140, 20, 5)));
        Assert.True(location.Reversed);
        // in the reversed frame the rotation is mirrored and the modules run towards +z again
        Assert.InRange(location.RotationDeg, -6, -4);
        Assert.Equal([0.0, 40, 80, 120], location.Modules.Select(m => location.Volume.SliceCentresZMm[m.Slice!.Value]));
        Assert.InRange(location.Modules[0].Centre!.Value.XMm, 9.3, 10.7);
    }

    [Fact]
    public void The_edge_circle_survives_a_field_of_view_that_clips_the_phantom()
    {
        // 180 mm field of view (the phantom is 200 mm): the rays that leave the image are dropped
        var volume = AcrPainter.Paint(AcrPainter.Pose(), [80.0], size: 200, spacingMm: 0.9);
        var circle = SliceGeometry.EdgeCircle(volume, 0, 100);
        Assert.NotNull(circle);
        Assert.InRange(circle!.Value.RadiusMm, 99, 101);
    }

    [Fact]
    public void Reversing_twice_gives_the_volume_back()
    {
        var volume = AcrPainter.Paint(AcrPainter.Pose(3, 0, 0, 0), [0.0, 40], size: 64, spacingMm: 3.5);
        var twice = CtVolumes.Reverse(CtVolumes.Reverse(volume));
        Assert.Equal(volume.Hu, twice.Hu);
        Assert.Equal(volume.SliceCentresZMm, twice.SliceCentresZMm);
        Assert.Equal(volume.FirstPixelCentreMm.X, twice.FirstPixelCentreMm.X, 9);
    }

    [Fact]
    public void Module_tolerance_matches_the_metrics()
    {
        // the locator chooses slices the metrics will accept
        Assert.Equal(15.0, GroundTruth.ModuleSliceToleranceMm);
    }
}
