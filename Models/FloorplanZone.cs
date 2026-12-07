using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.Models;

/// <summary>
/// An occupied area on a floorplan: a rectangle (X, Y, Width, Height), or any polygon once <see cref="Outline"/>
/// is set (an L-shaped office, the room behind an angled barrier). X, Y, Width and Height are always the area's
/// bounding box, so moving, resizing, Set Scale and the properties panel work the same for both shapes.
/// </summary>
public partial class FloorplanZone : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N");
    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;
    [ObservableProperty] private double _width;
    [ObservableProperty] private double _height;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _description;

    /// <summary>Display colour (hex, e.g. "#3E63DD"); null = default grey.</summary>
    [ObservableProperty] private string? _color;

    /// <summary>Occupancy factor T (0 to 1).</summary>
    [ObservableProperty] private double _occupancy = 1;

    /// <summary>Controlled areas use P = 0.1 mGy/wk, uncontrolled areas P = 0.02 mGy/wk (NCRP 147).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DesignGoal), nameof(AreaType))]
    private bool _controlled;

    /// <summary>
    /// Corners of a non-rectangular area as fractions of the bounding box, flattened (x0, y0, x1, y1, ...):
    /// corner i sits at (X + Outline[2i] × Width, Y + Outline[2i + 1] × Height). Relative corners keep the shape
    /// when the box moves or is resized. Null = the plain rectangle, which is how every area before polygons
    /// was saved, so older designs load unchanged.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPolygon), nameof(CornerCount), nameof(FloorArea), nameof(ShapeDisplay))]
    private double[]? _outline;

    [JsonIgnore] public double DesignGoal => Controlled ? 0.1 : 0.02;

    [JsonIgnore]
    public string AreaType
    {
        get => Controlled ? "Controlled" : "Uncontrolled";
        set => Controlled = value == "Controlled";
    }

    [JsonIgnore] public Rect Bounds => new(X, Y, Width, Height);

    /// <summary>True when the area has its own corners rather than being the bounding rectangle.</summary>
    [JsonIgnore] public bool IsPolygon => Outline is { Length: >= 6 } o && o.Length % 2 == 0;

    [JsonIgnore] public int CornerCount => IsPolygon ? Outline!.Length / 2 : 4;

    /// <summary>Floor area in m².</summary>
    [JsonIgnore] public double FloorArea => IsPolygon ? Polygon2D.Area(Corners()) : Math.Abs(Width * Height);

    /// <summary>"Rectangle" or "5 corners", with the floor area.</summary>
    [JsonIgnore]
    public string ShapeDisplay => string.Format(System.Globalization.CultureInfo.CurrentCulture, "{0}  ·  {1:0.##} m²",
        IsPolygon ? $"{CornerCount} corners" : "Rectangle", FloorArea);

    /// <summary>The area's corners in metres, in drawing order (a rectangle's run top-left, clockwise).</summary>
    public Point[] Corners()
    {
        if (!IsPolygon)
            return new[] { new Point(X, Y), new Point(X + Width, Y), new Point(X + Width, Y + Height), new Point(X, Y + Height) };

        var o = Outline!;
        var pts = new Point[o.Length / 2];
        for (var i = 0; i < pts.Length; i++)
            pts[i] = new Point(X + o[2 * i] * Width, Y + o[2 * i + 1] * Height);
        return pts;
    }

    /// <summary>
    /// Makes the area the polygon through <paramref name="corners"/> (metres, at least three). The bounding box
    /// follows. Positions are rounded to 0.1 mm so the panels don't show long fractions.
    /// </summary>
    public void SetCorners(IReadOnlyList<Point> corners)
    {
        if (corners is null || corners.Count < 3)
            throw new ArgumentException("An area needs at least three corners.", nameof(corners));

        static double R(double v) => Math.Round(v, 4);
        var pts = corners.Select(p => new Point(R(p.X), R(p.Y))).ToArray();
        double minX = pts.Min(p => p.X), minY = pts.Min(p => p.Y), maxX = pts.Max(p => p.X), maxY = pts.Max(p => p.Y);
        double w = maxX - minX, h = maxY - minY;
        var o = new double[pts.Length * 2];
        for (var i = 0; i < pts.Length; i++)
        {
            o[2 * i] = w > 0 ? (pts[i].X - minX) / w : 0;
            o[2 * i + 1] = h > 0 ? (pts[i].Y - minY) / h : 0;
        }

        // Box first, then the outline. Listeners that read the corners can skip the box changes (IsReshaping)
        // and wait for the outline, which comes last.
        IsReshaping = true;
        try
        {
            X = minX;
            Y = minY;
            Width = R(w);
            Height = R(h);
        }
        finally
        {
            IsReshaping = false;
        }

        Outline = o;
    }

    /// <summary>True while <see cref="SetCorners"/> moves the bounding box ahead of the new outline.</summary>
    [JsonIgnore] public bool IsReshaping { get; private set; }

    /// <summary>Turns a polygon back into its bounding rectangle.</summary>
    public void MakeRectangle() => Outline = null;

    partial void OnWidthChanged(double value) => NotifyShape();
    partial void OnHeightChanged(double value) => NotifyShape();

    private void NotifyShape()
    {
        OnPropertyChanged(nameof(FloorArea));
        OnPropertyChanged(nameof(ShapeDisplay));
    }

    public bool Contains(Point p) => IsPolygon ? Polygon2D.Contains(Corners(), p) : Bounds.Contains(p);

    /// <summary>Where the area's name goes: its centroid when that is inside, else the point furthest from its edges.</summary>
    public Point LabelPoint() => IsPolygon ? Polygon2D.LabelPoint(Corners()) : Bounds.Center;
}

/// <summary>Plane polygon helpers for occupied areas (corners in order, either winding, closed implicitly).</summary>
public static class Polygon2D
{
    /// <summary>Even-odd point-in-polygon test.</summary>
    public static bool Contains(IReadOnlyList<Point> poly, Point p)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var a = poly[i];
            var b = poly[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }

        return inside;
    }

    /// <summary>Unsigned area (shoelace formula).</summary>
    public static double Area(IReadOnlyList<Point> poly)
    {
        double s = 0;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            s += (poly[j].X + poly[i].X) * (poly[j].Y - poly[i].Y);
        return Math.Abs(s / 2);
    }

    /// <summary>Distance from <paramref name="p"/> to the nearest edge.</summary>
    public static double DistanceToEdge(IReadOnlyList<Point> poly, Point p)
    {
        var best = double.MaxValue;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            best = Math.Min(best, Geometry2D.DistanceToSegment(p, poly[j], poly[i]));
        return best;
    }

    /// <summary>
    /// A good spot for a label: the vertex average when it lies inside, otherwise the sampled inside point
    /// furthest from every edge (an L's corner square rather than the empty notch).
    /// </summary>
    public static Point LabelPoint(IReadOnlyList<Point> poly)
    {
        var c = new Point(poly.Average(p => p.X), poly.Average(p => p.Y));
        if (Contains(poly, c) && DistanceToEdge(poly, c) > 0.25) return c;

        double minX = poly.Min(p => p.X), minY = poly.Min(p => p.Y), maxX = poly.Max(p => p.X), maxY = poly.Max(p => p.Y);
        var best = c;
        var bestD = -1.0;
        const int n = 24;
        for (var i = 0; i <= n; i++)
        for (var j = 0; j <= n; j++)
        {
            var p = new Point(minX + (maxX - minX) * i / n, minY + (maxY - minY) * j / n);
            if (!Contains(poly, p)) continue;
            var d = DistanceToEdge(poly, p);
            if (d > bestD)
            {
                bestD = d;
                best = p;
            }
        }

        return best;
    }

    /// <summary>Width of the polygon along the horizontal line through <paramref name="p"/>, around p (for fitting a label).</summary>
    public static double HorizontalSpan(IReadOnlyList<Point> poly, Point p)
    {
        double left = double.NegativeInfinity, right = double.PositiveInfinity;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var a = poly[i];
            var b = poly[j];
            if ((a.Y > p.Y) == (b.Y > p.Y)) continue;
            var x = a.X + (p.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
            if (x <= p.X) left = Math.Max(left, x);
            else right = Math.Min(right, x);
        }

        return double.IsInfinity(left) || double.IsInfinity(right) ? 0 : right - left;
    }
}
