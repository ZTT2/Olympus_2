using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Ct;

/// <summary>A circle in the patient frame, mm.</summary>
public readonly record struct Circle(double XMm, double YMm, double RadiusMm);

/// <summary>A connected group of pixels: its centroid (patient frame, mm) and area (mm²).</summary>
public readonly record struct Blob(double XMm, double YMm, double AreaMm2);

/// <summary>Per-slice image geometry for the locators: bilinear sampling, the phantom's edge circle and connected blobs.</summary>
public static class SliceGeometry
{
    /// <summary>The phantom edge is where the image crosses this, HU (half-way between air and water).</summary>
    public const float EdgeHu = -500f;

    /// <summary>Rays cast to find the edge.</summary>
    public const int RayCount = 360;

    /// <summary>The edge circle needs at least this many rays to hit the edge inside the image.</summary>
    public const int MinEdgePoints = 90;

    /// <summary>The value at (x, y) mm on slice <paramref name="s"/>, bilinear; NaN outside the image.</summary>
    public static double Sample(CtImageVolume v, int s, double xMm, double yMm)
    {
        double col = (xMm - v.FirstPixelCentreMm.X) / v.PixelSpacingMm, row = (yMm - v.FirstPixelCentreMm.Y) / v.PixelSpacingMm;
        if (col < 0 || row < 0 || col > v.Columns - 1 || row > v.Rows - 1) return double.NaN;
        int c0 = Math.Min((int)col, v.Columns - 2), r0 = Math.Min((int)row, v.Rows - 2);
        double fc = col - c0, fr = row - r0;
        int i = (s * v.Rows + r0) * v.Columns + c0;
        double top = v.Hu[i] * (1 - fc) + v.Hu[i + 1] * fc, bottom = v.Hu[i + v.Columns] * (1 - fc) + v.Hu[i + v.Columns + 1] * fc;
        return top * (1 - fr) + bottom * fr;
    }

    /// <summary>
    /// The phantom's outer edge on slice <paramref name="s"/> as a least-squares circle: rays from the centroid of the phantom pixels,
    /// each stopping where the image first drops below <see cref="EdgeHu"/> between 60 % and 140 % of the expected radius; rays that leave
    /// the image (a clipped field of view) or cross the table are dropped as outliers; a second pass casts from the fitted centre.
    /// Null when there are too few edge points or no fit.
    /// </summary>
    public static Circle? EdgeCircle(CtImageVolume v, int s, double expectedRadiusMm)
    {
        ArgumentNullException.ThrowIfNull(v);
        double sx = 0, sy = 0;
        long count = 0;
        int plane = s * v.Rows * v.Columns;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
                if (v.Hu[plane + row * v.Columns + col] > EdgeHu)
                {
                    sx += col;
                    sy += row;
                    count++;
                }
        if (count == 0) return null;
        double cx = v.FirstPixelCentreMm.X + sx / count * v.PixelSpacingMm, cy = v.FirstPixelCentreMm.Y + sy / count * v.PixelSpacingMm;
        Circle? fit = null;
        for (int pass = 0; pass < 2; pass++)
        {
            var points = EdgePoints(v, s, cx, cy, expectedRadiusMm);
            if (points.Count < MinEdgePoints) return null;
            fit = FitCircle(points);
            if (fit is not { } f) return null;
            (cx, cy) = (f.XMm, f.YMm);
        }
        return fit;
    }

    private static List<(double X, double Y)> EdgePoints(CtImageVolume v, int s, double cx, double cy, double expectedRadiusMm)
    {
        var points = new List<(double, double)>(RayCount);
        double step = v.PixelSpacingMm / 2, start = 0.6 * expectedRadiusMm, end = 1.4 * expectedRadiusMm;
        for (int k = 0; k < RayCount; k++)
        {
            double a = 2 * Math.PI * k / RayCount, dx = Math.Cos(a), dy = Math.Sin(a);
            double prevR = start, prev = Sample(v, s, cx + dx * start, cy + dy * start);
            if (!(prev > EdgeHu)) continue;
            for (double r = start + step; r <= end; r += step)
            {
                double value = Sample(v, s, cx + dx * r, cy + dy * r);
                if (double.IsNaN(value)) break; // the ray leaves the image
                if (value < EdgeHu)
                {
                    double at = prevR + (EdgeHu - prev) / (value - prev) * (r - prevR);
                    points.Add((cx + dx * at, cy + dy * at));
                    break;
                }
                (prevR, prev) = (r, value);
            }
        }
        return points;
    }

    /// <summary>Least-squares (Kåsa) circle through <paramref name="points"/>, refitted without outliers (more than 2 mm or 3 × the median residual).</summary>
    internal static Circle? FitCircle(IReadOnlyList<(double X, double Y)> points)
    {
        var p = points.ToList();
        Circle? fit = null;
        for (int iteration = 0; iteration < 5 && p.Count >= 3; iteration++)
        {
            if (Kasa(p) is not { } f) return fit;
            fit = f;
            var residuals = p.Select(q => Math.Abs(Math.Sqrt((q.X - f.XMm) * (q.X - f.XMm) + (q.Y - f.YMm) * (q.Y - f.YMm)) - f.RadiusMm)).ToArray();
            double median = residuals.Order().ElementAt(residuals.Length / 2), limit = Math.Max(2.0, 3 * median);
            var kept = p.Where((_, i) => residuals[i] <= limit).ToList();
            if (kept.Count == p.Count) break;
            p = kept;
        }
        return fit;
    }

    private static Circle? Kasa(List<(double X, double Y)> p)
    {
        // x² + y² = 2a x + 2b y + c, solved by the normal equations; r² = c + a² + b²
        double sxx = 0, sxy = 0, syy = 0, sx = 0, sy = 0, sxz = 0, syz = 0, sz = 0, n = p.Count;
        foreach (var (x, y) in p)
        {
            double z = x * x + y * y;
            sxx += x * x; sxy += x * y; syy += y * y; sx += x; sy += y; sxz += x * z; syz += y * z; sz += z;
        }
        double[,] m = { { 2 * sxx, 2 * sxy, sx }, { 2 * sxy, 2 * syy, sy }, { 2 * sx, 2 * sy, n } };
        double[] rhs = [sxz, syz, sz];
        if (Solve3(m, rhs) is not { } s) return null;
        double r2 = s[2] + s[0] * s[0] + s[1] * s[1];
        return r2 > 0 ? new Circle(s[0], s[1], Math.Sqrt(r2)) : null;
    }

    private static double[]? Solve3(double[,] a, double[] b)
    {
        double Det(double[,] m) => m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0])
                                   + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
        double d = Det(a);
        if (Math.Abs(d) < 1e-12) return null;
        var x = new double[3];
        for (int c = 0; c < 3; c++)
        {
            var mc = (double[,])a.Clone();
            for (int r = 0; r < 3; r++) mc[r, c] = b[r];
            x[c] = Det(mc) / d;
        }
        return x;
    }

    /// <summary>The 4-connected groups of pixels of slice <paramref name="s"/> within <paramref name="maxRadiusMm"/> of <paramref name="centre"/> that <paramref name="select"/> picks.</summary>
    public static IReadOnlyList<Blob> Blobs(CtImageVolume v, int s, Func<float, bool> select, Circle centre, double maxRadiusMm)
    {
        ArgumentNullException.ThrowIfNull(v);
        return Blobs(v, v.Hu.AsSpan(s * v.Rows * v.Columns, v.Rows * v.Columns), select, centre, maxRadiusMm);
    }

    /// <summary>Slice <paramref name="s"/> averaged over a square about <paramref name="widthMm"/> wide (summed-area table), so finely patterned objects read as solid.</summary>
    public static float[] BoxFiltered(CtImageVolume v, int s, double widthMm)
    {
        ArgumentNullException.ThrowIfNull(v);
        int cols = v.Columns, rows = v.Rows, plane = s * rows * cols, h = Math.Max(1, (int)Math.Round(widthMm / v.PixelSpacingMm / 2));
        var sum = new double[(rows + 1) * (cols + 1)];
        for (int r = 0; r < rows; r++)
        {
            double run = 0;
            for (int c = 0; c < cols; c++)
            {
                run += v.Hu[plane + r * cols + c];
                sum[(r + 1) * (cols + 1) + c + 1] = sum[r * (cols + 1) + c + 1] + run;
            }
        }
        var result = new float[rows * cols];
        for (int r = 0; r < rows; r++)
        {
            int r0 = Math.Max(0, r - h), r1 = Math.Min(rows, r + h + 1);
            for (int c = 0; c < cols; c++)
            {
                int c0 = Math.Max(0, c - h), c1 = Math.Min(cols, c + h + 1);
                double total = sum[r1 * (cols + 1) + c1] - sum[r0 * (cols + 1) + c1] - sum[r1 * (cols + 1) + c0] + sum[r0 * (cols + 1) + c0];
                result[r * cols + c] = (float)(total / ((r1 - r0) * (c1 - c0)));
            }
        }
        return result;
    }

    /// <summary>The 4-connected groups of pixels of <paramref name="plane"/> (one slice of <paramref name="v"/>'s grid) within <paramref name="maxRadiusMm"/> of <paramref name="centre"/> that <paramref name="select"/> picks.</summary>
    public static IReadOnlyList<Blob> Blobs(CtImageVolume v, ReadOnlySpan<float> plane, Func<float, bool> select, Circle centre, double maxRadiusMm)
    {
        ArgumentNullException.ThrowIfNull(v);
        ArgumentNullException.ThrowIfNull(select);
        int cols = v.Columns, rows = v.Rows;
        double ps = v.PixelSpacingMm;
        var mask = new bool[rows * cols];
        for (int row = 0; row < rows; row++)
        {
            double y = v.FirstPixelCentreMm.Y + row * ps - centre.YMm;
            for (int col = 0; col < cols; col++)
            {
                double x = v.FirstPixelCentreMm.X + col * ps - centre.XMm;
                if (x * x + y * y <= maxRadiusMm * maxRadiusMm && select(plane[row * cols + col])) mask[row * cols + col] = true;
            }
        }
        var blobs = new List<Blob>();
        var stack = new Stack<int>();
        for (int i = 0; i < mask.Length; i++)
        {
            if (!mask[i]) continue;
            mask[i] = false;
            stack.Push(i);
            long n = 0;
            double sx = 0, sy = 0;
            while (stack.Count > 0)
            {
                int j = stack.Pop(), row = j / cols, col = j % cols;
                n++;
                sx += col;
                sy += row;
                if (col > 0 && mask[j - 1]) { mask[j - 1] = false; stack.Push(j - 1); }
                if (col < cols - 1 && mask[j + 1]) { mask[j + 1] = false; stack.Push(j + 1); }
                if (row > 0 && mask[j - cols]) { mask[j - cols] = false; stack.Push(j - cols); }
                if (row < rows - 1 && mask[j + cols]) { mask[j + cols] = false; stack.Push(j + cols); }
            }
            blobs.Add(new Blob(v.FirstPixelCentreMm.X + sx / n * ps, v.FirstPixelCentreMm.Y + sy / n * ps, n * ps * ps));
        }
        return blobs;
    }

    /// <summary>The angle of (x, y) about <paramref name="c"/> in the patient frame, degrees in (−180, 180].</summary>
    public static double AngleDeg(Circle c, double x, double y) => Math.Atan2(y - c.YMm, x - c.XMm) * 180 / Math.PI;

    /// <summary>The distance of (x, y) from <paramref name="c"/>'s centre, mm.</summary>
    public static double Radius(Circle c, double x, double y) => Math.Sqrt((x - c.XMm) * (x - c.XMm) + (y - c.YMm) * (y - c.YMm));

    /// <summary><paramref name="deg"/> wrapped into (−180, 180].</summary>
    public static double Wrap(double deg)
    {
        double w = Math.IEEERemainder(deg, 360);
        return w <= -180 ? w + 360 : w;
    }
}
