using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// Traces every pixel ray of a planar radiograph through a labelled voxel grid (a real-CT anatomy, or a voxelised phantom) by
/// voxel walking (Amanatides and Woo, Eurographics 1987): each voxel crossed adds its chord to its label's material, weighted by
/// the voxel's density scale (the grid's density volume when it has one, else the label's). Label 0 is the world material. Mixed
/// voxels split the chord by their label fractions.
/// </summary>
public sealed class VoxelRadiographTracer : IRadiographTracer
{
    private readonly VoxelGrid _grid;
    private readonly ushort[] _labels;
    private readonly float[]? _density;
    private readonly int[] _materialOfLabel;   // −1 for the world label
    private readonly double[] _densityOfLabel;
    private readonly int[] _mixedIndex;
    private readonly MixedVoxel[] _mixed;
    private readonly ulong[] _mixedBits;
    private readonly string[] _materialKeys;

    /// <summary>A tracer for <paramref name="grid"/> (in the scanner frame).</summary>
    public VoxelRadiographTracer(VoxelGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        _grid = grid;
        _labels = grid.Labels.ToArray();
        _density = grid.HasDensityScale ? grid.DensityScale.ToArray() : null;
        var keys = new List<string>();
        _materialOfLabel = new int[grid.LabelTable.Count];
        _densityOfLabel = new double[grid.LabelTable.Count];
        for (int l = 0; l < grid.LabelTable.Count; l++)
        {
            RasterLabel label = grid.LabelTable[l];
            _densityOfLabel[l] = label.DensityScale;
            if (l == 0) { _materialOfLabel[l] = -1; continue; }
            int i = keys.IndexOf(label.MaterialKey);
            if (i < 0) { keys.Add(label.MaterialKey); i = keys.Count - 1; }
            _materialOfLabel[l] = i;
        }
        _materialKeys = keys.ToArray();
        WorldMaterialKey = grid.LabelTable[0].MaterialKey;
        _mixedIndex = grid.MixedVoxelIndices.ToArray();
        _mixed = grid.MixedVoxels.ToArray();
        _mixedBits = new ulong[(_labels.Length + 63) / 64];
        foreach (int i in _mixedIndex) _mixedBits[i >> 6] |= 1UL << (i & 63);
    }

    /// <inheritdoc />
    public IReadOnlyList<string> MaterialKeys => _materialKeys;

    /// <inheritdoc />
    public string WorldMaterialKey { get; }

    /// <inheritdoc />
    public long TraceAll(ProjectionGeometry geometry, RadiographTracer.PixelSink sink, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(sink);
        geometry.Validate();
        long steps = 0;
        int materials = _materialKeys.Length;
        Parallel.For(0, geometry.Rows, ParallelLimits.Options(maxDegreeOfParallelism, cancellationToken),
            () => (Length: new double[materials], Weighted: new double[materials], Steps: 0L),
            (row, _, local) =>
            {
                for (int col = 0; col < geometry.Columns; col++)
                {
                    Vec3 to = geometry.PixelCentre(col, row);
                    double length = (to - geometry.Source).Length;
                    double covered = Trace(geometry.Source, to, local.Length, local.Weighted, ref local.Steps);
                    sink(row * geometry.Columns + col, length, covered, local.Length, local.Weighted);
                }
                return local;
            },
            local => Interlocked.Add(ref steps, local.Steps));
        return steps;
    }

    /// <summary>Fills the per-material lengths for the segment <paramref name="from"/> → <paramref name="to"/>; returns the non-world length (mm).</summary>
    internal double Trace(Vec3 from, Vec3 to, double[] length, double[] weighted, ref long steps)
    {
        Array.Clear(length);
        Array.Clear(weighted);
        VoxelGridGeometry g = _grid.Geometry;
        Vec3 d = to - from;
        double total = d.Length;
        if (total <= 0) return 0;
        double[] lo = [g.OriginMm.X - g.SpacingMm.X / 2, g.OriginMm.Y - g.SpacingMm.Y / 2, g.OriginMm.Z - g.SpacingMm.Z / 2];
        double[] s = [g.SpacingMm.X, g.SpacingMm.Y, g.SpacingMm.Z];
        int[] n = [g.Nx, g.Ny, g.Nz];
        double[] o = [from.X, from.Y, from.Z], dir = [d.X, d.Y, d.Z];

        // Clip the segment (parameter 0..1) to the grid box.
        double t0 = 0, t1 = 1;
        for (int a = 0; a < 3; a++)
        {
            double hi = lo[a] + n[a] * s[a];
            if (dir[a] == 0)
            {
                if (o[a] < lo[a] || o[a] >= hi) return 0;
                continue;
            }
            double ta = (lo[a] - o[a]) / dir[a], tb = (hi - o[a]) / dir[a];
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = Math.Max(t0, ta);
            t1 = Math.Min(t1, tb);
        }
        if (!(t1 > t0)) return 0;

        Span<int> cell = stackalloc int[3];
        Span<int> step = stackalloc int[3];
        Span<double> tMax = stackalloc double[3];
        Span<double> tDelta = stackalloc double[3];
        double tMid = t0 + 1e-9;
        for (int a = 0; a < 3; a++)
        {
            double p = o[a] + dir[a] * tMid;
            cell[a] = Math.Clamp((int)Math.Floor((p - lo[a]) / s[a]), 0, n[a] - 1);
            if (dir[a] > 0) { step[a] = 1; tMax[a] = (lo[a] + (cell[a] + 1) * s[a] - o[a]) / dir[a]; tDelta[a] = s[a] / dir[a]; }
            else if (dir[a] < 0) { step[a] = -1; tMax[a] = (lo[a] + cell[a] * s[a] - o[a]) / dir[a]; tDelta[a] = -s[a] / dir[a]; }
            else { step[a] = 0; tMax[a] = double.PositiveInfinity; tDelta[a] = double.PositiveInfinity; }
        }

        double t = t0, covered = 0;
        while (t < t1)
        {
            int axis = tMax[0] <= tMax[1] ? (tMax[0] <= tMax[2] ? 0 : 2) : (tMax[1] <= tMax[2] ? 1 : 2);
            double next = Math.Min(tMax[axis], t1);
            double chord = (next - t) * total;
            if (chord > 0)
            {
                int index = cell[0] + n[0] * (cell[1] + n[1] * cell[2]);
                covered += Add(index, chord, length, weighted);
                steps++;
            }
            t = next;
            cell[axis] += step[axis];
            if (cell[axis] < 0 || cell[axis] >= n[axis]) break;
            tMax[axis] += tDelta[axis];
        }
        return covered;
    }

    private double Add(int index, double chord, double[] length, double[] weighted)
    {
        if ((_mixedBits[index >> 6] & (1UL << (index & 63))) != 0)
        {
            MixedVoxel mixed = _mixed[Array.BinarySearch(_mixedIndex, index)];
            double covered = 0;
            for (int i = 0; i < mixed.Count; i++)
            {
                ushort label = mixed.Label(i);
                int m = _materialOfLabel[label];
                if (m < 0) continue;
                double part = chord * mixed.Fraction(i);
                length[m] += part;
                weighted[m] += part * (_density?[index] ?? _densityOfLabel[label]);
                covered += part;
            }
            return covered;
        }
        ushort l = _labels[index];
        int material = _materialOfLabel[l];
        if (material < 0) return 0;
        length[material] += chord;
        weighted[material] += chord * (_density?[index] ?? _densityOfLabel[l]);
        return chord;
    }
}
