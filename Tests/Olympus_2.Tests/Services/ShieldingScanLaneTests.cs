using Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.12: the scan lane of a void test (positions, strip, voids from positions above the threshold, storage).</summary>
public class ShieldingScanLaneTests
{
    [Fact]
    public void Generate_lays_out_positions_and_keeps_readings()
    {
        Assert.Equal(15, ScanLane.CountFor(4.2, 0.3));
        Assert.Equal(1, ScanLane.CountFor(0, 0.3));
        var lane = ScanLane.Generate(3, 0.5, 0.25, 1.0).WithReading(1, 4);
        var longer = ScanLane.Generate(5, 0.5, 0.25, 1.0, lane);
        Assert.Equal(new double?[] { null, 4, null, null, null }, longer.Readings);
        Assert.Equal(new[] { 0.25, 0.75, 1.25, 1.75, 2.25 }, longer.Positions(null).Select(p => p.Along));
        Assert.Equal("S2", longer.Positions(null)[1].Label);
        Assert.Equal(ScanLane.MaxPositions, ScanLane.Generate(5000, 0.1, 0, null).Count);
    }

    [Fact]
    public void Positions_above_the_threshold_are_marked_and_coloured_on_the_strip()
    {
        var lane = ScanLane.Generate(3, 1, 0, 1).WithReading(0, 1).WithReading(1, 5);
        var positions = lane.Positions(2);
        Assert.False(positions[0].IsAbove);
        Assert.True(positions[1].IsAbove);
        Assert.False(positions[2].IsAbove);            // no reading
        Assert.False(lane.Positions(null)[1].IsAbove);  // no threshold

        var strip = lane.Strip(2, "µSv/h");
        Assert.Equal(new[] { "S1", "S2", "S3" }, strip.Columns);
        Assert.Equal(HeatTone.Ok, ScanLane.StripScale.ToneOf(strip.At(0, 0)!.Value));
        Assert.Equal(HeatTone.Bad, ScanLane.StripScale.ToneOf(strip.At(0, 1)!.Value));
        Assert.Contains("above the threshold", strip.At(0, 1)!.Tip);
        Assert.Null(strip.At(0, 2));
    }

    [Fact]
    public void Json_round_trips_and_a_position_lies_on_the_wall()
    {
        var lane = ScanLane.Generate(4, 1, 0.5, 1.2).WithReading(2, 3.5);
        var back = ScanLane.Parse(lane.ToJson())!;
        Assert.Equal(lane.Readings, back.Readings);
        Assert.Equal(1.2, back.Height);
        Assert.Null(ScanLane.Parse("{bad"));
        Assert.Equal(new Point(2.5, 0), back.PointOn(new Point(0, 0), new Point(4, 0), 2));
        Assert.Equal(new Point(4, 0), back.PointOn(new Point(0, 0), new Point(4, 0), 10));   // clamped to the wall
    }

    [Fact]
    public void The_view_model_records_voids_at_positions_above_the_threshold()
    {
        TestEnvironment.UseInvariantNumbers();
        var barrier = new ShieldingVerificationBarrier { BarrierKey = "w1", BarrierName = "North" };
        var v = new ShieldingVerification { Barriers = { barrier } };
        var context = VerificationSectionContext.Detached(v);
        var wall = new FloorplanWall { Id = "w1", X1 = 0, Y1 = 0, X2 = 3, Y2 = 0 };
        context.FindWall = key => key == "w1" ? wall : null;
        var row = new VerificationBarrierViewModel(barrier, true, context);
        var lane = row.VoidTest.ScanLane;

        lane.SpacingText = "1";
        lane.FitToBarrierCommand.Execute(null);
        Assert.Equal("4", lane.CountText);
        lane.GenerateCommand.Execute(null);
        Assert.Equal(4, lane.Positions.Count);
        lane.Positions[1].ReadingText = "9";
        lane.Positions[2].ReadingText = "1";
        lane.Show(2, "µSv/h");
        Assert.True(lane.Positions[1].IsAbove);
        Assert.Contains("1 above the threshold", lane.SummaryText);
        Assert.NotNull(ScanLane.Parse(barrier.ScanLane));

        lane.RecordVoidsCommand.Execute(null);
        var gap = Assert.Single(row.VoidTest.Voids).Void;
        Assert.Equal(1, gap.X);
        Assert.Equal(9, gap.Reading);
        Assert.Equal(VoidTestResults.Fail, barrier.VoidTestResult);
        lane.RecordVoidsCommand.Execute(null);
        Assert.Single(row.VoidTest.Voids);   // not twice
    }

    [Fact]
    public void The_scan_lane_is_stored_with_the_barrier()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Status = "In Review", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        var design = ShieldingManager.GetDesign(id)!;
        var v = new ShieldingVerification
        {
            DesignId = id, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            Barriers = ShieldingVerificationManager.BarriersFromDesign(design)
        };
        v.Barriers[0].ScanLane = ScanLane.Generate(3, 0.3, 0, 1).WithReading(0, 2.5).ToJson();
        ShieldingVerificationManager.Save(v);

        var loaded = ShieldingVerificationManager.Get(v.Id!.Value)!;
        Assert.Equal(2.5, ScanLane.Parse(loaded.Barriers[0].ScanLane)!.Readings[0]);
    }
}
