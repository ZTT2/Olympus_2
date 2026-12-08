using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services.Maps;

/// <summary>One map tile of the OpenStreetMap scheme: zoom level and column and row (0 at the top left).</summary>
public readonly record struct TileId(int Zoom, int X, int Y);

/// <summary>A point in world pixels at one zoom level: X to the east, Y to the south, 0 at the top left of the world.</summary>
public readonly record struct MapPoint(double X, double Y);

/// <summary>
/// Web Mercator (EPSG:3857) maths for the Site Map: degrees to world pixels and back, the tiles a view needs and the
/// zoom and centre that show a set of points. 256-pixel tiles, whole zoom levels <see cref="MinZoom"/> to
/// <see cref="MaxZoom"/>. Pure.
/// </summary>
public static class WebMercator
{
    public const int TileSize = 256;
    public const int MinZoom = 2;
    public const int MaxZoom = 18;

    /// <summary>The latitude where the square Mercator world ends (north and south).</summary>
    public const double MaxLatitude = 85.0511287798;

    /// <summary>The world's width (and height) in pixels at a zoom level.</summary>
    public static double WorldSize(int zoom) => TileSize * Math.Pow(2, zoom);

    /// <summary>The number of tiles across (and down) at a zoom level.</summary>
    public static int TileCount(int zoom) => 1 << zoom;

    public static int ClampZoom(int zoom) => Math.Clamp(zoom, MinZoom, MaxZoom);

    /// <summary>Degrees to world pixels; latitudes beyond <see cref="MaxLatitude"/> are clamped.</summary>
    public static MapPoint ToPixel(double latitude, double longitude, int zoom)
    {
        var size = WorldSize(zoom);
        var lat = Math.Clamp(latitude, -MaxLatitude, MaxLatitude) * Math.PI / 180;
        var x = (longitude + 180) / 360 * size;
        var y = (1 - Math.Log(Math.Tan(lat) + 1 / Math.Cos(lat)) / Math.PI) / 2 * size;
        return new MapPoint(x, y);
    }

    /// <summary>World pixels to degrees (the inverse of <see cref="ToPixel"/>).</summary>
    public static (double Latitude, double Longitude) ToLatLon(MapPoint point, int zoom)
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
    /// needs, row by row, with the screen position of each tile's top left corner. Columns wrap around the date line;
    /// rows above or below the world are left out. Nothing beyond the view (no prefetch).
    /// </summary>
    public static IEnumerable<(TileId Tile, double Left, double Top)> VisibleTiles(MapPoint centre, int zoom, double width, double height)
    {
        if (width <= 0 || height <= 0) yield break;
        var count = TileCount(zoom);
        var left = centre.X - width / 2;
        var top = centre.Y - height / 2;
        var firstColumn = (int)Math.Floor(left / TileSize);
        var lastColumn = (int)Math.Floor((left + width - 1) / TileSize);
        var firstRow = Math.Max(0, (int)Math.Floor(top / TileSize));
        var lastRow = Math.Min(count - 1, (int)Math.Floor((top + height - 1) / TileSize));
        for (var row = firstRow; row <= lastRow; row++)
        for (var column = firstColumn; column <= lastColumn; column++)
        {
            var x = ((column % count) + count) % count;
            yield return (new TileId(zoom, x, row), column * TileSize - left, row * TileSize - top);
        }
    }

    /// <summary>
    /// The highest zoom (at most <paramref name="maxZoom"/>) at which every point fits a view of the given size with
    /// <paramref name="margin"/> pixels to spare on each side, and the centre of their bounding box. No points: the
    /// middle of the contiguous United States at zoom 4; one point: that point at <paramref name="maxZoom"/>.
    /// </summary>
    public static (int Zoom, double Latitude, double Longitude) Fit(IReadOnlyCollection<(double Latitude, double Longitude)> points,
        double width, double height, double margin = 40, int maxZoom = 12)
    {
        if (points.Count == 0) return (4, 39.5, -98.35);

        var north = points.Max(p => p.Latitude);
        var south = points.Min(p => p.Latitude);
        var west = points.Min(p => p.Longitude);
        var east = points.Max(p => p.Longitude);
        var usableWidth = Math.Max(1, width - 2 * margin);
        var usableHeight = Math.Max(1, height - 2 * margin);
        var zoom = ClampZoom(maxZoom);
        for (; zoom > MinZoom; zoom--)
        {
            var topLeft = ToPixel(north, west, zoom);
            var bottomRight = ToPixel(south, east, zoom);
            if (bottomRight.X - topLeft.X <= usableWidth && bottomRight.Y - topLeft.Y <= usableHeight) break;
        }

        var a = ToPixel(north, west, zoom);
        var b = ToPixel(south, east, zoom);
        var (centreLat, centreLon) = ToLatLon(new MapPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2), zoom);
        return (zoom, centreLat, centreLon);
    }
}
