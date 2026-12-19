namespace Olympus.PhantomQa.Nm;

/// <summary>A compact bright source found in a volume: its centroid (mm, patient frame), peak value and size.</summary>
public sealed record PointSource(double XMm, double YMm, double ZMm, double Peak, int Voxels, double ExtentMm);

/// <summary>
/// Finds point sources (a small bright object) in a reconstructed volume: voxels above a share of the way from the background (the median)
/// to the maximum, joined in 26-connected groups; a group wider than <c>maxExtentMm</c> (a table, a phantom wall) is set aside and the
/// search repeated without it. Each source's centroid is the intensity-weighted mean of its voxels above the cut (background subtracted).
/// </summary>
public static class PointSources
{
    public static IReadOnlyList<PointSource> Find(IReadOnlyList<QaSlice> slices, double thresholdFraction = 0.5, double maxExtentMm = 30, int maxCount = 12)
    {
        ArgumentNullException.ThrowIfNull(slices);
        if (slices.Count == 0) return [];
        var first = slices[0];
        int rows = first.Rows, cols = first.Columns, n = rows * cols;
        // the background: the median of a sample
        var sample = new List<float>();
        int stride = Math.Max(1, slices.Count * n / 20000);
        for (int k = 0; k < slices.Count; k++)
            for (int i = (k % stride); i < n; i += stride) sample.Add(slices[k].Values[i]);
        sample.Sort();
        double bg = sample[sample.Count / 2];
        var excluded = new HashSet<long>();
        for (int round = 0; round < 8; round++)
        {
            double max = double.MinValue;
            for (int k = 0; k < slices.Count; k++)
                for (int i = 0; i < n; i++)
                {
                    double v = slices[k].Values[i];
                    if (double.IsFinite(v) && v > max && (excluded.Count == 0 || !excluded.Contains((long)k * n + i))) max = v;
                }
            if (!(max > bg)) return [];
            double cut = bg + thresholdFraction * (max - bg);
            var above = new HashSet<long>();
            for (int k = 0; k < slices.Count; k++)
                for (int i = 0; i < n; i++)
                    if (slices[k].Values[i] > cut && (excluded.Count == 0 || !excluded.Contains((long)k * n + i))) above.Add((long)k * n + i);
            var groups = Group(above, slices.Count, rows, cols);
            var big = groups.Where(g => Extent(g, slices, cols) > maxExtentMm).ToList();
            if (big.Count > 0)
            {
                foreach (var g in big) foreach (var v in g) excluded.Add(v);
                continue;
            }
            var found = new List<PointSource>();
            foreach (var g in groups)
            {
                double w = 0, sx = 0, sy = 0, sz = 0, peak = double.MinValue;
                foreach (long v in g)
                {
                    int k = (int)(v / n), i = (int)(v % n), r = i / cols, c = i % cols;
                    double value = slices[k].Values[i], weight = Math.Max(value - bg, 0);
                    peak = Math.Max(peak, value);
                    w += weight;
                    sx += weight * (slices[k].PositionMm[0] + c * slices[k].ColumnSpacingMm);
                    sy += weight * (slices[k].PositionMm[1] + r * slices[k].RowSpacingMm);
                    sz += weight * NuclearImages.Z(slices[k]);
                }
                if (w > 0) found.Add(new PointSource(sx / w, sy / w, sz / w, peak, g.Count, Extent(g, slices, cols)));
            }
            return found.OrderByDescending(s => s.Peak).Take(maxCount).ToList();
        }
        return [];
    }

    private static double Extent(List<long> group, IReadOnlyList<QaSlice> slices, int cols)
    {
        int n = slices[0].Rows * cols;
        double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue;
        foreach (long v in group)
        {
            int k = (int)(v / n), i = (int)(v % n);
            double x = slices[k].PositionMm[0] + (i % cols) * slices[k].ColumnSpacingMm, y = slices[k].PositionMm[1] + (i / cols) * slices[k].RowSpacingMm, z = NuclearImages.Z(slices[k]);
            x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); z0 = Math.Min(z0, z); z1 = Math.Max(z1, z);
        }
        return Math.Max(x1 - x0, Math.Max(y1 - y0, z1 - z0));
    }

    private static List<List<long>> Group(HashSet<long> above, int depth, int rows, int cols)
    {
        int n = rows * cols;
        var seen = new HashSet<long>();
        var groups = new List<List<long>>();
        foreach (long start in above)
        {
            if (!seen.Add(start)) continue;
            var group = new List<long>();
            var queue = new Queue<long>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                long v = queue.Dequeue();
                group.Add(v);
                int k = (int)(v / n), i = (int)(v % n), r = i / cols, c = i % cols;
                for (int dk = -1; dk <= 1; dk++)
                    for (int dr = -1; dr <= 1; dr++)
                        for (int dc = -1; dc <= 1; dc++)
                        {
                            int kk = k + dk, rr = r + dr, cc = c + dc;
                            if ((dk | dr | dc) == 0 || kk < 0 || kk >= depth || rr < 0 || rr >= rows || cc < 0 || cc >= cols) continue;
                            long u = (long)kk * n + rr * cols + cc;
                            if (above.Contains(u) && seen.Add(u)) queue.Enqueue(u);
                        }
            }
            groups.Add(group);
        }
        return groups;
    }
}
