using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services.Maps;

/// <summary>One map tile of the OpenStreetMap scheme: zoom level and column and row (0 at the top left).</summary>
public readonly record struct TileId(int Zoom, int X, int Y);

/// <summary>A point in world pixels at one zoom level: X to the east, Y to the south, 0 at the top left of the world.</summary>
public readonly record struct MapPoint(double X, double Y);

/// <summary>A place on the map in degrees (WGS 84).</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude);

/// <summary>
/// Web Mercator (EPSG:3857) maths for the Site Map: degrees to world pixels and back, the tiles a view needs and the
/// zoom and centre that show a set of points. 256-pixel tiles; the zoom is a fraction between <see cref="MinZoom"/> and
/// <see cref="MaxZoom"/>, and the tiles of the nearest whole level (<see cref="TileLevel"/>) are drawn larger or smaller. Pure.
/// </summary>
public static class WebMercator
{
    public const int TileSize = 256;
    public const int MinZoom = 2;
    public const int MaxZoom = 18;

    /// <summary>The largest zoom <see cref="Fit"/> picks by itself: a single site shows with its town, not one street.</summary>
    public const double MaxFitZoom = 12;

    /// <summary>The latitude where the square Mercator world ends (north and south).</summary>
    public const double MaxLatitude = 85.0511287798;

    /// <summary>The world's width (and height) in pixels at a zoom level.</summary>
    public static double WorldSize(double zoom) => TileSize * Math.Pow(2, zoom);

    /// <summary>The number of tiles across (and down) at a zoom level.</summary>
    public static int TileCount(int zoom) => 1 << zoom;

    public static double ClampZoom(double zoom) => Math.Clamp(zoom, MinZoom, MaxZoom);

    /// <summary>The whole zoom level whose tiles are drawn at a zoom: the nearest, so a tile is never drawn larger than 1.42 times its size.</summary>
    public static int TileLevel(double zoom) => (int)Math.Round(ClampZoom(zoom), MidpointRounding.AwayFromZero);

    /// <summary>Degrees to world pixels; latitudes beyond <see cref="MaxLatitude"/> are clamped.</summary>
    public static MapPoint ToPixel(double latitude, double longitude, double zoom)
    {
        var size = WorldSize(zoom);
        var lat = Math.Clamp(latitude, -MaxLatitude, MaxLatitude) * Math.PI / 180;
        var x = (longitude + 180) / 360 * size;
        var y = (1 - Math.Log(Math.Tan(lat) + 1 / Math.Cos(lat)) / Math.PI) / 2 * size;
        return new MapPoint(x, y);
    }

    /// <summary>World pixels to degrees (the inverse of <see cref="ToPixel"/>).</summary>
    public static (double Latitude, double Longitude) ToLatLon(MapPoint point, double zoom)
    {
        var size = WorldSize(zoom);
        var longitude = point.X / size * 360 - 180;
        var n = Math.PI * (1 - 2 * point.Y / size);
        var latitude = Math.Atan(Math.Sinh(n)) * 180 / Math.PI;
        return (latitude, longitude);
    }

    /// <summary>The tile that holds a point.</summary>
    public static TileId TileOf(double latitude, double longitude, int zoom)
    {
        var p = ToPixel(latitude, longitude, zoom);
        var last = TileCount(zoom) - 1;
        return new TileId(zoom, Math.Clamp((int)Math.Floor(p.X / TileSize), 0, last), Math.Clamp((int)Math.Floor(p.Y / TileSize), 0, last));
    }

    /// <summary>
    /// The tiles a view of <paramref name="width"/> × <paramref name="height"/> pixels centred on <paramref name="centre"/>
    /// (in world pixels at <paramref name="zoom"/>) needs, row by row, with the screen position of each tile's top left corner
    /// and its size there. Columns wrap around the date line; rows above or below the world are left out. Nothing beyond the
    /// view (no prefetch).
    /// </summary>
    public static IEnumerable<(TileId Tile, double Left, double Top, double Size)> VisibleTiles(MapPoint centre, double zoom, double width, double height)
    {
        if (width <= 0 || height <= 0) yield break;
        var level = TileLevel(zoom);
        var size = TileSize * Math.Pow(2, zoom - level);
        var count = TileCount(level);
        var left = centre.X - width / 2;
        var top = centre.Y - height / 2;
        var firstColumn = (int)Math.Floor(left / size);
        var lastColumn = (int)Math.Floor((left + width - 0.01) / size);
        var firstRow = Math.Max(0, (int)Math.Floor(top / size));
        var lastRow = Math.Min(count - 1, (int)Math.Floor((top + height - 0.01) / size));
        for (var row = firstRow; row <= lastRow; row++)
        for (var column = firstColumn; column <= lastColumn; column++)
        {
            var x = ((column % count) + count) % count;
            yield return (new TileId(level, x, row), column * size - left, row * size - top, size);
        }
    }

    /// <summary>
    /// The highest zoom (at most <paramref name="maxZoom"/>) at which every point fits a view of the given size with
    /// <paramref name="margin"/> pixels to spare on each side, and the centre of their bounding box, which spans the date line
    /// when that is the shorter way round. No points: the middle of the contiguous United States at zoom 4; one point: that
    /// point at <paramref name="maxZoom"/>.
    /// </summary>
    public static (double Zoom, double Latitude, double Longitude) Fit(IReadOnlyCollection<(double Latitude, double Longitude)> points,
        double width, double height, double margin = 48, double maxZoom = MaxFitZoom)
    {
        if (points.Count == 0) return (4, 39.5, -98.35);

        var (west, east) = LongitudeSpan(points.Select(p => p.Longitude));
        var a = ToPixel(points.Max(p => p.Latitude), west, 0);
        var b = ToPixel(points.Min(p => p.Latitude), east, 0);
        // At zoom 0 the box is (b - a) pixels; each level doubles it. A box with no width or height fits at any zoom (infinity).
        var across = Math.Log2(Math.Max(1, width - 2 * margin) / (b.X - a.X));
        var down = Math.Log2(Math.Max(1, height - 2 * margin) / (b.Y - a.Y));
        var zoom = ClampZoom(Math.Min(maxZoom, Math.Min(across, down)));
        var (centreLat, centreLon) = ToLatLon(new MapPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2), 0);
        return (zoom, centreLat, MapViewport.Wrap(centreLon));
    }

    /// <summary>The narrowest stretch of longitude that holds every value; its east end is above 180 when it crosses the date line.</summary>
    private static (double West, double East) LongitudeSpan(IEnumerable<double> longitudes)
    {
        var sorted = longitudes.Select(MapViewport.Wrap).Order().ToList();
        // The widest gap between neighbours is the part left out; the gap over the date line is the default.
        var (west, east) = (sorted[0], sorted[^1]);
        var widest = west + 360 - east;
        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i] - sorted[i - 1] <= widest) continue;
            widest = sorted[i] - sorted[i - 1];
            (west, east) = (sorted[i], sorted[i - 1] + 360);
        }
        return (west, east);
    }
}
