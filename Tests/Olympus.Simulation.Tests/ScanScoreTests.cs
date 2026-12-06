using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>Scoring a console scan (D270).</summary>
public class ScanScoreTests
{
    private static readonly ScanScoreInput Perfect = new(0, false, 300, 600, 290, 610, ContrastPhase.Arterial, ContrastPhase.Arterial, true, false);

    [Fact]
    public void A_good_scan_gets_full_marks()
    {
        var s = ScanScoring.Score(Perfect);
        Assert.Equal(100, s.Total);
        Assert.Equal(100, s.Max);
        Assert.StartsWith("100/100 · Positioning 25/25", s.Summary);
    }

    [Fact]
    public void Off_centre_costs_points_and_a_wrong_position_costs_them_all()
    {
        Assert.Equal(20, ScanScoring.Score(Perfect with { CentringErrorMm = 20 }).Parts[0].Points);
        Assert.Equal(0, ScanScoring.Score(Perfect with { CentringErrorMm = 200 }).Parts[0].Points);
        Assert.Equal(0, ScanScoring.Score(Perfect with { PositionMismatch = true }).Parts[0].Points);
    }

    [Fact]
    public void Missing_anatomy_and_overranging_cost_points()
    {
        var half = ScanScoring.Score(Perfect with { RangeHeadMm = 450, RangeFootMm = 610 }).Parts[1];
        Assert.Equal(13, half.Points);
        Assert.Contains("not scanned", half.Why);
        var over = ScanScoring.Score(Perfect with { RangeHeadMm = 200, RangeFootMm = 700 }).Parts[1];
        Assert.Equal(25 - 14, over.Points);
        Assert.Contains("beyond", over.Why);
        Assert.Equal(25, ScanScoring.Score(Perfect with { RangeHeadMm = 610, RangeFootMm = 290 }).Parts[1].Points);
    }

    [Theory]
    [InlineData(ContrastPhase.Arterial, ContrastPhase.Arterial, true, 25)]
    [InlineData(ContrastPhase.Arterial, ContrastPhase.PortalVenous, true, 10)]
    [InlineData(ContrastPhase.Arterial, ContrastPhase.NonContrast, true, 0)]
    [InlineData(ContrastPhase.Arterial, ContrastPhase.NonContrast, false, 0)]
    [InlineData(ContrastPhase.NonContrast, ContrastPhase.NonContrast, false, 25)]
    [InlineData(ContrastPhase.NonContrast, ContrastPhase.PortalVenous, true, 15)]
    public void Contrast_timing_is_scored_against_the_study(ContrastPhase wanted, ContrastPhase scanned, bool given, int points) =>
        Assert.Equal(points, ScanScoring.Score(Perfect with { WantedPhase = wanted, ScannedPhase = scanned, ContrastGiven = given }).Parts[2].Points);

    [Fact]
    public void A_plan_over_the_notification_level_loses_dose_points() =>
        Assert.Equal(10, ScanScoring.Score(Perfect with { AboveDoseLevel = true }).Parts[3].Points);
}
