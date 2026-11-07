using Avalonia;
using Olympus_2.Models;

namespace Olympus_2.Tests.Floorplan;

public class GeometryTests
{
    [Fact]
    public void Distance_and_closest_point_on_a_segment()
    {
        var a = new Point(0, 0);
        var b = new Point(4, 0);
        Assert.Equal(5, Geometry2D.Distance(new Point(0, 0), new Point(3, 4)), 9);
        Assert.Equal(new Point(2, 0), Geometry2D.ClosestPointOnSegment(new Point(2, 3), a, b));
        Assert.Equal(b, Geometry2D.ClosestPointOnSegment(new Point(9, 1), a, b));      // clamps to the end
        Assert.Equal(a, Geometry2D.ClosestPointOnSegment(new Point(5, 5), a, a));      // degenerate segment
        Assert.Equal(3, Geometry2D.DistanceToSegment(new Point(2, -3), a, b), 9);
    }
}

public class FloorplanModelTests
{
    private static FloorplanModel Room()
    {
        var m = new FloorplanModel();
        m.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North" });
        m.Walls.Add(new FloorplanWall { X1 = 4, Y1 = 0, X2 = 4, Y2 = 4, Name = "East" });
        m.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 4, Height = 3, Name = "Corridor", Occupancy = 0.2 });
        m.Zones.Add(new FloorplanZone { X = 4, Y = 0, Width = 3, Height = 4, Name = "Office", Controlled = true });
        m.Sources.Add(new FloorplanSource { X = 2, Y = 2 });
        return m;
    }

    [Fact]
    public void Distance_is_to_the_occupied_point_beyond_the_wall()
    {
        var m = Room();
        Assert.Equal(2.3, m.DistanceFor(m.Walls[0])!.Value, 9); // 2 m + 0.3 m
        m.OccupiedPointOffset = 0.5;
        Assert.Equal(2.5, m.DistanceFor(m.Walls[1])!.Value, 9);
    }

    [Fact]
    public void Distance_needs_a_source()
    {
        var m = Room();
        m.Sources.Clear();
        Assert.Null(m.DistanceFor(m.Walls[0]));
    }

    [Fact]
    public void Adjacent_zone_is_detected_beyond_the_wall_or_chosen_explicitly()
    {
        var m = Room();
        Assert.Equal("Corridor", m.AdjacentZoneFor(m.Walls[0])!.Name);
        Assert.Equal("Office", m.AdjacentZoneFor(m.Walls[1])!.Name);

        m.Walls[0].AdjacentZoneId = m.Zones[1].Id;
        Assert.Equal("Office", m.AdjacentZoneFor(m.Walls[0])!.Name);
    }

    [Fact]
    public void Zone_design_goal_follows_the_area_type()
    {
        var z = new FloorplanZone();
        Assert.Equal(0.02, z.DesignGoal);
        Assert.Equal("Uncontrolled", z.AreaType);
        z.AreaType = "Controlled";
        Assert.True(z.Controlled);
        Assert.Equal(0.1, z.DesignGoal);

        var r = new FloorplanZone { X = 1, Y = 1, Width = 2, Height = 1 };
        Assert.True(r.Contains(new Point(2, 1.5)));
        Assert.False(r.Contains(new Point(0.5, 1.5)));
    }

    [Fact]
    public void Is_empty_until_something_is_drawn()
    {
        var m = new FloorplanModel();
        Assert.True(m.IsEmpty);
        m.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Chair });
        Assert.False(m.IsEmpty);
    }

    [Fact]
    public void Json_round_trip_keeps_everything()
    {
        var m = Room();
        var w = m.Walls[0];
        w.Material = "Concrete";
        w.Thickness = "6 in";
        w.BarrierType = "Primary";
        w.UseFactor = 0.25;
        w.Preshielding = "Custom (mm)";
        w.PreshieldingCustom = 12;
        w.SecondaryKerma = "Side-scatter";
        w.Color = "#E5484D";
        w.LabelOffsetX = 0.5;
        w.LabelOffsetY = -1.25;
        w.LabelRotation = 45;
        m.Zones[0].Color = "#30A46C";
        m.Zones[0].Description = "Main corridor";
        m.Sources[0].PatientsPerWeek = 120;
        m.Sources[0].WorkloadPerPatient = 2.5;
        m.GridSize = 0.1;
        m.Items.Add(new FloorplanItem
        {
            Kind = FloorplanSymbols.Door, X = 1, Y = 2, Width = 0.9, Height = 0.9, Rotation = 90, Mirrored = true,
            Label = "Entry", Color = "#3E63DD"
        });
        m.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Text, Text = "Room 3", FontSize = 0.3, Bold = true, Boxed = true });

        var copy = FloorplanModel.FromJson(m.ToJson());

        var cw = copy.Walls[0];
        Assert.Equal(w.Id, cw.Id);
        Assert.Equal("Concrete", cw.Material);
        Assert.Equal("6 in", cw.Thickness);
        Assert.Equal(0.25, cw.UseFactor);
        Assert.Equal(12, cw.PreshieldingCustom);
        Assert.Equal("Side-scatter", cw.SecondaryKerma);
        Assert.Equal("#E5484D", cw.Color);
        Assert.Equal(0.5, cw.LabelOffsetX);
        Assert.Equal(-1.25, cw.LabelOffsetY);
        Assert.Equal(45, cw.LabelRotation);
        Assert.Equal("#30A46C", copy.Zones[0].Color);
        Assert.Equal(0.2, copy.Zones[0].Occupancy);
        Assert.True(copy.Zones[1].Controlled);
        Assert.Equal(120, copy.Sources[0].PatientsPerWeek);
        Assert.Equal(0.1, copy.GridSize);
        Assert.Equal(2, copy.Items.Count);
        var door = copy.Items[0];
        Assert.Equal(FloorplanSymbols.Door, door.Kind);
        Assert.Equal(90, door.Rotation);
        Assert.True(door.Mirrored);
        Assert.Equal("Entry", door.Label);
        Assert.Equal("Room 3", copy.Items[1].Text);
        Assert.True(copy.Items[1].Boxed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ not json")]
    public void Bad_or_missing_json_gives_an_empty_plan(string? json) => Assert.True(FloorplanModel.FromJson(json).IsEmpty);

    [Fact]
    public void Older_saved_floorplans_without_new_fields_still_load()
    {
        const string legacy = """{"Walls":[{"Id":"w1","X1":0,"Y1":0,"X2":3,"Y2":0,"Name":"Old","Material":"Lead"}],"Zones":[],"GridSize":0.25}""";
        var m = FloorplanModel.FromJson(legacy);
        var w = Assert.Single(m.Walls);
        Assert.False(w.HasCustomLabelPosition);
        Assert.Equal(0, w.LabelRotation);
        Assert.Null(w.Color);
        Assert.Empty(m.Items);
    }
}

public class WallLabelModelTests
{
    [Theory]
    [InlineData(0, 0, 4, 0, 0)]
    [InlineData(4, 0, 0, 0, 0)]       // drawn right-to-left: text still reads left-to-right
    [InlineData(0, 0, 0, 4, 90)]
    [InlineData(0, 4, 0, 0, 90)]
    [InlineData(0, 0, 3, 3, 45)]
    [InlineData(0, 0, -3, -3, 45)]
    [InlineData(0, 0, 3, -3, -45)]
    public void Along_wall_angle_is_always_readable(double x1, double y1, double x2, double y2, double expected) =>
        Assert.Equal(expected, new FloorplanWall { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 }.AlongWallAngle, 6);

    [Fact]
    public void Label_position_is_relative_to_the_midpoint_and_can_be_reset()
    {
        var w = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 2 };
        Assert.Equal(new Point(2, 1), w.Midpoint);
        Assert.False(w.HasCustomLabelPosition);

        w.LabelOffsetX = 1;
        Assert.False(w.HasCustomLabelPosition); // both offsets are needed
        w.LabelOffsetY = 1;
        w.LabelRotation = 30;
        Assert.True(w.HasCustomLabelPosition);

        w.ResetLabel();
        Assert.False(w.HasCustomLabelPosition);
        Assert.Equal(0, w.LabelRotation);
    }
}

public class FloorplanChangeTrackerTests
{
    [Fact]
    public void Reports_every_kind_of_change_until_disposed()
    {
        var m = new FloorplanModel();
        var wall = new FloorplanWall();
        m.Walls.Add(wall);
        var count = 0;
        var tracker = new FloorplanChangeTracker(m);
        tracker.Changed += () => count++;

        wall.X2 = 3;                                         // existing wall edited
        var item = new FloorplanItem { Kind = FloorplanSymbols.Desk };
        m.Items.Add(item);                                   // item added
        item.Rotation = 90;                                  // added item edited
        m.Zones.Add(new FloorplanZone());                    // zone added
        m.Sources.Add(new FloorplanSource());                    // source placed
        m.Sources[0].X = 1;                                      // source moved
        m.GridSize = 0.5;                                    // model setting
        wall.LabelRotation = 15;                             // label rotated
        Assert.Equal(8, count);

        m.Items.Remove(item);
        Assert.Equal(9, count);
        item.Rotation = 180;                                 // removed items are no longer tracked
        Assert.Equal(9, count);

        tracker.Dispose();
        wall.X1 = 1;
        m.Walls.Add(new FloorplanWall());
        Assert.Equal(9, count);
    }
}

public class FloorplanItemTests
{
    [Fact]
    public void Local_and_world_coordinates_round_trip_with_rotation_and_mirroring()
    {
        var item = new FloorplanItem { X = 3, Y = -1, Width = 2, Height = 1, Rotation = 30, Mirrored = true };
        foreach (var p in new[] { new Point(0.4, 0.2), new Point(-1, 0.5), new Point(0, 0) })
        {
            var back = item.ToLocal(item.ToWorld(p));
            Assert.Equal(p.X, back.X, 9);
            Assert.Equal(p.Y, back.Y, 9);
        }
    }

    [Fact]
    public void Rotating_90_degrees_turns_the_footprint()
    {
        var item = new FloorplanItem { X = 0, Y = 0, Width = 2, Height = 0.5 };
        Assert.True(item.Contains(new Point(0.9, 0)));
        Assert.False(item.Contains(new Point(0, 0.9)));

        item.Rotation = 90;
        Assert.False(item.Contains(new Point(0.9, 0)));
        Assert.True(item.Contains(new Point(0, 0.9)));

        var b = item.Bounds;
        Assert.Equal(0.5, b.Width, 9);
        Assert.Equal(2, b.Height, 9);
    }

    [Fact]
    public void Contains_allows_a_tolerance()
    {
        var item = new FloorplanItem { Width = 1, Height = 1 };
        Assert.False(item.Contains(new Point(0.55, 0)));
        Assert.True(item.Contains(new Point(0.55, 0), 0.1));
    }

    [Fact]
    public void Clone_copies_everything_but_the_id()
    {
        var item = new FloorplanItem
        {
            Kind = FloorplanSymbols.Image, X = 1, Y = 2, Width = 3, Height = 4, Rotation = 45, Mirrored = true,
            Label = "L", Color = "#FF0000", Text = "T", FontSize = 0.4, Bold = true, Boxed = true,
            ImagePath = "Shielding/x.png", Opacity = 0.5
        };
        var c = item.Clone();
        Assert.NotEqual(item.Id, c.Id);
        // Same types on both sides, so tuple equality compares every field.
        Assert.Equal((item.Kind, item.X, item.Y, item.Width, item.Height, item.Rotation, item.Mirrored),
            (c.Kind, c.X, c.Y, c.Width, c.Height, c.Rotation, c.Mirrored));
        Assert.Equal(item.Label, c.Label);
        Assert.Equal(item.Color, c.Color);
        Assert.Equal(item.Text, c.Text);
        Assert.Equal(item.FontSize, c.FontSize);
        Assert.Equal(item.Bold, c.Bold);
        Assert.Equal(item.Boxed, c.Boxed);
        Assert.Equal(item.ImagePath, c.ImagePath);
        Assert.Equal(item.Opacity, c.Opacity);
    }

    [Fact]
    public void Kind_flags()
    {
        Assert.True(new FloorplanItem { Kind = FloorplanSymbols.Text }.IsText);
        Assert.True(new FloorplanItem { Kind = FloorplanSymbols.Image }.IsImage);
        var door = new FloorplanItem { Kind = FloorplanSymbols.Door };
        Assert.True(door.IsSymbol);
        Assert.True(door.CanMirror);
        Assert.Equal("Door", door.DisplayName);
    }

    [Fact]
    public void Symbol_catalogue_covers_the_requested_symbols_with_sensible_sizes()
    {
        foreach (var kind in new[]
                 {
                     FloorplanSymbols.Door, FloorplanSymbols.Window, FloorplanSymbols.WallBucky, FloorplanSymbols.XrayTable,
                     FloorplanSymbols.XrayTube, FloorplanSymbols.Monitor, FloorplanSymbols.Desk, FloorplanSymbols.Cabinet,
                     FloorplanSymbols.Keyboard, FloorplanSymbols.Chair, FloorplanSymbols.Person, FloorplanSymbols.Text,
                     FloorplanSymbols.Image
                 })
        {
            var s = FloorplanSymbols.Get(kind);
            Assert.NotNull(s);
            Assert.InRange(s!.Width, 0.1, 3);
            Assert.InRange(s.Height, 0.1, 3);
        }

        Assert.Null(FloorplanSymbols.Get("Spaceship"));
        Assert.Equal(FloorplanSymbols.All.Count, FloorplanSymbols.All.Select(s => s.Kind).Distinct().Count());
    }
}
