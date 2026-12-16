using Olympus_2.Services.Maps;

namespace Olympus_2.Tests.Maps;

/// <summary>The Site Map's view: zoom with fractions about a point, the fit when the size is known, and positions on the way.</summary>
public class MapViewportTests
{
    private static readonly (double Latitude, double Longitude)[] FarApart =
        [(61.2181, -149.9003), (47.6062, -122.3321), (25.7617, -80.1918), (13.4443, 144.7937)];   // Anchorage, Seattle, Miami, Guam

    [Theory]
    [InlineData(0.6)]
    [InlineData(0.013)]
    [InlineData(-1.37)]
    [InlineData(3)]
    public void Any_zoom_step_keeps_the_place_under_the_pointer_still(double steps)
    {
        var viewport = new MapViewport(47, -122, 7.3);
        viewport.SetSize(900, 600);
        var under = viewport.PlaceAt(731, 88, 900, 600);

        Assert.True(viewport.ZoomAt(steps, 731, 88, 900, 600));

        Assert.Equal(7.3 + steps, viewport.Zoom, 9);
        var after = viewport.ScreenOf(under.Latitude, under.Longitude, 900, 600);
        Assert.Equal(731, after.X, 5);
        Assert.Equal(88, after.Y, 5);
    }

    [Fact]
    public void Many_small_steps_of_a_touchpad_add_up_to_the_same_view_as_one_step()
    {
        var small = new MapViewport(47, -122, 6);
        var one = new MapViewport(47, -122, 6);
        for (var i = 0; i < 50; i++) small.ZoomAt(0.02, 200, 150, 900, 600);
        one.ZoomAt(1, 200, 150, 900, 600);

        Assert.Equal(one.Zoom, small.Zoom, 9);
        Assert.Equal(one.Latitude, small.Latitude, 7);
        Assert.Equal(one.Longitude, small.Longitude, 7);
    }

    [Fact]
    public void The_fit_waits_for_the_size_and_shows_every_pin_with_a_margin_even_far_ones()
    {
        var viewport = new MapViewport();
        viewport.FitPoints(FarApart);
        Assert.Equal(4, viewport.Zoom);   // no size yet: nothing to fit in

        viewport.SetSize(1300, 800);

        Assert.True(viewport.IsFitted);
        AssertInView(viewport, FarApart, 40);
    }

    [Fact]
    public void A_larger_window_fits_again_until_the_user_moves_the_map()
    {
        var viewport = new MapViewport();
        viewport.SetSize(700, 400);
        viewport.FitPoints(FarApart[..3]);
        var small = viewport.Zoom;

        viewport.SetSize(1400, 800);
        Assert.True(viewport.Zoom > small);
        AssertInView(viewport, FarApart[..3], 40);

        viewport.PanBy(10, 0);
        Assert.False(viewport.IsFitted);
        var kept = viewport.Position;
        viewport.SetSize(700, 400);
        Assert.Equal(kept, viewport.Position);
    }

    [Fact]
    public void A_single_site_and_sites_at_one_place_stop_at_the_largest_zoom_of_a_fit()
    {
        var viewport = new MapViewport();
        viewport.SetSize(1300, 800);
        viewport.FitPoints([(47.6, -122.3)]);
        Assert.Equal(WebMercator.MaxFitZoom, viewport.Zoom);
        viewport.FitPoints([(47.6, -122.3), (47.6, -122.3)]);
        Assert.Equal(WebMercator.MaxFitZoom, viewport.Zoom);
        Assert.Equal(47.6, viewport.Latitude, 6);
    }

    [Fact]
    public void Sites_on_both_sides_of_the_date_line_fit_the_short_way_round()
    {
        (double, double)[] points = [(52.0, 178.0), (51.9, -176.6)];   // the Aleutians
        var viewport = new MapViewport();
        viewport.SetSize(1000, 600);
        viewport.FitPoints(points);

        Assert.True(viewport.Zoom > 6);
        AssertInView(viewport, points, 40);
    }

    [Theory]
    [InlineData(-30, 175, 800, -174)]
    [InlineData(0, -179, 0, 170)]
    public void A_click_past_the_edge_of_the_world_gives_a_longitude_in_range(double latitude, double centre, double x, double about)
    {
        var viewport = new MapViewport(latitude, centre, 5.6757);   // 800 pixels are about 22 degrees
        viewport.SetSize(800, 400);
        var place = viewport.PlaceAt(x, 200, 800, 400);
        Assert.InRange(place.Longitude, about - 1, about + 1);
        Assert.Equal(latitude, place.Latitude, 6);
    }

    [Fact]
    public void The_way_between_two_positions_starts_and_ends_at_them()
    {
        var from = new MapPosition(40, -100, 4);
        var to = new MapPosition(47, -122, 10);
        Assert.Equal(from, MapViewport.Between(from, to, 0));
        Assert.Equal(to, MapViewport.Between(from, to, 1));
        var middle = MapViewport.Between(from, to, 0.5);
        Assert.Equal(7, middle.Zoom, 9);
        // The zoom takes most of the way: half way through, the target is already in view.
        var (x, _) = new MapViewport(middle.Latitude, middle.Longitude, middle.Zoom).ScreenOf(47, -122, 1000, 600);
        Assert.InRange(x, 0, 1000);
    }

    [Theory]
    [InlineData(5.0, 5, 256)]
    [InlineData(5.4, 5, 337.79)]
    [InlineData(5.5, 6, 181.02)]
    [InlineData(5.9, 6, 238.86)]
    public void Between_levels_the_tiles_of_the_nearest_one_are_drawn_larger_or_smaller_without_gaps(double zoom, int level, double size)
    {
        var tiles = WebMercator.VisibleTiles(WebMercator.ToPixel(47, -122, zoom), zoom, 1300, 800).ToList();
        Assert.All(tiles, t => Assert.Equal(level, t.Tile.Zoom));
        Assert.All(tiles, t => Assert.Equal(size, t.Size, 2));
        Assert.True(tiles.Min(t => t.Left) <= 0 && tiles.Max(t => t.Left + t.Size) >= 1300);
        Assert.True(tiles.Min(t => t.Top) <= 0 && tiles.Max(t => t.Top + t.Size) >= 800);
        Assert.All(tiles, t => Assert.True(t.Left < 1300 && t.Top < 800 && t.Left + t.Size > 0 && t.Top + t.Size > 0));   // none out of view
    }

    private static void AssertInView(MapViewport viewport, IEnumerable<(double Latitude, double Longitude)> points, double margin)
    {
        foreach (var (latitude, longitude) in points)
        {
            var (x, y) = viewport.ScreenOf(latitude, longitude, viewport.Width, viewport.Height);
            Assert.InRange(x, margin, viewport.Width - margin);
            Assert.InRange(y, margin, viewport.Height - margin);
        }
    }
}
