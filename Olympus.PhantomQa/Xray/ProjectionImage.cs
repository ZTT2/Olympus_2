namespace Olympus.PhantomQa.Xray;

/// <summary>
/// One projection image (DX, CR, MG) as the X-ray analyses read it: its values row by row, its grid, where its pixels lie in the frame the
/// viewer draws ROIs in (x along the columns and y along the rows from the first pixel's position, mm) and summed-area tables for fast box
/// means. A series of several images (tomosynthesis planes, repeated exposures) is measured on one of them: the middle one, or the one the
/// user pinned (<see cref="Pick"/>).
/// </summary>
public sealed class ProjectionImage
{
    private readonly double[] _sum, _sumSq;

    public ProjectionImage(QaSlice slice)
    {
        ArgumentNullException.ThrowIfNull(slice);
        Slice = slice;
        int w = Columns + 1;
        _sum = new double[(Rows + 1) * w];
        _sumSq = new double[(Rows + 1) * w];
        for (int r = 0; r < Rows; r++)
        {
            double row = 0, rowSq = 0;
            for (int c = 0; c < Columns; c++)
            {
                double v = slice.Values[r * Columns + c];
                if (!double.IsFinite(v)) v = 0;
                row += v;
                rowSq += v * v;
                _sum[(r + 1) * w + c + 1] = _sum[r * w + c + 1] + row;
                _sumSq[(r + 1) * w + c + 1] = _sumSq[r * w + c + 1] + rowSq;
            }
        }
    }

    public QaSlice Slice { get; }
    public int Rows => Slice.Rows;
    public int Columns => Slice.Columns;
    public double RowSpacingMm => Slice.RowSpacingMm;
    public double ColumnSpacingMm => Slice.ColumnSpacingMm;
    public double WidthMm => Columns * ColumnSpacingMm;
    public double HeightMm => Rows * RowSpacingMm;

    /// <summary>The x (mm) of column <paramref name="col"/> (a pixel centre at a whole number).</summary>
    public double XMm(double col) => Slice.PositionMm[0] + col * ColumnSpacingMm;

    /// <summary>The y (mm) of row <paramref name="row"/>.</summary>
    public double YMm(double row) => Slice.PositionMm[1] + row * RowSpacingMm;

    /// <summary>The image's z (mm): the station's z.</summary>
    public double ZMm => Slice.PositionMm.Length > 2 ? Slice.PositionMm[2] : 0;

    /// <summary>The mean and pixel SD of the box rows <paramref name="r0"/>–<paramref name="r1"/>, columns <paramref name="c0"/>–<paramref name="c1"/> (inclusive, clipped); NaN when empty.</summary>
    public (double Mean, double Sd, int Count) Box(int r0, int c0, int r1, int c1)
    {
        r0 = Math.Max(0, r0);
        c0 = Math.Max(0, c0);
        r1 = Math.Min(Rows - 1, r1);
        c1 = Math.Min(Columns - 1, c1);
        if (r1 < r0 || c1 < c0) return (double.NaN, double.NaN, 0);
        int n = (r1 - r0 + 1) * (c1 - c0 + 1);
        double s = Sum(_sum, r0, c0, r1, c1), sq = Sum(_sumSq, r0, c0, r1, c1), mean = s / n;
        double variance = n > 1 ? Math.Max(0, (sq - s * mean) / (n - 1)) : 0;
        return (mean, Math.Sqrt(variance), n);
    }

    /// <summary>The mean of a box (<see cref="Box"/>).</summary>
    public double BoxMean(int r0, int c0, int r1, int c1) => Box(r0, c0, r1, c1).Mean;

    private double Sum(double[] t, int r0, int c0, int r1, int c1)
    {
        int w = Columns + 1;
        return t[(r1 + 1) * w + c1 + 1] - t[r0 * w + c1 + 1] - t[(r1 + 1) * w + c0] + t[r0 * w + c0];
    }

    /// <summary>The mean and pixel SD of the pixels whose centres lie in the circle of <paramref name="radiusMm"/> at (<paramref name="col"/>, <paramref name="row"/>).</summary>
    public (double Mean, double Sd, int Count) Circle(double col, double row, double radiusMm)
    {
        double rc = radiusMm / ColumnSpacingMm, rr = radiusMm / RowSpacingMm;
        int r0 = Math.Max(0, (int)Math.Floor(row - rr)), r1 = Math.Min(Rows - 1, (int)Math.Ceiling(row + rr));
        int c0 = Math.Max(0, (int)Math.Floor(col - rc)), c1 = Math.Min(Columns - 1, (int)Math.Ceiling(col + rc));
        double sum = 0, sumSq = 0;
        int n = 0;
        for (int r = r0; r <= r1; r++)
        {
            double dy = (r - row) / rr;
            for (int c = c0; c <= c1; c++)
            {
                double dx = (c - col) / rc;
                if (dx * dx + dy * dy > 1) continue;
                double v = Slice.Values[r * Columns + c];
                sum += v;
                sumSq += v * v;
                n++;
            }
        }
        if (n == 0) return (double.NaN, double.NaN, 0);
        double mean = sum / n;
        return (mean, n > 1 ? Math.Sqrt(Math.Max(0, (sumSq - sum * mean) / (n - 1))) : 0, n);
    }

    /// <summary>
    /// The image to measure: the one pinned to <paramref name="station"/>, else the middle one of the series (with a note when there are
    /// several). <paramref name="pinned"/> says which.
    /// </summary>
    public static QaSlice Pick(QaSeries series, PhantomAnalysisSettings settings, string station, List<string> notes, out bool pinned)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(notes);
        if (settings.Pins.TryGetValue(station, out int viewer) && series.Slices.FirstOrDefault(s => s.ViewerIndex == viewer) is { } chosen)
        {
            pinned = true;
            return chosen;
        }
        pinned = false;
        var middle = series.Slices[series.Slices.Count / 2];
        if (series.Slices.Count > 1)
            notes.Add($"The series holds {series.Slices.Count} images; image {middle.ViewerIndex + 1} is measured (to measure another, show it and pin it as the measured image).");
        return middle;
    }

    /// <summary>Null when <paramref name="series"/> holds a 2D image the analyses can read; otherwise why not.</summary>
    public static string? Check(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.Slices.Count == 0) return "The series has no greyscale image with a pixel spacing.";
        return series.Slices.Any(s => s.Rows >= 64 && s.Columns >= 64 && s.RowSpacingMm > 0 && s.ColumnSpacingMm > 0)
            ? null : "The image is too small to measure (at least 64 × 64 pixels with a pixel spacing).";
    }

    /// <summary>The median of <paramref name="values"/> (NaN when empty).</summary>
    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Where(double.IsFinite).OrderBy(v => v).ToList();
        if (sorted.Count == 0) return double.NaN;
        return sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }
}
