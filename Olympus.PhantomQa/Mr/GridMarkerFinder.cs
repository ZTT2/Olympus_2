namespace Olympus.PhantomQa.Mr;

/// <summary>One control point of a grid phantom found in the images: its sub-voxel centre in the patient frame (mm), peak signal and size in voxels.</summary>
public sealed record GridMarker(double X, double Y, double Z, double Peak, int Voxels)
{
    public double[] Position => [X, Y, Z];
}

/// <summary>
/// Finds the control points (markers) of a 3D grid phantom in an MR volume (B4.05). MR signal is shaded by the coil and B1, so a voxel
/// is judged against its own neighbourhood, not one global threshold: in a box about one grid spacing wide (separable running maximum
/// and minimum) a voxel belongs to a marker when it is at or above half way between the box's minimum and maximum (local half maximum)
/// and the box's range clears the noise (several times the noise SD, estimated from neighbouring-voxel differences). Six-connected voxels
/// form a candidate; it is a marker when its brightest voxel is the brightest of its own box, at least two voxels reach a quarter of its peak, it is smaller
/// than 0.6 of a spacing on every axis and does not touch the edge of the volume. The centre is the intensity-weighted centroid over the
/// candidate's box widened by a voxel, with weights above a quarter of the way from the local background to the peak, so the weights
/// fall to zero smoothly and the centre is found to a fraction of a voxel. Dark markers (signal voids in a fluid-filled phantom) are
/// found the same way on the inverted values.
/// </summary>
internal static class GridMarkerFinder
{
    /// <summary>The fraction of the local range a voxel must reach to be a marker voxel (local half maximum).</summary>
    public const double HalfMaximum = 0.5;

    /// <summary>The fraction of the local range below which a voxel adds nothing to the centroid.</summary>
    public const double CentroidFloor = 0.25;

    /// <summary>The local range must be at least this many noise SDs.</summary>
    public const double NoiseSds = 8;

    /// <summary>The local range must also be at least this fraction of the volume's range (median to 99.99th percentile).</summary>
    public const double RangeFraction = 0.04;

    /// <summary>A marker spans at most this fraction of the grid spacing on every axis.</summary>
    public const double MaxExtentOfSpacing = 0.6;

    /// <summary>
    /// A marker has at least this many voxels above a quarter of the way from the local background to its peak (a marker about the size of
    /// a voxel may have only one voxel above half maximum, but its neighbours still carry signal; a lone noise spike does not).
    /// </summary>
    public const int MinVoxels = 2;

    public static IReadOnlyList<GridMarker> Find(MrStack stack, double spacingMm, bool darkMarkers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stack);
        int nx = stack.Nx, ny = stack.Ny, nz = stack.Nz, n = stack.Values.Length;
        var values = stack.Values;
        if (darkMarkers)
        {
            float top = float.MinValue;
            foreach (var v in values) if (v > top) top = v;
            values = new float[n];
            for (int i = 0; i < n; i++) values[i] = top - stack.Values[i];
        }
        int hx = Half(spacingMm, stack.Dx), hy = Half(spacingMm, stack.Dy), hz = Half(spacingMm, stack.Dz);
        var max = BoxFilter.Extreme(values, nx, ny, nz, hx, hy, hz, max: true, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var min = BoxFilter.Extreme(values, nx, ny, nz, hx, hy, hz, max: false, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var (median, top9999, sigma) = Levels(values, nx);
        double floor = Math.Max(NoiseSds * sigma, RangeFraction * (top9999 - median));
        if (!(floor > 0)) return [];

        var candidate = new bool[n];
        for (int i = 0; i < n; i++)
        {
            float range = max[i] - min[i];
            candidate[i] = range >= floor && values[i] >= min[i] + HalfMaximum * range;
        }

        int maxVx = (int)Math.Floor(MaxExtentOfSpacing * spacingMm / stack.Dx) + 1, maxVy = (int)Math.Floor(MaxExtentOfSpacing * spacingMm / stack.Dy) + 1,
            maxVz = (int)Math.Floor(MaxExtentOfSpacing * spacingMm / stack.Dz) + 1;
        long maxVoxels = (long)maxVx * maxVy * maxVz;
        var markers = new List<GridMarker>();
        var queue = new Stack<int>();
        var voxels = new List<int>();
        int slice = nx * ny;
        for (int start = 0; start < n; start++)
        {
            if (!candidate[start]) continue;
            if ((start & 0xFFFF) == 0) cancellationToken.ThrowIfCancellationRequested();
            candidate[start] = false;
            queue.Push(start);
            voxels.Clear();
            bool tooBig = false, edge = false;
            int i0 = int.MaxValue, i1 = -1, j0 = int.MaxValue, j1 = -1, k0 = int.MaxValue, k1 = -1, peakAt = start;
            while (queue.Count > 0)
            {
                int at = queue.Pop();
                int k = at / slice, j = at % slice / nx, i = at % nx;
                if (!tooBig)
                {
                    voxels.Add(at);
                    if (voxels.Count > maxVoxels) tooBig = true;
                }
                if (values[at] > values[peakAt]) peakAt = at;
                i0 = Math.Min(i0, i); i1 = Math.Max(i1, i); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j); k0 = Math.Min(k0, k); k1 = Math.Max(k1, k);
                if (i == 0 || j == 0 || i == nx - 1 || j == ny - 1 || (nz > 1 && (k == 0 || k == nz - 1))) edge = true;
                if (i > 0) Visit(at - 1);
                if (i < nx - 1) Visit(at + 1);
                if (j > 0) Visit(at - nx);
                if (j < ny - 1) Visit(at + nx);
                if (k > 0) Visit(at - slice);
                if (k < nz - 1) Visit(at + slice);
            }
            if (tooBig || edge) continue;
            if (i1 - i0 + 1 > maxVx || j1 - j0 + 1 > maxVy || k1 - k0 + 1 > maxVz) continue;
            if (values[peakAt] < max[peakAt]) continue;
            double background = min[peakAt], peak = values[peakAt], cut = background + CentroidFloor * (peak - background);
            double sw = 0, si = 0, sj = 0, sk = 0;
            int weighted = 0;
            for (int k = Math.Max(0, k0 - 1); k <= Math.Min(nz - 1, k1 + 1); k++)
                for (int j = Math.Max(0, j0 - 1); j <= Math.Min(ny - 1, j1 + 1); j++)
                    for (int i = Math.Max(0, i0 - 1); i <= Math.Min(nx - 1, i1 + 1); i++)
                    {
                        double w = values[stack.Index(i, j, k)] - cut;
                        if (w <= 0) continue;
                        sw += w; si += w * i; sj += w * j; sk += w * k;
                        weighted++;
                    }
            if (!(sw > 0) || weighted < MinVoxels) continue;
            var p = stack.At(si / sw, sj / sw, sk / sw);
            markers.Add(new GridMarker(p[0], p[1], p[2], peak - background, voxels.Count));
        }
        return markers;

        void Visit(int at)
        {
            if (!candidate[at]) return;
            candidate[at] = false;
            queue.Push(at);
        }
    }

    /// <summary>The half width of a box one spacing wide, in voxels of size <paramref name="voxelMm"/> (at least 1).</summary>
    private static int Half(double spacingMm, double voxelMm) => Math.Max(1, (int)Math.Round(spacingMm / 2 / Math.Max(voxelMm, 1e-6)));

    /// <summary>The median and 99.99th percentile of the values (sampled), and the noise SD from neighbouring-voxel differences (1.4826 · MAD / √2).</summary>
    internal static (double Median, double Top, double Sigma) Levels(float[] values, int nx)
    {
        int step = Math.Max(1, values.Length / 2_000_000);
        var sample = new List<float>(values.Length / step + 1);
        var diffs = new List<float>(values.Length / step + 1);
        for (int i = 0; i < values.Length; i += step)
        {
            sample.Add(values[i]);
            if ((i + 1) % nx != 0 && i + 1 < values.Length) diffs.Add(Math.Abs(values[i + 1] - values[i]));
        }
        sample.Sort();
        diffs.Sort();
        double median = sample[sample.Count / 2], top = sample[Math.Min(sample.Count - 1, (int)(0.9999 * sample.Count))];
        // the median absolute difference of two independent noisy voxels is 0.6745·√2·σ
        double mad = diffs.Count == 0 ? 0 : diffs[diffs.Count / 2];
        return (median, top, mad / (0.6745 * Math.Sqrt(2)));
    }
}

/// <summary>Separable running maximum or minimum over a box (monotonic queue per line, O(1) per voxel per axis).</summary>
internal static class BoxFilter
{
    public static float[] Extreme(float[] values, int nx, int ny, int nz, int hx, int hy, int hz, bool max, CancellationToken cancellationToken = default)
    {
        var a = Pass(values, nx, ny, nz, 0, hx, max, cancellationToken);
        var b = Pass(a, nx, ny, nz, 1, hy, max, cancellationToken);
        return nz > 1 ? Pass(b, nx, ny, nz, 2, hz, max, cancellationToken) : b;
    }

    private static float[] Pass(float[] src, int nx, int ny, int nz, int axis, int half, bool max, CancellationToken cancellationToken)
    {
        var dst = new float[src.Length];
        int len = axis == 0 ? nx : axis == 1 ? ny : nz, stride = axis == 0 ? 1 : axis == 1 ? nx : nx * ny;
        int lines = src.Length / len;
        Parallel.For(0, lines, new ParallelOptions { CancellationToken = cancellationToken }, () => new int[len], (line, _, queue) =>
        {
            int start = axis switch
            {
                0 => line * nx,
                1 => line % nx + line / nx * nx * ny,
                _ => line,
            };
            int head = 0, tail = 0, next = 0;
            for (int p = 0; p < len; p++)
            {
                int hi = Math.Min(len - 1, p + half);
                while (next <= hi)
                {
                    float v = src[start + next * stride];
                    while (tail > head && (max ? src[start + queue[tail - 1] * stride] <= v : src[start + queue[tail - 1] * stride] >= v)) tail--;
                    queue[tail++] = next++;
                }
                while (queue[head] < p - half) head++;
                dst[start + p * stride] = src[start + queue[head] * stride];
            }
            return queue;
        }, _ => { });
        return dst;
    }
}
