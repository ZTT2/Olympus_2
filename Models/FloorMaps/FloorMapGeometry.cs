using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.FloorMaps;

/// <summary>A point in view pixels: on the drawing as shown, after Straighten, Crop and Rotate 90°.</summary>
public readonly record struct ViewPoint(double X, double Y);

/// <summary>
/// Maps points between the original drawing (fractions, as stored) and the drawing as shown (view pixels) for a floor map's
/// Simplify settings: first Straighten (a turn about the centre, same size), then Crop, then quarter turns clockwise.
/// Markers, outlines, notes and route points are stored on the original, so changing the settings never moves them. Pure.
/// </summary>
public sealed class FloorMapTransform
{
    private readonly double _w, _h, _cos, _sin, _cx0, _cy0, _cw, _ch;
    private readonly int _turns;

    /// <param name="width">The drawing's width in pixels (the original, or a working copy of the same shape).</param>
    /// <param name="height">The drawing's height in pixels.</param>
    public FloorMapTransform(double width, double height, FloorMapAdjustments adjustments)
    {
        var a = adjustments.Normalized();
        _w = Math.Max(1, width);
        _h = Math.Max(1, height);
        var radians = a.Angle * Math.PI / 180;
        _cos = Math.Cos(radians);
        _sin = Math.Sin(radians);
        var crop = a.Crop ?? new MapRect(0, 0, 1, 1);
        _cx0 = crop.X * _w;
        _cy0 = crop.Y * _h;
        _cw = Math.Max(1, crop.W * _w);
        _ch = Math.Max(1, crop.H * _h);
        _turns = a.QuarterTurns;
    }

    /// <summary>The width of the drawing as shown, in pixels.</summary>
    public double ViewWidth => _turns % 2 == 0 ? _cw : _ch;

    public double ViewHeight => _turns % 2 == 0 ? _ch : _cw;

    /// <summary>Where a point of the original drawing is shown.</summary>
    public ViewPoint ToView(MapPoint p)
    {
        // Straighten: clockwise on screen (y down) about the centre.
        double x = p.X * _w - _w / 2, y = p.Y * _h - _h / 2;
        var sx = _w / 2 + x * _cos - y * _sin;
        var sy = _h / 2 + x * _sin + y * _cos;
        // Crop.
        double u = sx - _cx0, v = sy - _cy0, w = _cw, h = _ch;
        // Quarter turns clockwise: (u, v) in w × h goes to (h − v, u) in h × w.
        for (var i = 0; i < _turns; i++)
        {
            (u, v) = (h - v, u);
            (w, h) = (h, w);
        }

        return new ViewPoint(u, v);
    }

    /// <summary>The point of the original drawing shown at a view point (not clamped).</summary>
    public MapPoint ToOriginal(ViewPoint view)
    {
        double u = view.X, v = view.Y;
        double w = ViewWidth, h = ViewHeight;
        for (var i = 0; i < _turns; i++)
        {
            // The inverse of one clockwise turn: (u, v) in w × h came from (v, w − u) in h × w.
            (u, v) = (v, w - u);
            (w, h) = (h, w);
        }

        var sx = u + _cx0 - _w / 2;
        var sy = v + _cy0 - _h / 2;
        var x = sx * _cos + sy * _sin;
        var y = -sx * _sin + sy * _cos;
        return new MapPoint((x + _w / 2) / _w, (y + _h / 2) / _h);
    }

    /// <summary>
    /// The original-drawing rectangle that holds a rectangle drawn on the view (Blank Out, a crop drawn on a turned view):
    /// the box around its four corners, clamped.
    /// </summary>
    public MapRect ToOriginal(ViewPoint a, ViewPoint b)
    {
        var corners = new[] { a, b, new ViewPoint(a.X, b.Y), new ViewPoint(b.X, a.Y) }.Select(ToOriginal).ToList();
        return MapRect.Between(new MapPoint(corners.Min(c => c.X), corners.Min(c => c.Y)), new MapPoint(corners.Max(c => c.X), corners.Max(c => c.Y)));
    }

    /// <summary>
    /// The Crop setting for a rectangle drawn on the current view: in fractions of the straightened drawing (before any crop
    /// or turn), so a second crop narrows the first.
    /// </summary>
    public MapRect CropFor(ViewPoint a, ViewPoint b)
    {
        (double X, double Y) Straightened(ViewPoint p)
        {
            double u = p.X, v = p.Y, w = ViewWidth, h = ViewHeight;
            for (var i = 0; i < _turns; i++)
            {
                (u, v) = (v, w - u);
                (w, h) = (h, w);
            }

            return ((u + _cx0) / _w, (v + _cy0) / _h);
        }

        var p1 = Straightened(a);
        var p2 = Straightened(b);
        return MapRect.Between(new MapPoint(p1.X, p1.Y), new MapPoint(p2.X, p2.Y));
    }
}

/// <summary>Plain geometry of floor map points and outlines (fractions). Pure.</summary>
public static class FloorMapGeometry
{
    /// <summary>True when the point is inside the polygon (even-odd rule).</summary>
    public static bool Contains(IReadOnlyList<MapPoint> polygon, MapPoint p)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }

        return inside;
    }

    /// <summary>The polygon's centroid (its corners' mean when the area is zero).</summary>
    public static MapPoint Centre(IReadOnlyList<MapPoint> polygon)
    {
        double area = 0, cx = 0, cy = 0;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var cross = polygon[j].X * polygon[i].Y - polygon[i].X * polygon[j].Y;
            area += cross;
            cx += (polygon[j].X + polygon[i].X) * cross;
            cy += (polygon[j].Y + polygon[i].Y) * cross;
        }

        if (Math.Abs(area) < 1e-12) return new MapPoint(polygon.Average(p => p.X), polygon.Average(p => p.Y));
        return new MapPoint(cx / (3 * area), cy / (3 * area));
    }

    /// <summary>The polygon's area in square metres on a drawing of the given size and scale.</summary>
    public static double AreaSquareMetres(IReadOnlyList<MapPoint> polygon, int pixelWidth, int pixelHeight, double metresPerPixel)
    {
        double area = 0;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            area += polygon[j].X * pixelWidth * polygon[i].Y * pixelHeight - polygon[i].X * pixelWidth * polygon[j].Y * pixelHeight;
        return Math.Abs(area) / 2 * metresPerPixel * metresPerPixel;
    }

    /// <summary>The four corners of a rectangle.</summary>
    public static IReadOnlyList<MapPoint> Corners(MapRect r) =>
        new[] { new MapPoint(r.X, r.Y), new MapPoint(r.X + r.W, r.Y), new MapPoint(r.X + r.W, r.Y + r.H), new MapPoint(r.X, r.Y + r.H) };

    /// <summary>Distance in pixels of the original drawing.</summary>
    public static double Pixels(MapPoint a, MapPoint b, int pixelWidth, int pixelHeight) =>
        Math.Sqrt(Math.Pow((a.X - b.X) * pixelWidth, 2) + Math.Pow((a.Y - b.Y) * pixelHeight, 2));
}
