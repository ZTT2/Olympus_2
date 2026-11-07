using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Imaging;

/// <summary>Values along a line, with the distance of each sample from the start (mm, or pixels without spacing).</summary>
public sealed record ProfileData(IReadOnlyList<double> Distances, IReadOnlyList<double> Values, bool DistancesInMm);

/// <summary>Line profiles (bilinear sampling every half pixel) and their full width at half maximum.</summary>
public static class LineProfile
{
    public static ProfileData Sample(ImageFrame f, PixelPoint a, PixelPoint b)
    {
        var lengthPx = ImageGeometry.DistancePixels(a, b);
        var lengthMm = ImageGeometry.DistanceMm(f, a, b);
        var total = lengthMm ?? lengthPx;
        var n = Math.Max(2, (int)Math.Ceiling(lengthPx / 0.5) + 1);
        var distances = new double[n];
        var values = new double[n];
        for (var i = 0; i < n; i++)
        {
            var t = (double)i / (n - 1);
            distances[i] = t * total;
            values[i] = Bilinear(f, a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));
        }
        return new ProfileData(distances, values, lengthMm.HasValue);
    }

    /// <summary>Full width at half maximum above the profile's minimum; null when the peak touches an end.</summary>
    public static double? Fwhm(ProfileData p)
    {
        var v = p.Values; var d = p.Distances;
        if (v.Count < 3) return null;
        var max = v.Max(); var min = v.Min();
        if (max <= min) return null;
        var half = (max + min) / 2;
        var first = -1; var last = -1;
        for (var i = 0; i < v.Count; i++)
        {
            if (v[i] < half) continue;
            if (first < 0) first = i;
            last = i;
        }
        if (first <= 0 || last >= v.Count - 1) return null;
        var left = Cross(d[first - 1], v[first - 1], d[first], v[first], half);
        var right = Cross(d[last], v[last], d[last + 1], v[last + 1], half);
        return right - left;
    }

    private static double Cross(double d0, double v0, double d1, double v1, double level) =>
        v1 == v0 ? d0 : d0 + (level - v0) / (v1 - v0) * (d1 - d0);

    /// <summary>Bilinear interpolation between pixel centres; positions outside the image are clamped.</summary>
    internal static double Bilinear(ImageFrame f, double x, double y)
    {
        var u = Math.Clamp(x - 0.5, 0, f.Width - 1);
        var w = Math.Clamp(y - 0.5, 0, f.Height - 1);
        var x0 = (int)Math.Floor(u); var y0 = (int)Math.Floor(w);
        var x1 = Math.Min(x0 + 1, f.Width - 1); var y1 = Math.Min(y0 + 1, f.Height - 1);
        var fx = u - x0; var fy = w - y0;
        var top = f.ValueAt(x0, y0) * (1 - fx) + f.ValueAt(x1, y0) * fx;
        var bottom = f.ValueAt(x0, y1) * (1 - fx) + f.ValueAt(x1, y1) * fx;
        return top * (1 - fy) + bottom * fy;
    }
}
