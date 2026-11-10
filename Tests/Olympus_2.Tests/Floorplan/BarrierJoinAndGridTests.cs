using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Floorplan;

/// <summary>Barrier kinds (wall / door / window) and their model behaviour.</summary>
public class WallKindTests
{
    [Theory]
    [InlineData(null, "Wall")]
    [InlineData("", "Wall")]
    [InlineData("door", "Door")]
    [InlineData("WINDOW", "Window")]
    [InlineData("Garage", "Wall")]
    public void Kinds_are_normalised(string? input, string expected) =>
        Assert.Equal(expected, WallKinds.Normalize(input));

    [Fact]
    public void Setting_an_unknown_kind_falls_back_to_wall()
    {
        var w = new FloorplanWall { Kind = "Door" };
        Assert.True(w.IsOpening);
        w.Kind = "nonsense";
        Assert.Equal(WallKinds.Wall, w.Kind);
        Assert.False(w.IsOpening);
    }

    [Fact]
    public void Default_names_count_each_kind_separately()
    {
        var walls = new[]
        {
            new FloorplanWall { Kind = WallKinds.Wall }, new FloorplanWall { Kind = WallKinds.Wall },
            new FloorplanWall { Kind = WallKinds.Door }
        };
        Assert.Equal("Barrier 3", WallKinds.DefaultName(WallKinds.Wall, walls));
        Assert.Equal("Door 2", WallKinds.DefaultName(WallKinds.Door, walls));
        Assert.Equal("Window 1", WallKinds.DefaultName(WallKinds.Window, walls));
    }

    [Fact]
    public void Kind_and_grid_settings_are_saved()
    {
        var m = new FloorplanModel { GridSize = 0.05, GridOpacity = 0.4 };
        m.Walls.Add(new FloorplanWall { Kind = WallKinds.Window, X2 = 1 });
        var back = FloorplanModel.FromJson(m.ToJson());
        Assert.Equal(0.05, back.GridSize);
        Assert.Equal(0.4, back.GridOpacity);
        Assert.Equal(WallKinds.Window, back.Walls[0].Kind);
    }
}

/// <summary>Barrier outlines: mitred corners, T junctions, free ends, and door/window thickness.</summary>
public class BarrierOutlineTests
{
    // 50 px per metre, world origin at (100, 100). A secondary wall is 7.5 px thick (half = 3.75).
    private static readonly FloorplanView View = new(50, new Vector(100, 100), new Size(800, 600));
    private const double H = 3.75;

    private static FloorplanWall Wall(double x1, double y1, double x2, double y2, string kind = WallKinds.Wall,
        string type = "Secondary") =>
        new() { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Kind = kind, BarrierType = type };

    private static Point[] Outline(FloorplanWall w, params FloorplanWall[] all) =>
        FloorplanRenderer.WallOutline(w, all, View)!;

    private static void Near(Point expected, Point actual, double tol = 1e-6)
    {
        Assert.Equal(expected.X, actual.X, tol);
        Assert.Equal(expected.Y, actual.Y, tol);
    }

    private static bool SamePoints(IEnumerable<Point> a, IEnumerable<Point> b) =>
        a.All(p => b.Any(q => Geometry2D.Distance(p, q) < 1e-6)) && b.All(p => a.Any(q => Geometry2D.Distance(p, q) < 1e-6));

    [Fact]
    public void Doors_and_windows_are_thinner_than_walls()
    {
        var wall = FloorplanRenderer.WallThickness(Wall(0, 0, 1, 0), View);
        var door = FloorplanRenderer.WallThickness(Wall(0, 0, 1, 0, WallKinds.Door), View);
        var window = FloorplanRenderer.WallThickness(Wall(0, 0, 1, 0, WallKinds.Window), View);
        Assert.True(door < window && window < wall, $"door {door}, window {window}, wall {wall}");
    }

    [Fact]
    public void A_free_wall_end_gets_a_square_cap_and_a_door_end_is_flat()
    {
        var wall = Outline(Wall(0, 0, 2, 0));
        Assert.Equal(100 - H, wall.Min(p => p.X), 6);
        Assert.Equal(200 + H, wall.Max(p => p.X), 6);
        Assert.Equal(100 - H, wall.Min(p => p.Y), 6);
        Assert.Equal(100 + H, wall.Max(p => p.Y), 6);

        var door = Outline(Wall(0, 0, 2, 0, WallKinds.Door));
        Assert.Equal(100, door.Min(p => p.X), 6);
        Assert.Equal(200, door.Max(p => p.X), 6);
    }

    [Fact]
    public void An_L_corner_is_mitred_with_nothing_sticking_out()
    {
        var a = Wall(0, 0, 4, 0);  // screen (100,100) → (300,100)
        var b = Wall(4, 0, 4, 3);  // screen (300,100) → (300,250)
        var oa = Outline(a, a, b);
        var ob = Outline(b, a, b);

        // The two barriers share the corner points exactly: outer (303.75, 96.25), inner (296.25, 103.75).
        var aEnd = new[] { oa[1], oa[2] };
        var bStart = new[] { ob[0], ob[3] };
        Assert.True(SamePoints(aEnd, bStart), "corner points differ");
        Assert.Contains(aEnd, p => Geometry2D.Distance(p, new Point(300 + H, 100 - H)) < 1e-6);
        Assert.Contains(aEnd, p => Geometry2D.Distance(p, new Point(300 - H, 100 + H)) < 1e-6);

        // Nothing beyond the outer faces of the corner.
        Assert.True(oa.Max(p => p.X) <= 300 + H + 1e-6);
        Assert.True(ob.Min(p => p.Y) >= 100 - H - 1e-6);
    }

    [Fact]
    public void Corners_between_different_thicknesses_still_meet()
    {
        var a = Wall(0, 0, 4, 0, type: "Primary"); // thicker
        var b = Wall(4, 0, 4, 3);
        var oa = Outline(a, a, b);
        var ob = Outline(b, a, b);
        Assert.True(SamePoints(new[] { oa[1], oa[2] }, new[] { ob[0], ob[3] }));
    }

    [Fact]
    public void Angled_corners_are_mitred_too()
    {
        var a = Wall(0, 0, 4, 0);
        var b = Wall(4, 0, 6, 2); // 45°
        Assert.True(SamePoints(new[] { Outline(a, a, b)[1], Outline(a, a, b)[2] },
            new[] { Outline(b, a, b)[0], Outline(b, a, b)[3] }));
    }

    [Fact]
    public void A_T_junction_end_is_trimmed_to_the_centre_line_of_the_wall_it_meets()
    {
        var through = Wall(0, 0, 4, 0);
        var branch = Wall(2, 0, 2, 3); // ends on the middle of the through wall
        var o = Outline(branch, through, branch);
        Assert.Equal(100, o[0].Y, 6);
        Assert.Equal(100, o[3].Y, 6);
        // The through wall is unaffected (square caps at its free ends).
        Assert.Equal(100 - H, Outline(through, through, branch).Min(p => p.X), 6);
    }

    [Fact]
    public void A_door_between_two_walls_butts_flat_against_them()
    {
        var left = Wall(0, 0, 2, 0);
        var door = Wall(2, 0, 3, 0, WallKinds.Door);
        var right = Wall(3, 0, 5, 0);
        var ol = Outline(left, left, door, right);
        var od = Outline(door, left, door, right);
        Assert.Equal(200, ol.Max(p => p.X), 6);
        Assert.Equal(200, od.Min(p => p.X), 6);
        Assert.Equal(250, od.Max(p => p.X), 6);
    }

    [Fact]
    public void Three_barriers_at_one_point_end_flat_at_it()
    {
        var a = Wall(0, 0, 2, 0);
        var b = Wall(2, 0, 4, 0);
        var c = Wall(2, 0, 2, 2);
        Assert.Equal(200, Outline(a, a, b, c).Max(p => p.X), 6);
        Assert.Equal(200, Outline(b, a, b, c).Min(p => p.X), 6);
        Assert.Equal(100, Outline(c, a, b, c).Min(p => p.Y), 6);
    }

    [Fact]
    public void Very_sharp_angles_fall_back_to_a_square_end()
    {
        var a = Wall(0, 0, 4, 0);
        var b = Wall(4, 0, 0, 0.1); // folds back at ~1.4°
        var o = Outline(a, a, b);
        Assert.True(o.Max(p => p.X) <= 300 + 1e-6, "spike past the joint");
    }

    [Fact]
    public void Zero_length_walls_have_no_outline() =>
        Assert.Null(FloorplanRenderer.WallOutline(Wall(1, 1, 1, 1), Array.Empty<FloorplanWall>(), View));

    [Fact]
    public void Convex_hull_drops_interior_points()
    {
        var hull = FloorplanRenderer.ConvexHull(new[]
        {
            new Point(0, 0), new Point(2, 0), new Point(2, 2), new Point(0, 2), new Point(1, 1), new Point(1, 0)
        });
        Assert.Equal(4, hull.Count);
        Assert.DoesNotContain(new Point(1, 1), hull);
    }
}

/// <summary>Drawing with joins, doors, windows and grid opacity.</summary>
public class BarrierAndGridRenderingTests
{
    private static byte[] Pixels(Bitmap bmp)
    {
        var size = bmp.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bmp.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        return buffer;
    }

    private static int CountNear(byte[] px, byte r, byte g, byte b, int tol)
    {
        var count = 0;
        for (var i = 0; i + 3 < px.Length; i += 4)
        {
            bool N(byte x, byte y) => Math.Abs(x - y) <= tol;
            if ((N(px[i], b) && N(px[i + 1], g) && N(px[i + 2], r)) || (N(px[i], r) && N(px[i + 1], g) && N(px[i + 2], b)))
                count++;
        }

        return count;
    }

    private static FloorplanModel Room()
    {
        var m = new FloorplanModel();
        m.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0 });
        m.Walls.Add(new FloorplanWall { X1 = 6, Y1 = 0, X2 = 6, Y2 = 4 });
        m.Walls.Add(new FloorplanWall { X1 = 6, Y1 = 4, X2 = 0, Y2 = 4, BarrierType = "Primary" });
        m.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 4, X2 = 0, Y2 = 0 });
        m.Walls.Add(new FloorplanWall { X1 = 2, Y1 = 0, X2 = 3, Y2 = 0, Kind = WallKinds.Door });
        m.Walls.Add(new FloorplanWall { X1 = 6, Y1 = 1, X2 = 6, Y2 = 3, Kind = WallKinds.Window });
        m.Walls.Add(new FloorplanWall { X1 = 3, Y1 = 0, X2 = 3, Y2 = 4 }); // a partition (T at both ends)
        m.Walls.Add(new FloorplanWall { X1 = 3, Y1 = 2, X2 = 6, Y2 = 2 }); // T into the partition, then window
        return m;
    }

    [AvaloniaFact]
    public void Rooms_with_joins_doors_and_windows_render()
    {
        using var bmp = FloorplanRenderer.RenderToBitmap(Room(), null, 900, 600);
        Assert.NotNull(bmp);
        Assert.NotNull(ExportService.RenderFloorplanPng(Room(), null, showGrid: true, 900, 600));
    }

    [AvaloniaFact]
    public void Grid_opacity_fades_the_grid()
    {
        var m = Room();
        using var full = FloorplanRenderer.RenderToBitmap(m, null, 600, 400, showGrid: true)!;
        var solid = CountNear(Pixels(full), 0xF2, 0xF2, 0xF2, 1);

        m.GridOpacity = 0.2;
        using var faded = FloorplanRenderer.RenderToBitmap(m, null, 600, 400, showGrid: true)!;
        var light = CountNear(Pixels(faded), 0xF2, 0xF2, 0xF2, 1);
        Assert.True(solid > 2000, $"only {solid} grid pixels");
        Assert.True(light < solid / 10, $"{light} of {solid} grid pixels left at 20 % opacity");
    }

    [AvaloniaTheory]
    [InlineData(0.001)]
    [InlineData(0.01)]
    [InlineData(0.3)]
    [InlineData(5)]
    [InlineData(0)]
    [InlineData(-1)]
    public void Any_grid_size_renders(double size)
    {
        var m = Room();
        m.GridSize = size;
        using var bmp = FloorplanRenderer.RenderToBitmap(m, null, 600, 400, showGrid: true);
        Assert.NotNull(bmp);
    }
}

/// <summary>Zooming the editor canvas and the grid / tool commands.</summary>
public class ZoomAndGridCommandTests
{
    private static (FloorplanCanvas Canvas, Window Window) ShowCanvas()
    {
        var canvas = new FloorplanCanvas { Model = new FloorplanModel() };
        var window = new Window { Width = 800, Height = 600, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (canvas, window);
    }

    [AvaloniaFact]
    public void Zoom_in_and_out_within_limits()
    {
        var (canvas, window) = ShowCanvas();
        try
        {
            var start = canvas.Scale;
            canvas.ZoomIn();
            Assert.Equal(start * 1.5, canvas.Scale, 6);
            Assert.Equal(Math.Round(canvas.Scale / FloorplanCanvas.DefaultScale * 100, 1), canvas.ZoomPercent);

            for (var i = 0; i < 60; i++) canvas.ZoomIn();
            Assert.Equal(FloorplanCanvas.MaxScale, canvas.Scale);
            Assert.Equal(10000, canvas.ZoomPercent); // 4000 px/m = 10 000 %

            for (var i = 0; i < 60; i++) canvas.ZoomOut();
            Assert.Equal(FloorplanCanvas.MinScale, canvas.Scale);

            canvas.SetZoomPercent(100);
            Assert.Equal(FloorplanCanvas.DefaultScale, canvas.Scale, 6);
            Assert.Equal(100, canvas.ZoomPercent);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Zooming_keeps_the_anchor_point_still()
    {
        var (canvas, window) = ShowCanvas();
        try
        {
            var model = canvas.Model!;
            model.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 1, Y2 = 0 });
            var world = new Point(1, 0);
            var startScale = canvas.Scale;

            var anchor = canvas.WorldToScreen(world);
            canvas.ZoomBy(3, anchor);
            Assert.Equal(anchor.X, canvas.WorldToScreen(world).X, 6);
            Assert.Equal(anchor.Y, canvas.WorldToScreen(world).Y, 6);

            canvas.ZoomBy(1 / 3.0, anchor);
            Assert.Equal(startScale, canvas.Scale, 6);
            Assert.Equal(anchor.X, canvas.WorldToScreen(world).X, 6);

            var other = new Point(400, 300);
            var worldUnderOther = new Point((other.X - canvas.WorldToScreen(new Point(0, 0)).X) / canvas.Scale,
                (other.Y - canvas.WorldToScreen(new Point(0, 0)).Y) / canvas.Scale);
            canvas.ZoomBy(2.5, other);
            Assert.Equal(other.X, canvas.WorldToScreen(worldUnderOther).X, 6);
            Assert.Equal(other.Y, canvas.WorldToScreen(worldUnderOther).Y, 6);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Fit_after_zooming_restores_a_sensible_scale()
    {
        var (canvas, window) = ShowCanvas();
        try
        {
            for (var i = 0; i < 30; i++) canvas.ZoomIn();
            canvas.ZoomToFit();
            // With nothing drawn the default 12 × 8 m area, plus 1 m all round, fills the canvas.
            var size = canvas.Bounds.Size;
            Assert.Equal(Math.Min(size.Width / 14, size.Height / 10), canvas.Scale, 6);

            // A long wall is fitted by its length, and both ends are on screen.
            canvas.Model!.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 40, Y2 = 0 });
            for (var i = 0; i < 30; i++) canvas.ZoomIn();
            canvas.ZoomToFit();
            Assert.Equal(Math.Min(size.Width / 42, size.Height / 2), canvas.Scale, 6);
            Assert.InRange(canvas.WorldToScreen(new Point(0, 0)).X, 0, size.Width);
            Assert.InRange(canvas.WorldToScreen(new Point(40, 0)).X, 0, size.Width);
        }
        finally
        {
            window.Close();
        }
    }

    private static ShieldingDesignEditorViewModel Vm() =>
        new(ShieldingEditorMode.Create, new Sites { Name = "S" }, new Units { id = 1, Modality = Modalities.XRayRoom },
            null, new DialogManager());

    [AvaloniaFact]
    public void Grid_size_presets_set_the_snap_size_and_turn_snapping_on()
    {
        var vm = Vm();
        vm.SnapToGrid = false;
        vm.SetGridSizeCommand.Execute("0.05");
        Assert.Equal(0.05, vm.Floorplan.GridSize);
        Assert.True(vm.SnapToGrid);

        vm.SetGridSizeCommand.Execute("abc");
        vm.SetGridSizeCommand.Execute("-1");
        vm.SetGridSizeCommand.Execute("0");
        Assert.Equal(0.05, vm.Floorplan.GridSize);
    }

    [AvaloniaFact]
    public void Door_and_window_tools()
    {
        var vm = Vm();
        vm.SetToolCommand.Execute("Door");
        Assert.True(vm.IsDoorTool);
        Assert.Contains("door", vm.ToolHint);
        vm.SetToolCommand.Execute("Window");
        Assert.True(vm.IsWindowTool);
        Assert.False(vm.IsDoorTool);
        Assert.Equal(WallKinds.All, vm.WallKindOptions);
    }
}
