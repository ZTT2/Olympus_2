using System.Linq;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Floorplan;

/// <summary>Occupied areas of any shape: the model, the Fill tool, drawing corner by corner and editing corners.</summary>
public class PolygonAreaTests
{
    // An L: 4 m x 3 m with the top-right 2 m x 1.5 m cut away.
    private static readonly Point[] L =
    {
        new(0, 0), new(2, 0), new(2, 1.5), new(4, 1.5), new(4, 3), new(0, 3)
    };

    private static FloorplanZone LZone()
    {
        var z = new FloorplanZone { Name = "Office" };
        z.SetCorners(L);
        return z;
    }

    [Fact]
    public void A_rectangle_saved_before_polygons_loads_unchanged()
    {
        const string json = "{\"Walls\":[],\"Zones\":[{\"X\":1,\"Y\":2,\"Width\":3,\"Height\":4,\"Name\":\"Corridor\",\"Occupancy\":0.2}]}";
        var z = FloorplanModel.FromJson(json).Zones.Single();
        Assert.False(z.IsPolygon);
        Assert.Null(z.Outline);
        Assert.Equal(4, z.CornerCount);
        Assert.Equal(12, z.FloorArea, 9);
        Assert.True(z.Contains(new Point(3.9, 5.9)));
        Assert.Equal(new Point(4, 6), z.Corners()[2]);
    }

    [Fact]
    public void Setting_corners_makes_a_polygon_with_its_bounding_box()
    {
        var z = LZone();
        Assert.True(z.IsPolygon);
        Assert.Equal(6, z.CornerCount);
        Assert.Equal((0d, 0d, 4d, 3d), (z.X, z.Y, z.Width, z.Height));
        Assert.Equal(L, z.Corners());
        Assert.Equal(9, z.FloorArea, 9);
    }

    [Fact]
    public void Contains_follows_the_shape_not_the_box()
    {
        var z = LZone();
        Assert.True(z.Contains(new Point(1, 1)));
        Assert.True(z.Contains(new Point(3.5, 2.5)));
        Assert.False(z.Contains(new Point(3.5, 0.5))); // the cut-away corner
    }

    [Fact]
    public void Polygons_survive_a_save_and_load()
    {
        var plan = new FloorplanModel();
        plan.Zones.Add(LZone());
        var back = FloorplanModel.FromJson(plan.ToJson()).Zones.Single();
        Assert.True(back.IsPolygon);
        var corners = back.Corners();
        for (var i = 0; i < L.Length; i++)
        {
            Assert.Equal(L[i].X, corners[i].X, 9);
            Assert.Equal(L[i].Y, corners[i].Y, 9);
        }
    }

    [Fact]
    public void Moving_and_resizing_the_box_carries_the_shape()
    {
        var z = LZone();
        z.X = 10;
        z.Y = 20;
        Assert.Equal(new Point(12, 21.5), z.Corners()[2]);
        z.Width = 8; // twice as wide
        Assert.Equal(new Point(14, 21.5), z.Corners()[2]);
    }

    [Fact]
    public void Set_Scale_scales_polygon_areas()
    {
        var plan = new FloorplanModel();
        plan.Zones.Add(LZone());
        plan.Rescale(2);
        var c = plan.Zones[0].Corners();
        Assert.Equal(new Point(4, 3), c[2]);
        Assert.Equal(36, plan.Zones[0].FloorArea, 6);
    }

    [Fact]
    public void Make_rectangle_returns_to_the_bounding_box()
    {
        var z = LZone();
        z.MakeRectangle();
        Assert.False(z.IsPolygon);
        Assert.Equal(12, z.FloorArea, 9);
    }

    [Fact]
    public void An_area_needs_three_corners()
    {
        Assert.Throws<System.ArgumentException>(() => new FloorplanZone().SetCorners(new[] { new Point(0, 0), new Point(1, 1) }));
    }

    [Fact]
    public void The_label_goes_inside_the_shape()
    {
        var z = LZone();
        Assert.True(z.Contains(z.LabelPoint()));
        // A thin wedge whose vertex average falls outside still gets an inside label.
        var v = new FloorplanZone();
        v.SetCorners(new[] { new Point(0, 0), new Point(4, 0), new Point(4, 4), new Point(3.6, 0.4), new Point(0, 0.4) });
        Assert.True(v.Contains(v.LabelPoint()));
    }

    /// <summary>The room behind two angled barriers: auto-detect finds it beyond either one, and not the main room.</summary>
    private static FloorplanModel RoomWithAngledBarriers(bool withArea)
    {
        var plan = new FloorplanModel();
        void Wall(string name, double x1, double y1, double x2, double y2) =>
            plan.Walls.Add(new FloorplanWall { Name = name, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 });
        Wall("Barrier 1", 0, 0, 10, 0);
        Wall("Barrier 4", 10, 0, 10, 7.5);
        Wall("Barrier 3", 10, 7.5, 0, 7.5);
        Wall("Barrier 2", 0, 7.5, 0, 0);
        Wall("Barrier 6", 6.2, 0, 7.9, 2.9);
        Wall("Barrier 5", 7.9, 2.9, 10, 2.9);
        plan.Sources.Add(new FloorplanSource { X = 3.4, Y = 4.6 });
        if (withArea)
        {
            var z = new FloorplanZone { Name = "Area 5" };
            z.SetCorners(new[] { new Point(6.2, 0), new Point(10, 0), new Point(10, 2.9), new Point(7.9, 2.9) });
            plan.Zones.Add(z);
        }

        return plan;
    }

    [Fact]
    public void Auto_detect_finds_the_shaped_area_behind_angled_barriers()
    {
        var plan = RoomWithAngledBarriers(withArea: true);
        Assert.Equal("Area 5", plan.AdjacentZoneFor(plan.Walls.Single(w => w.Name == "Barrier 6"))?.Name);
        Assert.Equal("Area 5", plan.AdjacentZoneFor(plan.Walls.Single(w => w.Name == "Barrier 5"))?.Name);
        // Beyond Barrier 2 is outside the room: the shaped area isn't picked by mistake.
        Assert.Null(plan.AdjacentZoneFor(plan.Walls.Single(w => w.Name == "Barrier 2")));
    }

    [Fact]
    public void Fill_follows_the_walls_of_the_room_behind_the_angled_barriers()
    {
        var plan = RoomWithAngledBarriers(withArea: false);
        var outline = FloorplanZoneFill.Trace(plan, new Point(9, 1.2));
        Assert.NotNull(outline);
        // Trapezoid (6.2,0) (10,0) (10,2.9) (7.9,2.9): area = (3.8 + 2.1) / 2 x 2.9.
        Assert.Equal(4, outline!.Count);
        Assert.Equal((3.8 + 2.1) / 2 * 2.9, Polygon2D.Area(outline), 2);
        foreach (var expected in new[] { new Point(6.2, 0), new Point(10, 0), new Point(10, 2.9), new Point(7.9, 2.9) })
            Assert.Contains(outline, p => Geometry2D.Distance(p, expected) < 1e-6);
    }

    [Fact]
    public void Fill_of_the_main_room_leaves_out_the_room_behind_the_barriers()
    {
        var plan = RoomWithAngledBarriers(withArea: false);
        var outline = FloorplanZoneFill.Trace(plan, new Point(3, 5))!;
        Assert.Equal(75 - (3.8 + 2.1) / 2 * 2.9, Polygon2D.Area(outline), 1);
        Assert.False(Polygon2D.Contains(outline, new Point(9, 1.2)));
    }

    [Fact]
    public void Fill_refuses_a_space_open_to_the_outside()
    {
        var plan = RoomWithAngledBarriers(withArea: false);
        Assert.Null(FloorplanZoneFill.Trace(plan, new Point(-0.3, 3))); // outside the room
        plan.Walls.Remove(plan.Walls.Single(w => w.Name == "Barrier 4"));
        Assert.Null(FloorplanZoneFill.Trace(plan, new Point(3, 5))); // a missing wall lets it leak
    }

    [Fact]
    public void Fill_needs_walls()
    {
        Assert.Null(FloorplanZoneFill.Trace(new FloorplanModel(), new Point(1, 1)));
    }

    // ----- the canvas

    private static (FloorplanCanvas Canvas, Avalonia.Controls.Window Window) Show(FloorplanModel model, FloorplanTool tool)
    {
        var canvas = new FloorplanCanvas { Model = model, Tool = tool, SnapToGrid = true };
        return (canvas, TestWindows.Show(canvas, 900, 700));
    }

    private static void Click(Avalonia.Controls.Window w, FloorplanCanvas c, Point world)
    {
        var s = c.WorldToScreen(world);
        w.MouseDown(s, MouseButton.Left);
        w.MouseUp(s, MouseButton.Left);
    }

    private static void Drag(Avalonia.Controls.Window w, FloorplanCanvas c, Point from, Point to)
    {
        var a = c.WorldToScreen(from);
        var b = c.WorldToScreen(to);
        w.MouseDown(a, MouseButton.Left);
        w.MouseMove(new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2));
        w.MouseMove(b);
        w.MouseUp(b, MouseButton.Left);
    }

    [AvaloniaFact]
    public void Clicking_corners_and_then_the_first_one_draws_a_shaped_area()
    {
        var (canvas, window) = Show(RoomWithAngledBarriers(withArea: false), FloorplanTool.Zone);
        foreach (var p in new[] { new Point(6.2, 0), new Point(10, 0), new Point(10, 2.9), new Point(7.9, 2.9) })
        {
            Click(window, canvas, p);
            Assert.Empty(canvas.Model!.Zones); // still drawing
        }

        Assert.True(canvas.IsDrawingZone);
        Click(window, canvas, new Point(6.2, 0));
        var z = Assert.Single(canvas.Model!.Zones);
        Assert.False(canvas.IsDrawingZone);
        Assert.Equal(4, z.CornerCount);
        Assert.True(z.IsPolygon);
        Assert.Same(z, canvas.SelectedItem);
        Assert.Equal((3.8 + 2.1) / 2 * 2.9, z.FloorArea, 6);
    }

    [AvaloniaFact]
    public void Dragging_with_the_Area_tool_still_draws_a_rectangle()
    {
        var (canvas, window) = Show(new FloorplanModel(), FloorplanTool.Zone);
        Drag(window, canvas, new Point(1, 1), new Point(4, 3));
        var z = Assert.Single(canvas.Model!.Zones);
        Assert.False(z.IsPolygon);
        Assert.False(canvas.IsDrawingZone);
        Assert.Equal(6, z.FloorArea, 6);
    }

    [AvaloniaFact]
    public void Changing_tool_drops_corners_being_clicked()
    {
        var (canvas, window) = Show(new FloorplanModel(), FloorplanTool.Zone);
        Click(window, canvas, new Point(1, 1));
        Click(window, canvas, new Point(3, 1));
        Assert.True(canvas.IsDrawingZone);
        canvas.Tool = FloorplanTool.Select;
        Assert.False(canvas.IsDrawingZone);
        Assert.Empty(canvas.Model!.Zones);
    }

    [AvaloniaFact]
    public void Dragging_an_edge_plus_adds_a_corner_and_reshapes_the_area()
    {
        var plan = new FloorplanModel();
        var z = new FloorplanZone { X = 1, Y = 1, Width = 4, Height = 2 };
        plan.Zones.Add(z);
        var (canvas, window) = Show(plan, FloorplanTool.Select);
        canvas.SelectedItem = z;
        // The top edge's "+" is at (3, 1); pull it up to (3, 0).
        Drag(window, canvas, new Point(3, 1), new Point(3, 0));
        Assert.True(z.IsPolygon);
        Assert.Equal(5, z.CornerCount);
        Assert.Contains(z.Corners(), p => Geometry2D.Distance(p, new Point(3, 0)) < 1e-6);
        Assert.Equal(0, z.Y, 6);
    }

    [AvaloniaFact]
    public void Dragging_a_rectangle_corner_still_resizes_it()
    {
        var plan = new FloorplanModel();
        var z = new FloorplanZone { X = 1, Y = 1, Width = 4, Height = 2 };
        plan.Zones.Add(z);
        var (canvas, window) = Show(plan, FloorplanTool.Select);
        canvas.SelectedItem = z;
        Drag(window, canvas, new Point(5, 3), new Point(6, 4));
        Assert.False(z.IsPolygon);
        Assert.Equal((5d, 3d), (z.Width, z.Height));
    }

    [AvaloniaFact]
    public void Dragging_a_corner_onto_its_neighbour_removes_it()
    {
        var plan = new FloorplanModel();
        plan.Zones.Add(LZone());
        var z = plan.Zones[0];
        var (canvas, window) = Show(plan, FloorplanTool.Select);
        canvas.SelectedItem = z;
        Drag(window, canvas, new Point(2, 1.5), new Point(2, 0));
        Assert.Equal(5, z.CornerCount);
    }

    [AvaloniaFact]
    public void The_Fill_tool_adds_an_area_that_follows_the_walls()
    {
        var (canvas, window) = Show(RoomWithAngledBarriers(withArea: false), FloorplanTool.ZoneFill);
        Click(window, canvas, new Point(9, 1.2));
        var z = Assert.Single(canvas.Model!.Zones);
        Assert.Equal("Area 1", z.Name);
        Assert.Equal((3.8 + 2.1) / 2 * 2.9, z.FloorArea, 2);
        Click(window, canvas, new Point(-0.5, 3)); // outside: nothing added
        Assert.Single(canvas.Model.Zones);
    }

    [AvaloniaFact]
    public void The_properties_panel_lists_and_edits_the_corners()
    {
        var vm = Olympus_2.Tests.ViewModels.ShieldingEditorTestHelper.NewEditor(
            new Olympus_2.Models.Sites { SiteID = 1, Name = "Polygon Test" },
            new Olympus_2.Models.Units { id = 1, SiteID = 1, Modality = Olympus_2.Data.Modalities.XRayRoom, Room = "5" });
        var z = LZone();
        vm.Floorplan.Zones.Add(z);
        vm.SelectedFloorplanItem = z;
        Assert.True(vm.HasZoneCorners);
        Assert.Equal(6, vm.ZoneCorners.Count);

        vm.ZoneCorners[2].X = 2.5;
        Assert.Equal(new Point(2.5, 1.5), z.Corners()[2]);

        vm.AddZoneCornerCommand.Execute(vm.ZoneCorners[0]);
        Assert.Equal(7, z.CornerCount);
        Assert.Equal(7, vm.ZoneCorners.Count);
        Assert.Equal(new Point(1, 0), z.Corners()[1]);

        vm.RemoveZoneCornerCommand.Execute(vm.ZoneCorners[1]);
        Assert.Equal(6, vm.ZoneCorners.Count);

        vm.MakeZoneRectangleCommand.Execute(null);
        Assert.False(vm.HasZoneCorners);
        Assert.True(vm.IsZoneRectangle);
        Assert.Empty(vm.ZoneCorners);

        vm.EditZoneCornersCommand.Execute(null);
        Assert.Equal(4, vm.ZoneCorners.Count);
    }
}
