namespace Olympus.PhantomQa.Nm;

/// <summary>Helpers the nuclear-medicine analyses share: a series as slices sorted by z, circular ROI statistics and a local snap of a nominal ROI position.</summary>
internal static class NuclearImages
{
    /// <summary>The series' slices by z, a z seen twice kept once.</summary>
    public static List<QaSlice> SortedByZ(QaSeries series)
    {
        var sorted = new List<QaSlice>();
        foreach (var s in series.Slices.OrderBy(s => s.PositionMm.Length > 2 ? s.PositionMm[2] : 0).ThenBy(s => s.ViewerIndex))
        {
            double z = s.PositionMm.Length > 2 ? s.PositionMm[2] : 0;
            if (sorted.Count == 0 || Math.Abs((sorted[^1].PositionMm.Length > 2 ? sorted[^1].PositionMm[2] : 0) - z) > 0.01) sorted.Add(s);
        }
        return sorted;
    }

    public static double Z(QaSlice s) => s.PositionMm.Length > 2 ? s.PositionMm[2] : 0;

    /// <summary>Null when <paramref name="series"/> is an axial volume of at least <paramref name="minSlices"/> slices on one grid; otherwise why not.</summary>
    public static string? CheckVolume(QaSeries series, int minSlices)
    {
        var sorted = SortedByZ(series);
        if (sorted.Count < minSlices) return $"The analysis needs a reconstructed volume of at least {minSlices} slices with positions.";
        var first = sorted[0];
        foreach (var s in sorted)
        {
            if (s.Rows != first.Rows || s.Columns != first.Columns || Math.Abs(s.RowSpacingMm - first.RowSpacingMm) > 1e-3
                || Math.Abs(s.ColumnSpacingMm - first.ColumnSpacingMm) > 1e-3) return "The images of this series do not share one grid (size or pixel spacing).";
            if (s.Orientation.Length < 6 || Math.Abs(s.Orientation[0] - 1) > 1e-3 || Math.Abs(s.Orientation[4] - 1) > 1e-3) return "The analysis needs axial images.";
        }
        return first.RowSpacingMm > 0 && first.ColumnSpacingMm > 0 ? null : "The images have no pixel spacing.";
    }

    /// <summary>Mean, maximum, minimum and SD of the pixels whose centres lie within <paramref name="radiusMm"/> of (<paramref name="xMm"/>, <paramref name="yMm"/>).</summary>
    public static (double Mean, double Max, double Min, double Sd, int Count) Disc(QaSlice s, double xMm, double yMm, double radiusMm)
    {
        double col = (xMm - s.PositionMm[0]) / s.ColumnSpacingMm, row = (yMm - s.PositionMm[1]) / s.RowSpacingMm;
        double rc = radiusMm / s.ColumnSpacingMm, rr = radiusMm / s.RowSpacingMm;
        double sum = 0, sq = 0, max = double.MinValue, min = double.MaxValue;
        int n = 0;
        for (int r = Math.Max(0, (int)Math.Floor(row - rr)); r <= Math.Min(s.Rows - 1, (int)Math.Ceiling(row + rr)); r++)
            for (int c = Math.Max(0, (int)Math.Floor(col - rc)); c <= Math.Min(s.Columns - 1, (int)Math.Ceiling(col + rc)); c++)
            {
                double dx = (c - col) / rc, dy = (r - row) / rr;
                if (dx * dx + dy * dy > 1) continue;
                double v = s.Values[r * s.Columns + c];
                if (!double.IsFinite(v)) continue;
                sum += v;
                sq += v * v;
                max = Math.Max(max, v);
                min = Math.Min(min, v);
                n++;
            }
        if (n == 0) return (double.NaN, double.NaN, double.NaN, double.NaN, 0);
        double mean = sum / n;
        return (mean, max, min, n > 1 ? Math.Sqrt(Math.Max(0, (sq - sum * mean) / (n - 1))) : 0, n);
    }

    /// <summary>
    /// The phantom's centre in a slice (mm): the centroid of the pixels above half the typical phantom value (the 75th percentile of
    /// the pixels over a tenth of the maximum), and the typical value and the mask's area (mm²). Null when the slice holds no phantom.
    /// </summary>
    public static (double X, double Y, double Typical, double AreaMm2)? PhantomCentre(QaSlice s)
    {
        double max = 0;
        foreach (var v in s.Values) if (double.IsFinite(v) && v > max) max = v;
        if (!(max > 0)) return null;
        var above = new List<float>();
        foreach (var v in s.Values) if (v > 0.1 * max) above.Add(v);
        if (above.Count < 16) return null;
        above.Sort();
        double typical = above[(int)(above.Count * 0.75)];
        double sx = 0, sy = 0;
        int n = 0;
        for (int r = 0; r < s.Rows; r++)
            for (int c = 0; c < s.Columns; c++)
                if (s.Values[r * s.Columns + c] > 0.5 * typical)
                {
                    sx += c;
                    sy += r;
                    n++;
                }
        if (n == 0) return null;
        return (s.PositionMm[0] + sx / n * s.ColumnSpacingMm, s.PositionMm[1] + sy / n * s.RowSpacingMm, typical, n * s.ColumnSpacingMm * s.RowSpacingMm);
    }

    /// <summary>
    /// Moves a nominal ROI centre to the position within <paramref name="searchMm"/> where the mean of a disc of <paramref name="probeMm"/> is
    /// highest (<paramref name="hot"/>) or lowest, in 1 pixel steps: the phantom is never placed exactly as the table says.
    /// </summary>
    public static (double X, double Y) Snap(QaSlice s, double x, double y, double probeMm, double searchMm, bool hot)
    {
        double step = Math.Min(s.ColumnSpacingMm, s.RowSpacingMm);
        (double X, double Y) best = (x, y);
        double bestValue = double.NaN;
        for (double dy = -searchMm; dy <= searchMm + 1e-9; dy += step)
            for (double dx = -searchMm; dx <= searchMm + 1e-9; dx += step)
            {
                if (dx * dx + dy * dy > searchMm * searchMm) continue;
                double m = Disc(s, x + dx, y + dy, probeMm).Mean;
                if (!double.IsFinite(m)) continue;
                if (double.IsNaN(bestValue) || (hot ? m > bestValue : m < bestValue))
                {
                    bestValue = m;
                    best = (x + dx, y + dy);
                }
            }
        return best;
    }
}
