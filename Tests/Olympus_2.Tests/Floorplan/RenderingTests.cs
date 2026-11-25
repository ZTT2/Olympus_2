using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Tests.Floorplan;

/// <summary>Drawing code, run on Avalonia's headless platform with real Skia rendering.</summary>
public class RenderingTests
{
    private static FloorplanModel Room()
    {
        var m = new FloorplanModel();
        m.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North", Thickness = "1/16 in" });
        m.Walls.Add(new FloorplanWall { X1 = 6, Y1 = 0, X2 = 6, Y2 = 4, Name = "East", BarrierType = "Primary" });
        m.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 6, Height = 3, Name = "Corridor" });
        m.Sources.Add(new FloorplanSource { X = 3, Y = 2 });
        return m;
    }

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

    /// <summary>Number of pixels close to the colour (checks both BGRA and RGBA layouts).</summary>
    private static int CountNear(byte[] px, byte r, byte g, byte b, int tol = 12)
    {
        var count = 0;
        for (var i = 0; i + 3 < px.Length; i += 4)
        {
            bool Near(byte x, byte y) => Math.Abs(x - y) <= tol;
            if ((Near(px[i], b) && Near(px[i + 1], g) && Near(px[i + 2], r)) ||
                (Near(px[i], r) && Near(px[i + 1], g) && Near(px[i + 2], b)))
                count++;
        }

        return count;
    }

    private static bool HasPixelNear(byte[] px, byte r, byte g, byte b, int tol = 12)
    {
        bool Near(byte x, byte y) => Math.Abs(x - y) <= tol;
        for (var i = 0; i + 3 < px.Length; i += 4)
        {
            if ((Near(px[i], b) && Near(px[i + 1], g) && Near(px[i + 2], r)) ||
                (Near(px[i], r) && Near(px[i + 1], g) && Near(px[i + 2], b)))
                return true;
        }

        return false;
    }

    [Fact]
    public void Nothing_to_draw_gives_no_bitmap() =>
        Assert.Null(FloorplanRenderer.RenderToBitmap(new FloorplanModel(), null));

    /// <summary>A room with a source, drawn with the print palette (no zones, grid off), distance lines on or off.</summary>
    private static byte[] DrawnWith(bool showDistances)
    {
        var m = new FloorplanModel();
        m.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" });
        m.Walls.Add(new FloorplanWall { X1 = 6, Y1 = 0, X2 = 6, Y2 = 4, Name = "East" });
        m.Sources.Add(new FloorplanSource { X = 3, Y = 2 });
        using var bmp = new RenderTargetBitmap(new PixelSize(600, 400), new Vector(96, 96));
        using (var ctx = bmp.CreateDrawingContext())
            FloorplanRenderer.Render(ctx, m, new FloorplanView(60, new Vector(60, 60), new Size(600, 400)),
                FloorplanPalette.Print, null, null, showDistances, readOnly: true, drawGrid: false);
        return Pixels(bmp);
    }

    [AvaloniaFact]
    public void Distance_lines_are_drawn_only_when_ShowDistances_is_on()
    {
        var on = DrawnWith(true);
        var off = DrawnWith(false);

        Assert.NotEqual(on, off);
        var changed = on.Zip(off, (x, y) => x != y).Count(d => d) / 4;               // pixels the lines and "d = …" tags add
        Assert.True(changed > 200, $"only about {changed} pixels differ");
    }

    [AvaloniaFact]
    public void Renders_a_png_at_the_requested_size()
    {
        using var bmp = FloorplanRenderer.RenderToBitmap(Room(), null, 1200, 800);
        Assert.NotNull(bmp);
        Assert.Equal(new PixelSize(1200, 800), bmp!.PixelSize);

        var png = ExportService.RenderFloorplanPng(Room(), null, showGrid: true, 600, 400);
        Assert.NotNull(png);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png!.Take(4).ToArray());
    }

    [AvaloniaFact]
    public void Grid_lines_can_be_turned_off()
    {
        // The print grid colour (#F2F2F2) covers many pixels only when the grid is drawn
        // (a few can still appear on anti-aliased edges).
        using var a = FloorplanRenderer.RenderToBitmap(Room(), null, 600, 400, showGrid: true)!;
        using var b = FloorplanRenderer.RenderToBitmap(Room(), null, 600, 400, showGrid: false)!;
        var gridPixels = CountNear(Pixels(a), 0xF2, 0xF2, 0xF2, 1);
        Assert.True(gridPixels > 2000, $"only {gridPixels} grid pixels");
        Assert.True(CountNear(Pixels(b), 0xF2, 0xF2, 0xF2, 1) < gridPixels / 10);
    }

    [AvaloniaFact]
    public void Wall_and_zone_colours_are_drawn()
    {
        var m = Room();
        using (var plain = FloorplanRenderer.RenderToBitmap(m, null, 900, 600, showGrid: false)!)
            Assert.False(HasPixelNear(Pixels(plain), 0xE5, 0x48, 0x4D));

        m.Walls[0].Color = "#E5484D";
        m.Zones[0].Color = "#3E63DD";
        using var coloured = FloorplanRenderer.RenderToBitmap(m, null, 900, 600, showGrid: false)!;
        var px = Pixels(coloured);
        Assert.True(HasPixelNear(px, 0xE5, 0x48, 0x4D), "wall colour missing");
        Assert.True(HasPixelNear(px, 0x3E, 0x63, 0xDD), "zone border colour missing");
    }

    [AvaloniaFact]
    public void Every_symbol_text_box_and_image_renders_in_any_orientation()
    {
        var m = Room();
        var x = 0.5;
        foreach (var s in FloorplanSymbols.All)
        {
            foreach (var rotation in new[] { 0.0, 45, 90, 270 })
            {
                m.Items.Add(new FloorplanItem
                {
                    Kind = s.Kind, X = x, Y = 1 + rotation / 100, Width = s.Width, Height = s.Height, Rotation = rotation,
                    Mirrored = rotation > 45, Label = s.Name, Text = "Hello", ImagePath = "Shielding/missing.png"
                });
            }

            x += 0.4;
        }

        using var bmp = FloorplanRenderer.RenderToBitmap(m, null, 1600, 1000);
        Assert.NotNull(bmp);
    }

    [AvaloniaFact]
    public void Every_symbol_draws_something_in_its_own_colour()
    {
        foreach (var s in FloorplanSymbols.All.Where(s => s.Kind is not (FloorplanSymbols.Text or FloorplanSymbols.Image)))
        {
            var m = new FloorplanModel();
            m.Items.Add(new FloorplanItem { Kind = s.Kind, X = 2, Y = 1.5, Width = s.Width, Height = s.Height, Color = "#30A46C" });
            using var bmp = FloorplanRenderer.RenderToBitmap(m, null, 600, 450, showGrid: false)!;
            Assert.True(HasPixelNear(Pixels(bmp), 0x30, 0xA4, 0x6C), $"{s.Name} drew nothing");
        }
    }

    [Fact]
    public void Item_handles_follow_rotation()
    {
        var view = new FloorplanView(100, new Vector(0, 0), new Size(1000, 1000));
        var item = new FloorplanItem { X = 2, Y = 2, Width = 2, Height = 1 };

        Assert.Equal(new Point(300, 250), FloorplanItemRenderer.ResizeHandle(item, view));
        Assert.Equal(new Point(200, 150 - FloorplanItemRenderer.RotateHandleOffset), FloorplanItemRenderer.RotateHandle(item, view));

        item.Rotation = 90; // the item's "up" now points right
        var rotate = FloorplanItemRenderer.RotateHandle(item, view);
        Assert.Equal(250 + FloorplanItemRenderer.RotateHandleOffset, rotate.X, 6);
        Assert.Equal(200, rotate.Y, 6);
    }

    [Fact]
    public void Rotate_by_wraps_into_0_to_360()
    {
        var item = new FloorplanItem { Rotation = 350 };
        FloorplanCanvas.RotateBy(item, 20);
        Assert.Equal(10, item.Rotation, 9);
        FloorplanCanvas.RotateBy(item, -90);
        Assert.Equal(280, item.Rotation, 9);
    }
}

public class WallLabelGeometryTests
{
    private static readonly FloorplanView View = new(50, new Vector(100, 100), new Size(1000, 1000));

    [AvaloniaFact]
    public void Default_label_sits_beside_the_wall()
    {
        var w = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North" };
        var g = FloorplanRenderer.WallLabel(w, View);
        var t = FloorplanRenderer.WallThickness(w, View);

        Assert.Equal(200, g.Center.X, 6);                // above the wall midpoint (200, 100)…
        Assert.Equal(100 + t / 2 + 12, g.Center.Y, 6);   // …offset along its normal
        Assert.Equal(0, g.Angle);
        Assert.Equal("North", g.Text);
        Assert.True(g.Size.Width > g.Size.Height);
    }

    [Fact]
    public void Label_text_includes_the_existing_shielding()
    {
        var w = new FloorplanWall { Name = "East", Thickness = "1/16 in", Material = "Lead" };
        Assert.Equal("East  (1/16 in Lead)", FloorplanRenderer.WallLabelText(w));
        Assert.Equal("Barrier", FloorplanRenderer.WallLabelText(new FloorplanWall { Name = null }));
    }

    [AvaloniaFact]
    public void Moved_and_rotated_labels_use_their_offset_and_angle()
    {
        var w = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North", LabelOffsetX = 1, LabelOffsetY = -1, LabelRotation = 90 };
        var g = FloorplanRenderer.WallLabel(w, View);
        Assert.Equal(new Point(250, 50), g.Center); // midpoint (2,0) + (1,-1) m at 50 px/m
        Assert.Equal(90, g.Angle);

        // Moving the wall moves its label with it.
        w.X1 += 2;
        w.X2 += 2;
        Assert.Equal(new Point(350, 50), FloorplanRenderer.WallLabel(w, View).Center);
    }

    [AvaloniaFact]
    public void Hit_testing_respects_the_label_rotation()
    {
        var w = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "A long barrier name", LabelOffsetX = 0, LabelOffsetY = -2 };
        var g = FloorplanRenderer.WallLabel(w, View);
        var alongText = new Point(g.Center.X + g.Size.Width / 2 - 4, g.Center.Y);
        Assert.True(FloorplanRenderer.LabelContains(g, g.Center));
        Assert.True(FloorplanRenderer.LabelContains(g, alongText));
        Assert.False(FloorplanRenderer.LabelContains(g, new Point(g.Center.X, g.Center.Y + 40)));

        w.LabelRotation = 90; // the text now runs downwards
        g = FloorplanRenderer.WallLabel(w, View);
        Assert.False(FloorplanRenderer.LabelContains(g, alongText));
        Assert.True(FloorplanRenderer.LabelContains(g, new Point(g.Center.X, g.Center.Y + g.Size.Width / 2 - 4)));
    }

    [AvaloniaFact]
    public void Rotate_handle_sits_above_the_label()
    {
        var w = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, LabelOffsetX = 0, LabelOffsetY = -2 };
        var g = FloorplanRenderer.WallLabel(w, View);
        var h = FloorplanRenderer.LabelRotateHandle(g);
        Assert.Equal(g.Center.X, h.X, 6);
        Assert.Equal(g.Center.Y - g.Size.Height / 2 - 14, h.Y, 6);
    }

    [Fact]
    public void Vector_rotation_is_clockwise_on_screen()
    {
        var v = FloorplanRenderer.Rotate(new Vector(1, 0), 90);
        Assert.Equal(0, v.X, 9);
        Assert.Equal(1, v.Y, 9); // screen y points down
    }

    [Fact]
    public void Wall_thickness_is_clamped()
    {
        Assert.Equal(4, FloorplanRenderer.WallThickness(new FloorplanWall(), new FloorplanView(5, default, default)));
        Assert.Equal(18, FloorplanRenderer.WallThickness(new FloorplanWall(), new FloorplanView(500, default, default)));
        Assert.Equal(6, FloorplanRenderer.WallThickness(new FloorplanWall { BarrierType = "Primary" }, new FloorplanView(5, default, default)));
    }
}

public class TextBoxTests
{
    [AvaloniaFact]
    public void Text_box_height_follows_its_text_and_keeps_its_top_edge()
    {
        var box = new FloorplanItem { Kind = FloorplanSymbols.Text, X = 5, Y = 5, Width = 3, Height = 0.5, AutoFit = true };
        box.Text = "One line";
        var oneLine = box.Height;
        var top = box.Y - box.Height / 2;

        box.Text = "Line one\nLine two\nLine three";
        Assert.True(box.Height > oneLine * 2);
        Assert.Equal(top, box.Y - box.Height / 2, 2);

        var threeLines = box.Height;
        box.Width = 0.8; // narrower → wraps onto more lines
        Assert.True(box.Height > threeLines);

        box.FontSize = 0.1;
        Assert.True(box.Height < threeLines);
    }

    [AvaloniaFact]
    public void Loaded_text_boxes_are_not_resized_until_edited()
    {
        var box = new FloorplanItem { Kind = FloorplanSymbols.Text, Width = 3, Height = 2.5 };
        box.Text = "short";
        Assert.Equal(2.5, box.Height); // AutoFit is off for items read from a saved design
    }

    [AvaloniaFact]
    public void Symbols_are_never_auto_fitted()
    {
        var desk = new FloorplanItem { Kind = FloorplanSymbols.Desk, Width = 1.5, Height = 0.75, AutoFit = true };
        desk.Width = 2;
        Assert.Equal(0.75, desk.Height);
    }
}

public class ImageServiceTests
{
    [AvaloniaFact]
    public void Saving_over_an_existing_file_replaces_it_and_leaves_no_temp_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-savepng-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var first = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(20, 10));
            using var second = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(40, 30));
            ImageService.SavePng(first, folder, "pic");
            ImageService.SavePng(second, folder, "pic");

            var file = Assert.Single(Directory.GetFiles(folder));
            Assert.Equal("pic.png", Path.GetFileName(file));
            using var loaded = new Avalonia.Media.Imaging.Bitmap(file);
            Assert.Equal(new PixelSize(40, 30), loaded.PixelSize);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public void A_failed_save_throws_and_leaves_no_temp_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-savepng-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "pic.png"));   // a folder where the file should go: the move fails
            using var bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(20, 10));

            Assert.ThrowsAny<Exception>(() => ImageService.SavePng(bmp, folder, "pic"));

            Assert.Empty(Directory.GetFiles(folder));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public void Saves_png_assets_with_portable_paths_and_loads_them_back()
    {
        var m = new FloorplanModel();
        m.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 3, Y2 = 0 });
        using var bmp = FloorplanRenderer.RenderToBitmap(m, null, 300, 200)!;

        var name = $"test_{Guid.NewGuid():N}";
        var stored = ImageService.SavePng(bmp, GlobalConfig.assetPath_Shielding, name);
        Assert.Equal($"Shielding/{name}.png", stored);

        using var loaded = ImageService.TryLoad(stored);
        Assert.NotNull(loaded);
        Assert.Equal(new PixelSize(300, 200), loaded!.PixelSize);
    }

    [AvaloniaFact]
    public void Missing_images_load_as_null()
    {
        Assert.Null(ImageService.TryLoad(null));
        Assert.Null(ImageService.TryLoad("Shielding/nope.png"));
    }

    [Fact]
    public void Png_conversion_handles_null() => Assert.Null(ExportService.ToPng(null));
}
