using System;

namespace Olympus_2.Models.Imaging;

/// <summary>How two images are compared (shared block #25: the DICOM Viewer's 1 × 2 panes, DCM.03 and DCM.11; Sim Rad's studies, SRD.18).</summary>
public enum ImageCompareMode
{
    /// <summary>The two images next to each other (no compare drawing).</summary>
    SideBySide,

    /// <summary>A third image: the current one minus the reference one, in a blue–white–red scale.</summary>
    Difference,

    /// <summary>The first pane switches between its own image and the other one in place.</summary>
    Blink,

    /// <summary>The first pane shows its own image left of a sliding divider and the other one right of it.</summary>
    Swipe,
}

/// <summary>Statistics of a difference image (or of a region of it): mean Δ, SD and the largest |Δ| with its pixel.</summary>
public sealed record DifferenceStats(double Mean, double StandardDeviation, double MaxAbs, int MaxX, int MaxY, int PixelCount);

/// <summary>
/// Pixel difference of two images (shared block #25), pure and generic: any two <see cref="ImageFrame"/>s, from two series of
/// the viewer, a series and its baseline, or two simulated studies. The reference is sampled onto the current image's grid
/// (nearest pixel by relative position when the matrices differ), so the result has the current image's size, spacing and units.
/// </summary>
public static class ImageDifference
{
    /// <summary>The default half-range of the difference scale on CT, HU (±5 HU shows small CT number or uniformity shifts).</summary>
    public const double DefaultRangeCt = 5;

    /// <summary><paramref name="current"/> − <paramref name="reference"/>, on the current image's grid.</summary>
    public static ImageFrame Difference(ImageFrame current, ImageFrame reference)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(reference);
        var w = current.Width; var h = current.Height;
        var values = new float[w * h];
        var same = reference.Width == w && reference.Height == h;
        for (var y = 0; y < h; y++)
        {
            var ry = same ? y : Math.Min(reference.Height - 1, (int)((y + 0.5) * reference.Height / h));
            for (var x = 0; x < w; x++)
            {
                var rx = same ? x : Math.Min(reference.Width - 1, (int)((x + 0.5) * reference.Width / w));
                values[y * w + x] = current.Values[y * w + x] - reference.Values[ry * reference.Width + rx];
            }
        }
        return new ImageFrame(w, h, values)
        {
            RowSpacingMm = current.RowSpacingMm, ColumnSpacingMm = current.ColumnSpacingMm,
            Position = current.Position, Orientation = current.Orientation, Units = current.Units,
        };
    }

    /// <summary>Mean, SD and the largest |Δ| of <paramref name="difference"/>, over the pixels <paramref name="inside"/> accepts (all when null); null when none.</summary>
    public static DifferenceStats? Stats(ImageFrame difference, Func<int, int, bool>? inside = null)
    {
        double mean = 0, m2 = 0, maxAbs = -1; int n = 0, mx = 0, my = 0;
        for (var y = 0; y < difference.Height; y++)
        for (var x = 0; x < difference.Width; x++)
        {
            if (inside is not null && !inside(x, y)) continue;
            double v = difference.ValueAt(x, y);
            n++;
            var d = v - mean;
            mean += d / n;
            m2 += d * (v - mean);
            if (Math.Abs(v) > maxAbs) { maxAbs = Math.Abs(v); mx = x; my = y; }
        }
        return n == 0 ? null : new DifferenceStats(mean, n > 1 ? Math.Sqrt(m2 / (n - 1)) : 0, maxAbs, mx, my, n);
    }

    /// <summary>The window of the difference scale: centred on 0, from −<paramref name="range"/> to +<paramref name="range"/>.</summary>
    public static WindowLevel Window(double range) => new(0, Math.Max(1e-6, 2 * Math.Abs(range)));

    /// <summary>A sensible half-range for a modality: ±5 HU on CT, else 5 % of the reference image's 1st–99th percentile span.</summary>
    public static double DefaultRange(ImageFrame reference)
    {
        if (reference.Units == "HU") return DefaultRangeCt;
        var w = WindowLevel.Default(reference).Width;
        return Math.Max(1, Math.Round(w * 0.05, 1));
    }

    /// <summary>The difference colour scale: blue below zero, white at zero, red above (diverging, as difference maps are read).</summary>
    public static ColourLut Lut { get; } = BuildLut();

    private static ColourLut BuildLut()
    {
        var argb = new uint[ColourLut.Size];
        for (var i = 0; i < ColourLut.Size; i++)
        {
            var t = i / 255.0 * 2 - 1;   // −1 … 1
            byte r, g, b;
            if (t < 0) { r = g = (byte)Math.Round(255 * (1 + t)); b = 255; }
            else { r = 255; g = b = (byte)Math.Round(255 * (1 - t)); }
            argb[i] = 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;
        }
        return new ColourLut("Difference", argb);
    }

    /// <summary>
    /// Composes a swipe of two BGRA images of the same size: <paramref name="left"/> left of the divider at
    /// <paramref name="fraction"/> (0–1 of the width), <paramref name="right"/> right of it. Pure, for exports and tests.
    /// </summary>
    public static byte[] Swipe(byte[] left, byte[] right, int width, int height, double fraction)
    {
        if (left.Length != width * height * 4 || right.Length != left.Length) throw new ArgumentException("Both images must be width × height BGRA.");
        var split = (int)Math.Round(Math.Clamp(fraction, 0, 1) * width);
        var result = (byte[])left.Clone();
        for (var y = 0; y < height; y++)
            Buffer.BlockCopy(right, (y * width + split) * 4, result, (y * width + split) * 4, (width - split) * 4);
        return result;
    }
}
