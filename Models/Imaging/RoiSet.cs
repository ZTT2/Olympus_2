using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Imaging;

/// <summary>A standard ROI set to stamp on a slice (DCM.05).</summary>
public enum RoiSetKind
{
    /// <summary>Centre plus four peripheral ROIs at 12, 3, 6 and 9 o'clock: CT number uniformity on a water or uniform phantom.</summary>
    Uniformity5,

    /// <summary>One ROI at the centre: noise and mean CT number.</summary>
    Noise1,
}

/// <summary>One ROI of a stamped set: its label ("C", "12", "3" …) and its bounding box in image pixels.</summary>
public sealed record RoiSetItem(string Label, PixelPoint TopLeft, PixelPoint BottomRight)
{
    public PixelPoint Centre => new((TopLeft.X + BottomRight.X) / 2, (TopLeft.Y + BottomRight.Y) / 2);
}

/// <summary>
/// Places a standard ROI set (DCM.05) on a slice: the phantom is the region brighter than halfway between the image's dark
/// background and its object (5th and 95th percentile); the set is centred on it, with peripheral ROIs one ROI diameter plus
/// 10 mm in from the phantom edge (the AAPM / ACR placement). Pure; no Avalonia.
/// </summary>
public static class RoiSet
{
    /// <summary>The default ROI area, mm² (≈ 22.6 mm across; the ACR CT uniformity ROI is about 400 mm²).</summary>
    public const double DefaultAreaMm2 = 400;

    /// <summary>The gap between a peripheral ROI and the phantom edge, mm.</summary>
    public const double EdgeGapMm = 10;

    /// <summary>"Uniformity 5 ROI" for the picker.</summary>
    public static string Name(RoiSetKind kind) => kind switch
    {
        RoiSetKind.Uniformity5 => "Uniformity 5 ROI",
        _ => "Noise 1 ROI",
    };

    /// <summary>
    /// The ROIs of <paramref name="kind"/> on <paramref name="frame"/>, each a circle of <paramref name="areaMm2"/>; without a pixel
    /// spacing the area is read as pixels². Empty when the frame shows no object.
    /// </summary>
    public static IReadOnlyList<RoiSetItem> Place(ImageFrame frame, RoiSetKind kind, double areaMm2 = DefaultAreaMm2)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (areaMm2 <= 0) throw new ArgumentOutOfRangeException(nameof(areaMm2), "The ROI area must be above zero.");
        var dx = frame.ColumnSpacingMm is > 0 ? frame.ColumnSpacingMm.Value : 1;
        var dy = frame.RowSpacingMm is > 0 ? frame.RowSpacingMm.Value : 1;
        if (Phantom(frame) is not { } body) return [];

        var radiusMm = Math.Sqrt(areaMm2 / Math.PI);
        var (cx, cy, halfW, halfH) = body;
        var items = new List<RoiSetItem> { Circle("C", cx, cy, radiusMm / dx, radiusMm / dy) };
        if (kind == RoiSetKind.Uniformity5)
        {
            // Peripheral centres sit one ROI radius plus the gap inside the edge, never past the centre ROI.
            var inX = Math.Max(halfW - (radiusMm + EdgeGapMm) / dx, 2 * radiusMm / dx);
            var inY = Math.Max(halfH - (radiusMm + EdgeGapMm) / dy, 2 * radiusMm / dy);
            items.Add(Circle("12", cx, cy - inY, radiusMm / dx, radiusMm / dy));
            items.Add(Circle("3", cx + inX, cy, radiusMm / dx, radiusMm / dy));
            items.Add(Circle("6", cx, cy + inY, radiusMm / dx, radiusMm / dy));
            items.Add(Circle("9", cx - inX, cy, radiusMm / dx, radiusMm / dy));
        }
        return items;
    }

    private static RoiSetItem Circle(string label, double cx, double cy, double rx, double ry) =>
        new(label, new PixelPoint(cx - rx, cy - ry), new PixelPoint(cx + rx, cy + ry));

    /// <summary>The phantom's centre and half sizes in pixels (from the pixels above the background/object midpoint), or null.</summary>
    internal static (double Cx, double Cy, double HalfW, double HalfH)? Phantom(ImageFrame f)
    {
        var sorted = f.Values.Where(v => !float.IsNaN(v)).ToArray();
        if (sorted.Length == 0) return null;
        Array.Sort(sorted);
        var low = sorted[(int)(0.05 * (sorted.Length - 1))];
        var high = sorted[(int)(0.95 * (sorted.Length - 1))];
        if (high <= low) return (f.Width / 2.0, f.Height / 2.0, f.Width / 2.0, f.Height / 2.0);   // flat image: the whole field
        var threshold = (low + high) / 2;
        int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
        for (var y = 0; y < f.Height; y++)
        for (var x = 0; x < f.Width; x++)
        {
            if (!(f.Values[y * f.Width + x] > threshold)) continue;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        if (maxX < 0) return null;
        return ((minX + maxX + 1) / 2.0, (minY + maxY + 1) / 2.0, (maxX - minX + 1) / 2.0, (maxY - minY + 1) / 2.0);
    }
}
