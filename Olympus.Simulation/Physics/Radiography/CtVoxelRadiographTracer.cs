using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// Traces every pixel ray of a planar radiograph through a real patient's CT (<see cref="CtVoxelVolume"/>) by voxel walking
/// (Amanatides and Woo, Eurographics 1987): each voxel crossed becomes D218's transport tissues (<see cref="VoxelTissueMap"/>, with the
/// body's organ labels when given), and adds its chord to each tissue it holds, weighted by that tissue's share of its nominal density.
/// The radiograph works in LPS (+y posterior); the volume's phantom frame has +y anterior (<see cref="PhantomToLps"/>).
/// </summary>
public sealed class CtVoxelRadiographTracer : IRadiographTracer
{
    /// <summary>The volume's phantom frame (+x patient left, +y anterior, +z head) to the radiograph's LPS frame: y reversed.</summary>
    public static Transform3 PhantomToLps { get; } = new(1, 0, 0, 0, -1, 0, 0, 0, 1, Vec3.Zero);

    private const int Tissues = VoxelTissueMap.Iodine; // lung, adipose, soft tissue, blood, cortical bone: no contrast in a radiograph

    private readonly CtVoxelVolume _volume;
    private readonly BodyLabels? _labels;
    private readonly VoxelTissueMap.LabelKind[]? _kinds;
    private readonly double[] _density = new double[Tissues];
    private readonly string[] _materialKeys;

    /// <summary>A tracer for <paramref name="volume"/> with its organ <paramref name="labels"/> (null: CT numbers alone).</summary>
    public CtVoxelRadiographTracer(CtVoxelVolume volume, BodyLabels? labels = null)
    {
        ArgumentNullException.ThrowIfNull(volume);
        _volume = volume;
        _labels = labels;
        _kinds = labels is null ? null : VoxelTissueMap.Kinds(labels);
        IReadOnlyList<PhantomMaterial> materials = VoxelTissueMap.Materials();
        _materialKeys = new string[Tissues];
        for (int s = 0; s < Tissues; s++)
        {
            _materialKeys[s] = materials[s].Key;
            _density[s] = materials[s].DensityGPerCm3.Value;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> MaterialKeys => _materialKeys;

    /// <inheritdoc />
    public string WorldMaterialKey => BuiltInMaterials.Air.Key;

    /// <inheritdoc />
    public long TraceAll(ProjectionGeometry geometry, RadiographTracer.PixelSink sink, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(sink);
        geometry.Validate();
        long steps = 0;
        Parallel.For(0, geometry.Rows, ParallelLimits.Options(maxDegreeOfParallelism, cancellationToken),
            () => (Length: new double[Tissues], Weighted: new double[Tissues], Steps: 0L),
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

    /// <summary>Fills the per-tissue lengths for the LPS segment <paramref name="from"/> → <paramref name="to"/>; returns the non-air length (mm).</summary>
    internal double Trace(Vec3 from, Vec3 to, double[] length, double[] weighted, ref long steps)
    {
        Array.Clear(length);
        Array.Clear(weighted);
        CtVoxelVolume v = _volume;
        Vec3 a = PhantomToLps.TransformPoint(from), b = PhantomToLps.TransformPoint(to); // the flip is its own inverse
        Vec3 d = b - a;
        double total = d.Length;
        if (total <= 0) return 0;
        double[] lo = [v.OriginMm.X - v.DxMm / 2, v.OriginMm.Y - v.DyMm / 2, v.OriginMm.Z - v.DzMm / 2];
        double[] s = [v.DxMm, v.DyMm, v.DzMm];
        int[] n = [v.Nx, v.Ny, v.Nz];
        double[] o = [a.X, a.Y, a.Z], dir = [d.X, d.Y, d.Z];

        double t0 = 0, t1 = 1;
        for (int ax = 0; ax < 3; ax++)
        {
            double hi = lo[ax] + n[ax] * s[ax];
            if (dir[ax] == 0)
            {
                if (o[ax] < lo[ax] || o[ax] >= hi) return 0;
                continue;
            }
            double ta = (lo[ax] - o[ax]) / dir[ax], tb = (hi - o[ax]) / dir[ax];
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = Math.Max(t0, ta);
            t1 = Math.Min(t1, tb);
        }
        if (!(t1 > t0)) return 0;

        Span<int> cell = stackalloc int[3];
        Span<int> step = stackalloc int[3];
        Span<double> tMax = stackalloc double[3];
        Span<double> tDelta = stackalloc double[3];
        Span<double> parts = stackalloc double[VoxelTissueMap.Count];
        double tMid = t0 + 1e-9;
        for (int ax = 0; ax < 3; ax++)
        {
            double p = o[ax] + dir[ax] * tMid;
            cell[ax] = Math.Clamp((int)Math.Floor((p - lo[ax]) / s[ax]), 0, n[ax] - 1);
            if (dir[ax] > 0) { step[ax] = 1; tMax[ax] = (lo[ax] + (cell[ax] + 1) * s[ax] - o[ax]) / dir[ax]; tDelta[ax] = s[ax] / dir[ax]; }
            else if (dir[ax] < 0) { step[ax] = -1; tMax[ax] = (lo[ax] + cell[ax] * s[ax] - o[ax]) / dir[ax]; tDelta[ax] = -s[ax] / dir[ax]; }
            else { step[ax] = 0; tMax[ax] = double.PositiveInfinity; tDelta[ax] = double.PositiveInfinity; }
        }

        short[] hu = v.Hu;
        double t = t0, covered = 0;
        while (t < t1)
        {
            int axis = tMax[0] <= tMax[1] ? (tMax[0] <= tMax[2] ? 0 : 2) : (tMax[1] <= tMax[2] ? 1 : 2);
            double next = Math.Min(tMax[axis], t1);
            double chord = (next - t) * total;
            if (chord > 0)
            {
                short h = hu[cell[0] + n[0] * (cell[1] + n[1] * cell[2])];
                if (h >= VoxelTissueMap.AirHu)
                {
                    VoxelTissueMap.LabelKind kind = _kinds is null ? VoxelTissueMap.LabelKind.None : _kinds[_labels!.AtBodyVoxel(v, cell[0], cell[1], cell[2])];
                    parts.Clear();
                    VoxelTissueMap.Add(h, kind, 0.0, 0.0, parts);
                    for (int m = 0; m < Tissues; m++)
                    {
                        if (parts[m] <= 0) continue;
                        length[m] += chord;
                        weighted[m] += chord * parts[m] / _density[m];
                    }
                    covered += chord;
                }
                steps++;
            }
            t = next;
            cell[axis] += step[axis];
            if (cell[axis] < 0 || cell[axis] >= n[axis]) break;
            tMax[axis] += tDelta[axis];
        }
        return covered;
    }
}
