using Olympus_2.Services.Maps;

namespace Olympus_2.Tests.Maps;

/// <summary>The Site Map's Web Mercator maths: degrees to pixels and tiles, the tiles a view needs, fitting, panning and zooming.</summary>
public class WebMercatorTests
{
    [Fact]
    public void The_origin_is_the_middle_of_the_world()
    {
        var p = WebMercator.ToPixel(0, 0, 0);
        Assert.Equal(128, p.X, 6);
        Assert.Equal(128, p.Y, 6);
        Assert.Equal(1024, WebMercator.WorldSize(2));
        Assert.Equal(4, WebMercator.TileCount(2));
    }

    [Theory]
    [InlineData(40.7128, -74.006, 10, 301, 385)]   // New York
    [InlineData(51.5074, -0.1278, 12, 2046, 1362)] // London
    [InlineData(89.9, 179.9, 3, 7, 0)]             // beyond the Mercator edge: clamped into the last tile
    public void A_place_falls_in_the_tile_the_OpenStreetMap_scheme_gives(double lat, double lon, int zoom, int x, int y)
    {
        Assert.Equal(new TileId(zoom, x, y), WebMercator.TileOf(lat, lon, zoom));
    }

    [Theory]
    [InlineData(40.7128, -74.006, 10)]
    [InlineData(-33.8688, 151.2093, 7)]
    [InlineData(0, 0, 2)]
    public void Pixels_go_back_to_the_same_degrees(double lat, double lon, int zoom)
    {
        var (backLat, backLon) = WebMercator.ToLatLon(WebMercator.ToPixel(lat, lon, zoom), zoom);
        Assert.Equal(lat, backLat, 9);
        Assert.Equal(lon, backLon, 9);
    }

    [Fact]
    public void A_view_asks_only_for_the_tiles_it_shows()
    {
        // A 512 × 256 view centred on a tile corner at zoom 3: one column either side, half a row above and below.
        var tiles = WebMercator.VisibleTiles(new MapPoint(1024, 1024), 3, 512, 256).ToList();
        Assert.Equal(4, tiles.Count);
        Assert.Contains(tiles, t => t.Tile == new TileId(3, 3, 3) && t.Left == 0 && t.Top == -128);
        Assert.Contains(tiles, t => t.Tile == new TileId(3, 4, 4) && t.Left == 256 && t.Top == 128);
        Assert.Empty(WebMercator.VisibleTiles(new MapPoint(0, 0), 3, 0, 100));
    }

    [Fact]
    public void Columns_wrap_around_the_date_line_and_rows_stop_at_the_poles()
    {
        // Centred on the top left corner of the world at zoom 2: columns -1 and 0 (wrapped to 3 and 0), row 0 only.
        var tiles = WebMercator.VisibleTiles(new MapPoint(0, 0), 2, 512, 512).Select(t => t.Tile).ToList();
        Assert.Equal(new[] { new TileId(2, 3, 0), new TileId(2, 0, 0) }, tiles);
    }

    [Fact]
    public void Fit_picks_the_highest_zoom_that_shows_every_point()
    {
        var points = new List<(double, double)> { (40.7128, -74.006), (42.3601, -71.0589) };   // New York and Boston
        var (zoom, lat, lon) = WebMercator.Fit(points, 800, 460);
        foreach (var (pLat, pLon) in points)
        {
            var c = WebMercator.ToPixel(lat, lon, zoom);
            var p = WebMercator.ToPixel(pLat, pLon, zoom);
            Assert.InRange(Math.Abs(p.X - c.X), 0, 400 - 40);
            Assert.InRange(Math.Abs(p.Y - c.Y), 0, 230 - 40);
        }

        // One zoom level more would not fit.
        var a = WebMercator.ToPixel(42.3601, -74.006, zoom + 1);
        var b = WebMercator.ToPixel(40.7128, -71.0589, zoom + 1);
        Assert.True(b.X - a.X > 800 - 80 || b.Y - a.Y > 460 - 80);
    }

    [Fact]
    public void Fit_with_no_points_shows_the_United_States_and_one_point_at_street_level()
    {
        Assert.Equal((4, 39.5, -98.35), WebMercator.Fit(Array.Empty<(double, double)>(), 800, 460));
        var (zoom, lat, lon) = WebMercator.Fit(new[] { (40.0, -75.0) }, 800, 460);
        Assert.Equal(12, zoom);
        Assert.Equal(40.0, lat, 6);
        Assert.Equal(-75.0, lon, 6);
    }

    [Fact]
    public void The_centre_of_the_viewport_is_drawn_in_the_middle_of_the_view()
    {
        var viewport = new MapViewport(40, -75, 8);
        var (x, y) = viewport.ScreenOf(40, -75, 800, 400);
        Assert.Equal(400, x, 6);
        Assert.Equal(200, y, 6);
    }

    [Fact]
    public void Panning_moves_a_place_with_the_pointer()
    {
        var viewport = new MapViewport(40, -75, 8);
        var changes = 0;
        viewport.Changed += () => changes++;
        var before = viewport.ScreenOf(41, -74, 800, 400);
        viewport.PanBy(30, -20);
        var after = viewport.ScreenOf(41, -74, 800, 400);
        Assert.Equal(before.X + 30, after.X, 6);
        Assert.Equal(before.Y - 20, after.Y, 6);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Zooming_keeps_the_place_under_the_pointer_still()
    {
        var viewport = new MapViewport(40, -75, 8);
        var (x, y) = viewport.ScreenOf(41, -74, 800, 400);
        Assert.True(viewport.ZoomAt(1, x, y, 800, 400));
        Assert.Equal(9, viewport.Zoom);
        var after = viewport.ScreenOf(41, -74, 800, 400);
        Assert.Equal(x, after.X, 6);
        Assert.Equal(y, after.Y, 6);
    }

    [Fact]
    public void Zoom_stops_at_the_limits()
    {
        var viewport = new MapViewport(0, 0, WebMercator.MaxZoom);
        Assert.False(viewport.CanZoomIn);
        Assert.False(viewport.ZoomBy(1));
        var outer = new MapViewport(0, 0, WebMercator.MinZoom);
        Assert.False(outer.ZoomBy(-1));
        Assert.Equal(WebMercator.MinZoom, outer.Zoom);
    }

    [Theory]
    [InlineData(190, -170)]
    [InlineData(-190, 170)]
    [InlineData(45, 45)]
    [InlineData(540, -180)]
    public void Longitudes_wrap_into_minus_180_to_180(double longitude, double expected)
    {
        Assert.Equal(expected, MapViewport.Wrap(longitude), 9);
    }
}
