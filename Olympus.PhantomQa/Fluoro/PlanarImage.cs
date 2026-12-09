using System.Globalization;

namespace Olympus.PhantomQa.Fluoro;

/// <summary>
/// One planar image (a fluoroscopy frame, an ultrasound frame) for the planar analyzers: its pixels, pixel size and the patient-frame
/// position of pixel (0, 0), with percentiles, ROI statistics and the image's display window.
/// </summary>
internal sealed class PlanarImage
{
    public PlanarImage(QaSlice slice)
    {
        Slice = slice;
        Values = slice.Values;
        Rows = slice.Rows;
        Columns = slice.Columns;
        Dx = slice.ColumnSpacingMm > 0 ? slice.ColumnSpacingMm : 1;
        Dy = slice.RowSpacingMm > 0 ? slice.RowSpacingMm : 1;
        _x0 = slice.PositionMm.Length > 0 ? slice.PositionMm[0] : 0;
        _y0 = slice.PositionMm.Length > 1 ? slice.PositionMm[1] : 0;
    }

    private readonly double _x0, _y0;

    public QaSlice Slice { get; }
    public float[] Values { get; }
    public int Rows { get; }
    public int Columns { get; }

    /// <summary>Column spacing, mm.</summary>
    public double Dx { get; }

    /// <summary>Row spacing, mm.</summary>
    public double Dy { get; }

    public float At(int x, int y) => Values[y * Columns + x];

    /// <summary>The patient-frame x of column <paramref name="column"/> (the viewer draws ROIs with the slice's own origin and spacing).</summary>
    public double XMm(double column) => _x0 + column * Dx;

    /// <summary>The patient-frame y of row <paramref name="row"/>.</summary>
    public double YMm(double row) => _y0 + row * Dy;

    /// <summary>The <paramref name="p"/>-th percentile (0–100) of <paramref name="values"/> (nearest rank); NaN when empty.</summary>
    public static double Percentile(IEnumerable<float> values, double p)
    {
        var a = values.ToArray();
        if (a.Length == 0) return double.NaN;
        Array.Sort(a);
        int i = (int)Math.Clamp(Math.Round(p / 100 * (a.Length - 1)), 0, a.Length - 1);
        return a[i];
    }

    public static double Median(IEnumerable<float> values) => Percentile(values, 50);

    /// <summary>Mean and pixel SD of the ellipse at (<paramref name="cx"/>, <paramref name="cy"/>) with semi-axes in pixels.</summary>
    public (double Mean, double Sd, int Count) Roi(double cx, double cy, double rx, double ry)
    {
        double sum = 0, sum2 = 0;
        int n = 0;
        for (int y = Math.Max(0, (int)Math.Floor(cy - ry)); y <= Math.Min(Rows - 1, (int)Math.Ceiling(cy + ry)); y++)
            for (int x = Math.Max(0, (int)Math.Floor(cx - rx)); x <= Math.Min(Columns - 1, (int)Math.Ceiling(cx + rx)); x++)
            {
                double u = (x - cx) / rx, v = (y - cy) / ry;
                if (u * u + v * v > 1) continue;
                double value = At(x, y);
                sum += value;
                sum2 += value * value;
                n++;
            }
        if (n == 0) return (double.NaN, double.NaN, 0);
        double mean = sum / n;
        return (mean, n > 1 ? Math.Sqrt(Math.Max(0, (sum2 - n * mean * mean) / (n - 1))) : 0, n);
    }

    /// <summary>A display window from the 1st to the 99th percentile of the image.</summary>
    public QaWindow Window()
    {
        int step = Math.Max(1, Values.Length / 200_000);
        var sample = new List<float>(Values.Length / step + 1);
        for (int i = 0; i < Values.Length; i += step) sample.Add(Values[i]);
        double lo = Percentile(sample, 1), hi = Percentile(sample, 99);
        if (!(hi > lo)) hi = lo + 1;
        return new QaWindow("Image", hi - lo, (hi + lo) / 2);
    }

    /// <summary>The image measured: the pinned viewer index, else the middle frame; and whether it was pinned.</summary>
    public static (QaSlice Slice, bool Pinned) Choose(QaSeries series, PhantomAnalysisSettings settings, string station)
    {
        if (settings.Pins.TryGetValue(station, out int viewer) && series.Slices.FirstOrDefault(s => s.ViewerIndex == viewer) is { } pinned) return (pinned, true);
        return (series.Slices[series.Slices.Count / 2], false);
    }

    /// <summary>The header's image region ("x0 y0 x1 y1"), clamped to the image, or null.</summary>
    public (int X0, int Y0, int X1, int Y1)? HeaderRegion(QaSeries series)
    {
        if (!series.Attributes.TryGetValue(QaAttributes.ImageRegion, out var text)) return null;
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var n = new int[4];
        if (parts.Length != 4) return null;
        for (int i = 0; i < 4; i++)
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return null;
        int x0 = Math.Clamp(n[0], 0, Columns - 1), y0 = Math.Clamp(n[1], 0, Rows - 1), x1 = Math.Clamp(n[2], 0, Columns - 1), y1 = Math.Clamp(n[3], 0, Rows - 1);
        return x1 - x0 >= 16 && y1 - y0 >= 16 ? (x0, y0, x1, y1) : null;
    }

    /// <summary>Whether distances can be measured: the header gave a pixel size.</summary>
    public static bool SpacingKnown(QaSeries series) =>
        !(series.Attributes.TryGetValue(QaAttributes.PixelSpacingKnown, out var known) && known == "false");

    /// <summary>A text in the current culture.</summary>
    public static string F(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
