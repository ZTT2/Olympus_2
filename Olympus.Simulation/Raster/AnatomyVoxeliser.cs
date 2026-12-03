using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Raster;

/// <summary>
/// Voxelises a compiled phantom by scanlines (Sim Rad DX/MR): for every sub-column (<see cref="SubColumnsPerAxis"/>² per voxel column,
/// at evenly spaced x, y inside the voxel) one ray along +z collects the exact intervals of every region whose bounds cover it, resolves
/// overlaps in winning order (the CT projector's rule, D161), and adds each winning interval's length to the voxels it crosses. A voxel's
/// label fractions are therefore exact along z and sampled <see cref="SubColumnsPerAxis"/>² times across x, y. Much faster than
/// <see cref="PhantomRasterizer"/>'s point queries for mesh anatomy with thousands of structures; the result is the same
/// <see cref="VoxelGrid"/> type (dominant label per voxel, up to four labels per boundary voxel).
/// </summary>
public sealed class AnatomyVoxeliser
{
    /// <summary>Fractions below this are dropped from a mixed voxel (and the rest renormalised).</summary>
    public const float MinFraction = 1e-3f;

    /// <summary>Labels kept per voxel while accumulating (more are merged by dropping the smallest).</summary>
    private const int Slots = 8;

    private readonly CompiledPhantom _phantom;
    private readonly VoxelGridGeometry _grid;

    /// <summary>A voxeliser of <paramref name="phantom"/> onto <paramref name="grid"/> (cubic voxels not required).</summary>
    public AnatomyVoxeliser(CompiledPhantom phantom, VoxelGridGeometry grid, int subColumnsPerAxis = 2)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(grid);
        grid.Validate();
        if (subColumnsPerAxis < 1) throw new ArgumentOutOfRangeException(nameof(subColumnsPerAxis), "At least one sub-column per axis.");
        _phantom = phantom;
        _grid = grid;
        SubColumnsPerAxis = subColumnsPerAxis;
    }

    /// <summary>Sub-columns per voxel along x and along y.</summary>
    public int SubColumnsPerAxis { get; }

    /// <summary>Builds the grid.</summary>
    public VoxelGrid Build(int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        VoxelGridGeometry g = _grid;
        CompiledRegion[] regions = _phantom.ByPriority.Where(r => !r.Bounds.IsEmpty).ToArray();
        int n = SubColumnsPerAxis;
        double zLo = g.OriginMm.Z - g.SpacingMm.Z * 0.5;          // bottom face of slice 0
        double zHi = zLo + g.Nz * g.SpacingMm.Z;
        // Bin the regions by the voxel columns their x, y bounds cover, so a column only tests regions that can reach it.
        List<int>[] byRow = BinByRow(regions, g);

        var labels = new ushort[g.Nx * g.Ny * g.Nz];
        var mixedPerRow = new List<(int Index, MixedVoxel Voxel)>[g.Ny];
        Parallel.For(0, g.Ny, ParallelLimits.Options(maxDegreeOfParallelism, cancellationToken),
            () => new Scratch(g.Nz),
            (j, _, s) =>
            {
                var mixed = new List<(int, MixedVoxel)>();
                double y0 = g.OriginMm.Y + (j - 0.5) * g.SpacingMm.Y;
                CompiledRegion[] rowRegions = byRow[j].Select(r => regions[r]).ToArray();
                for (int i = 0; i < g.Nx; i++)
                {
                    double x0 = g.OriginMm.X + (i - 0.5) * g.SpacingMm.X;
                    s.Clear();
                    for (int sy = 0; sy < n; sy++)
                        for (int sx = 0; sx < n; sx++)
                        {
                            double x = x0 + (sx + 0.5) / n * g.SpacingMm.X, y = y0 + (sy + 0.5) / n * g.SpacingMm.Y;
                            Column(x, y, zLo, zHi, rowRegions, s);
                        }
                    Finish(i, j, n * n, s, labels, mixed);
                }
                mixedPerRow[j] = mixed;
                return s;
            },
            _ => { });

        var all = mixedPerRow.SelectMany(m => m).OrderBy(m => m.Index).ToArray();
        return new VoxelGrid(g, _phantom.Labels, labels, null, all.Select(m => m.Index).ToArray(), all.Select(m => m.Voxel).ToArray());
    }

    /// <summary>Per grid row j, the indices of the regions whose y bounds reach it (x is checked per column).</summary>
    private static List<int>[] BinByRow(CompiledRegion[] regions, VoxelGridGeometry g)
    {
        var rows = new List<int>[g.Ny];
        for (int j = 0; j < g.Ny; j++) rows[j] = [];
        for (int r = 0; r < regions.Length; r++)
        {
            Box3 b = regions[r].Bounds;
            int j0 = Math.Max(0, (int)Math.Floor((b.Min.Y - g.OriginMm.Y) / g.SpacingMm.Y + 0.5));
            int j1 = Math.Min(g.Ny - 1, (int)Math.Floor((b.Max.Y - g.OriginMm.Y) / g.SpacingMm.Y + 0.5));
            for (int j = j0; j <= j1; j++) rows[j].Add(r);
        }
        return rows;
    }

    /// <summary>Traces one sub-column at (x, y) from z = <paramref name="zLo"/> to <paramref name="zHi"/> and adds its winning lengths.</summary>
    private void Column(double x, double y, double zLo, double zHi, CompiledRegion[] regions, Scratch s)
    {
        var ray = new Ray(new Vec3(x, y, zLo), new Vec3(0, 0, 1));
        double length = zHi - zLo;
        s.Covered.Clear();
        foreach (CompiledRegion r in regions)
        {
            Box3 b = r.Bounds;
            if (x < b.Min.X || x > b.Max.X || y < b.Min.Y || y > b.Max.Y || b.Max.Z < zLo || b.Min.Z > zHi) continue;
            s.Hits.Clear();
            r.Solid.Intersect(ray, s.Hits);
            s.Clipped.Clear();
            foreach (Interval iv in s.Hits)
            {
                double lo = Math.Max(iv.TEnter, 0.0), hi = Math.Min(iv.TExit, length);
                if (hi > lo) s.Clipped.Add(new Interval(lo, hi));
            }
            if (s.Clipped.Count == 0) continue;
            s.Fresh.Clear();
            IntervalOps.Difference(s.Clipped, s.Covered, s.Fresh);
            foreach (Interval iv in s.Fresh) Deposit(iv.TEnter, iv.TExit, r.Label, s);
            s.Merged.Clear();
            IntervalOps.Union(s.Covered, s.Clipped, s.Merged);
            (s.Covered, s.Merged) = (s.Merged, s.Covered);
        }
    }

    /// <summary>Adds the interval [t0, t1] (mm above the grid's bottom face) of <paramref name="label"/> to the slices it crosses (in units of one slice).</summary>
    private void Deposit(double t0, double t1, ushort label, Scratch s)
    {
        double dz = _grid.SpacingMm.Z;
        int k0 = Math.Max(0, (int)Math.Floor(t0 / dz)), k1 = Math.Min(_grid.Nz - 1, (int)Math.Floor(t1 / dz));
        for (int k = k0; k <= k1; k++)
        {
            double lo = Math.Max(t0, k * dz), hi = Math.Min(t1, (k + 1) * dz);
            if (hi > lo) s.Add(k, label, (float)((hi - lo) / dz));
        }
    }

    /// <summary>Turns the accumulated column of voxel (i, j) into labels and mixed voxels; the world takes what no region covered.</summary>
    private void Finish(int i, int j, int samples, Scratch s, ushort[] labels, List<(int, MixedVoxel)> mixed)
    {
        VoxelGridGeometry g = _grid;
        Span<ushort> l = stackalloc ushort[Slots + 1];
        Span<float> f = stackalloc float[Slots + 1];
        for (int k = 0; k < g.Nz; k++)
        {
            int count = s.Count[k];
            int index = g.Index(i, j, k);
            if (count == 0) { labels[index] = 0; continue; }
            float covered = 0f;
            for (int q = 0; q < count; q++)
            {
                l[q] = s.Label[k * Slots + q];
                f[q] = s.Amount[k * Slots + q] / samples;
                covered += f[q];
            }
            int m = count;
            if (covered < 1f - MinFraction) { l[m] = 0; f[m] = 1f - covered; m++; }
            // Sort by fraction, largest first (tiny m: insertion sort).
            for (int a = 1; a < m; a++)
                for (int b = a; b > 0 && f[b] > f[b - 1]; b--) { (f[b], f[b - 1]) = (f[b - 1], f[b]); (l[b], l[b - 1]) = (l[b - 1], l[b]); }
            labels[index] = l[0];
            int keep = 0;
            float kept = 0f;
            while (keep < Math.Min(m, MixedVoxel.MaxLabels) && f[keep] >= MinFraction) { kept += f[keep]; keep++; }
            if (keep < 2) continue;
            for (int q = 0; q < keep; q++) f[q] /= kept;
            mixed.Add((index, new MixedVoxel(l[..keep], f[..keep])));
        }
    }

    /// <summary>Per-thread accumulators for one voxel column: up to <see cref="Slots"/> (label, amount) pairs per slice.</summary>
    private sealed class Scratch(int nz)
    {
        public readonly ushort[] Label = new ushort[nz * Slots];
        public readonly float[] Amount = new float[nz * Slots];
        public readonly int[] Count = new int[nz];
        public List<Interval> Hits = [];
        public List<Interval> Clipped = [];
        public List<Interval> Covered = [];
        public List<Interval> Fresh = [];
        public List<Interval> Merged = [];

        public void Clear() => Array.Clear(Count);

        public void Add(int k, ushort label, float amount)
        {
            int baseIndex = k * Slots, count = Count[k];
            for (int q = 0; q < count; q++)
                if (Label[baseIndex + q] == label) { Amount[baseIndex + q] += amount; return; }
            if (count < Slots) { Label[baseIndex + count] = label; Amount[baseIndex + count] = amount; Count[k] = count + 1; return; }
            // Full: replace the smallest if the newcomer is larger (a voxel rarely holds more than a few structures).
            int smallest = 0;
            for (int q = 1; q < Slots; q++) if (Amount[baseIndex + q] < Amount[baseIndex + smallest]) smallest = q;
            if (amount > Amount[baseIndex + smallest]) { Label[baseIndex + smallest] = label; Amount[baseIndex + smallest] = amount; }
        }
    }
}
