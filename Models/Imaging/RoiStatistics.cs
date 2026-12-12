using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Imaging;

public enum RoiShape { Ellipse, Rectangle, Freehand }

/// <summary>Statistics of the pixels inside an ROI, in modality units. Area is null without pixel spacing.</summary>
public sealed record RoiStats(double Mean, double StandardDeviation, double Min, double Max, int PixelCount, double? AreaMm2);

/// <summary>
/// ROI statistics. A pixel is inside when its centre (x + 0.5, y + 0.5) is inside the shape. Ellipses and
/// rectangles are given by two opposite corners of their bounding box; freehand ROIs by polygon vertices.
/// The standard deviation is the sample SD (n − 1).
/// </summary>
public static class RoiStatistics
{
    public static RoiStats? Compute(ImageFrame f, RoiShape shape, IReadOnlyList<PixelPoint> points)
    {
        if (points.Count < (shape == RoiShape.Freehand ? 3 : 2)) return null;
        var minX = points.Min(p => p.X); var maxX = points.Max(p => p.X);
        var minY = points.Min(p => p.Y); var maxY = points.Max(p => p.Y);
        Func<double, double, bool> inside = shape switch
        {
            RoiShape.Rectangle => (x, y) => x >= minX && x <= maxX && y >= minY && y <= maxY,
            RoiShape.Ellipse => EllipseTest(minX, maxX, minY, maxY),
            _ => (x, y) => InPolygon(points, x, y),
        };

        var x0 = Math.Max(0, (int)Math.Floor(minX)); var x1 = Math.Min(f.Width - 1, (int)Math.Ceiling(maxX));
        var y0 = Math.Max(0, (int)Math.Floor(minY)); var y1 = Math.Min(f.Height - 1, (int)Math.Ceiling(maxY));
        var n = 0; double mean = 0, m2 = 0, min = double.MaxValue, max = double.MinValue;
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            if (!inside(x + 0.5, y + 0.5)) continue;
            double v = f.ValueAt(x, y);
            n++;
            var delta = v - mean;
            mean += delta / n;
            m2 += delta * (v - mean);
            if (v < min) min = v;
            if (v > max) max = v;
        }
        if (n == 0) return null;
        var sd = n > 1 ? Math.Sqrt(m2 / (n - 1)) : 0;
        double? area = f.HasSpacing ? n * f.RowSpacingMm!.Value * f.ColumnSpacingMm!.Value : null;
        return new RoiStats(mean, sd, min, max, n, area);
    }

    /// <summary>The values of the pixels inside the ROI (same pixel-centre rule as <see cref="Compute"/>), row by row.</summary>
    public static List<float> ValuesIn(ImageFrame f, RoiShape shape, IReadOnlyList<PixelPoint> points)
    {
        var values = new List<float>();
        if (points.Count < (shape == RoiShape.Freehand ? 3 : 2)) return values;
        var minX = points.Min(p => p.X); var maxX = points.Max(p => p.X);
        var minY = points.Min(p => p.Y); var maxY = points.Max(p => p.Y);
        Func<double, double, bool> inside = shape switch
        {
            RoiShape.Rectangle => (x, y) => x >= minX && x <= maxX && y >= minY && y <= maxY,
            RoiShape.Ellipse => EllipseTest(minX, maxX, minY, maxY),
            _ => (x, y) => InPolygon(points, x, y),
        };
        var x0 = Math.Max(0, (int)Math.Floor(minX)); var x1 = Math.Min(f.Width - 1, (int)Math.Ceiling(maxX));
        var y0 = Math.Max(0, (int)Math.Floor(minY)); var y1 = Math.Min(f.Height - 1, (int)Math.Ceiling(maxY));
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
            if (inside(x + 0.5, y + 0.5)) values.Add(f.ValueAt(x, y));
        return values;
    }

    private static Func<double, double, bool> EllipseTest(double minX, double maxX, double minY, double maxY)
    {
        var rx = (maxX - minX) / 2; var ry = (maxY - minY) / 2;
        var cx = minX + rx; var cy = minY + ry;
        if (rx <= 0 || ry <= 0) return (_, _) => false;
        return (x, y) => (x - cx) * (x - cx) / (rx * rx) + (y - cy) * (y - cy) / (ry * ry) <= 1;
    }

    private static bool InPolygon(IReadOnlyList<PixelPoint> poly, double x, double y)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var (xi, yi) = (poly[i].X, poly[i].Y);
            var (xj, yj) = (poly[j].X, poly[j].Y);
            if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
        }
        return inside;
    }
}
