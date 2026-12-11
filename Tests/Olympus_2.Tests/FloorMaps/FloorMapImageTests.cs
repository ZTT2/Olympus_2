using Olympus_2.Models.FloorMaps;

namespace Olympus_2.Tests.FloorMaps;

/// <summary>The pure drawing work of floor maps: Simplify, the view transform, Find Room and the wall trace.</summary>
public class FloorMapImageTests
{
    /// <summary>A white sheet with one closed room: black walls 3 px thick from (20, 20) to (120, 90), plus a stray line outside.</summary>
    internal static MapBitmap Room(int width = 200, int height = 120)
    {
        var image = MapBitmap.Blank(width, height);
        void Ink(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            var i = (y * width + x) * 4;
            image.Bgra[i] = image.Bgra[i + 1] = image.Bgra[i + 2] = 0;
        }

        for (var t = 0; t < 3; t++)
        {
            for (var x = 20; x <= 120; x++)
            {
                Ink(x, 20 + t);
                Ink(x, 90 - t);
            }

            for (var y = 20; y <= 90; y++)
            {
                Ink(20 + t, y);
                Ink(120 - t, y);
            }
        }

        return image;
    }

    private static byte Grey(MapBitmap image, int x, int y) => image.Bgra[(y * image.Width + x) * 4];

    [Fact]
    public void The_view_transform_round_trips_through_straighten_crop_and_turns()
    {
        var adjustments = new FloorMapAdjustments { Angle = 2.5, Crop = new MapRect(0.1, 0.2, 0.7, 0.6), QuarterTurns = 1 };
        var transform = new FloorMapTransform(400, 200, adjustments);
        Assert.Equal(0.6 * 200, transform.ViewWidth, 6);   // one turn swaps the sides
        Assert.Equal(0.7 * 400, transform.ViewHeight, 6);
        foreach (var p in new[] { new MapPoint(0.3, 0.4), new MapPoint(0.5, 0.5), new MapPoint(0.75, 0.6) })
        {
            var back = transform.ToOriginal(transform.ToView(p));
            Assert.Equal(p.X, back.X, 9);
            Assert.Equal(p.Y, back.Y, 9);
        }

        var plain = new FloorMapTransform(400, 200, FloorMapAdjustments.None);
        Assert.Equal(new ViewPoint(100, 50), plain.ToView(new MapPoint(0.25, 0.25)));
        var turned = new FloorMapTransform(400, 200, new FloorMapAdjustments { QuarterTurns = 1 });
        Assert.Equal(new ViewPoint(200, 0), turned.ToView(new MapPoint(0, 0)));   // top-left goes top-right
    }

    [Fact]
    public void Simplify_renders_grayscale_clean_up_dark_friendly_fade_and_blank_out()
    {
        var room = Room();
        var original = FloorMapImage.Render(room, FloorMapAdjustments.None);
        Assert.Equal((200, 120), (original.Width, original.Height));
        Assert.Equal(0, Grey(original, 70, 21));

        var cleaned = FloorMapImage.Render(room, new FloorMapAdjustments { CleanUp = true, DarkFriendly = true });
        Assert.Equal(255, Grey(cleaned, 70, 21));   // walls light on a dark ground
        Assert.Equal(0, Grey(cleaned, 70, 50));

        var faded = FloorMapImage.Render(room, new FloorMapAdjustments { Fade = 50 });
        Assert.InRange(Grey(faded, 70, 21), 100, 155);

        var blanked = FloorMapImage.Render(room, new FloorMapAdjustments { Blanks = new[] { new MapRect(0, 0, 1, 0.5) } });
        Assert.Equal(255, Grey(blanked, 70, 21));   // the top wall is blanked
        Assert.Equal(0, Grey(blanked, 70, 89));

        var cropped = FloorMapImage.Render(room, new FloorMapAdjustments { Crop = new MapRect(0, 0, 0.5, 0.5), QuarterTurns = 1 });
        Assert.Equal((60, 100), (cropped.Width, cropped.Height));
    }

    [Fact]
    public void Shrink_keeps_the_shape_and_a_long_side_within_the_limit()
    {
        var small = FloorMapImage.Shrink(Room(400, 240), 100);
        Assert.Equal((100, 60), (small.Width, small.Height));
        var room = Room();
        Assert.Same(room, FloorMapImage.Shrink(room, 1000));
    }

    [Fact]
    public void Find_room_outlines_a_closed_room_and_refuses_walls_and_open_space()
    {
        var room = Room();
        var fill = FloorMapImage.FindRoom(room, new ViewPoint(70, 55));
        Assert.Null(fill.Problem);
        var outline = fill.Outline!.Select(p => new MapPoint(p.X / 200, p.Y / 120)).ToList();
        Assert.InRange(outline.Count, 4, 12);
        Assert.True(FloorMapGeometry.Contains(outline, new MapPoint(0.35, 0.45)));
        Assert.False(FloorMapGeometry.Contains(outline, new MapPoint(0.8, 0.9)));
        Assert.InRange(outline.Min(p => p.X) * 200, 18, 30);
        Assert.InRange(outline.Max(p => p.X) * 200, 110, 122);

        Assert.NotNull(FloorMapImage.FindRoom(room, new ViewPoint(20, 50)).Problem);    // on the wall
        Assert.NotNull(FloorMapImage.FindRoom(room, new ViewPoint(170, 110)).Problem);  // outside, reaches the edge
    }

    [Fact]
    public void Trace_walls_finds_the_four_walls_of_the_room()
    {
        var walls = FloorMapImage.TraceWalls(Room());
        Assert.Contains(walls, w => Math.Abs(w.A.Y - w.B.Y) < 0.1 && Math.Abs(w.A.Y - 21) < 3 && Math.Abs(w.B.X - w.A.X) > 90);
        Assert.Contains(walls, w => Math.Abs(w.A.X - w.B.X) < 0.1 && Math.Abs(w.A.X - 21) < 3 && Math.Abs(w.B.Y - w.A.Y) > 60);
        Assert.InRange(walls.Count, 4, 8);
    }

    [Fact]
    public void Geometry_contains_centre_and_area()
    {
        var square = FloorMapGeometry.Corners(new MapRect(0.2, 0.2, 0.4, 0.4));
        Assert.True(FloorMapGeometry.Contains(square, new MapPoint(0.4, 0.4)));
        Assert.False(FloorMapGeometry.Contains(square, new MapPoint(0.1, 0.4)));
        var centre = FloorMapGeometry.Centre(square);
        Assert.Equal(0.4, centre.X, 9);
        Assert.Equal(0.4, centre.Y, 9);
        // 0.4 × 1000 px by 0.4 × 500 px at 0.01 m/px: 4 m × 2 m.
        Assert.Equal(8, FloorMapGeometry.AreaSquareMetres(square, 1000, 500, 0.01), 6);
    }
}
