using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Transport;

public sealed partial class TransportGrid
{
    /// <summary>Partial densities are kept in steps of 1/<see cref="DensitySteps"/> g/cm³ (so voxels of the same make-up share one composition).</summary>
    public const int DensitySteps = 256;

    /// <summary>Iodine's steps per g/cm³ (0.06 mg/mL; at most 250 mg/mL).</summary>
    public const int IodineDensitySteps = 16384;

    /// <summary>A copy of <paramref name="source"/> sharing its voxels, with its minimum corner at <paramref name="minCornerMm"/>.</summary>
    private TransportGrid(TransportGrid source, Vec3 minCornerMm)
    {
        MinCornerMm = minCornerMm;
        VoxelMm = source.VoxelMm;
        Nx = source.Nx;
        Ny = source.Ny;
        Nz = source.Nz;
        Materials = source.Materials;
        _composition = source._composition;
        _compCount = source._compCount;
        _compMaterial = source._compMaterial;
        _compDensity = source._compDensity;
        _blockMaxDensity = source._blockMaxDensity;
        _blockEmpty = source._blockEmpty;
        BlocksX = source.BlocksX;
        BlocksY = source.BlocksY;
        BlocksZ = source.BlocksZ;
    }

    /// <summary>The same voxels moved by <paramref name="dzMm"/> along z (a rotation centre placed at z = 0 without rebuilding the grid).</summary>
    public TransportGrid ShiftedZ(double dzMm) => new(this, MinCornerMm + new Vec3(0, 0, dzMm));

    /// <summary>Index of the voxel containing <paramref name="p"/> (scanner frame, mm), or −1 outside the grid.</summary>
    public int VoxelAt(Vec3 p)
    {
        int i = (int)Math.Floor((p.X - MinCornerMm.X) / VoxelMm), j = (int)Math.Floor((p.Y - MinCornerMm.Y) / VoxelMm), k = (int)Math.Floor((p.Z - MinCornerMm.Z) / VoxelMm);
        return (uint)i < (uint)Nx && (uint)j < (uint)Ny && (uint)k < (uint)Nz ? i + Nx * (j + Ny * k) : -1;
    }

    /// <summary>Total density (g/cm³, every material's share) of voxel <paramref name="voxel"/>; 0 for vacuum or −1.</summary>
    public double VoxelDensity(int voxel)
    {
        if (voxel < 0) return 0.0;
        int c = _composition[voxel];
        if (c < 0) return 0.0;
        double sum = 0.0;
        for (int s = 0; s < _compCount[c]; s++) sum += _compDensity[c * SlotsPerVoxel + s];
        return sum;
    }

    /// <summary>
    /// The transport grid of a voxel phantom (D170) placed by <paramref name="phantomToScanner"/>: cubic voxels of <paramref name="voxelMm"/>
    /// over the scanner-frame box of the body (voxels above <see cref="VoxelTissueMap.AirHu"/>), each the mean of the
    /// <see cref="VoxelTissueMap"/> partial densities of its sub-points (one per source voxel along each axis, at least one), nearest
    /// source voxel. Up to <see cref="SlotsPerVoxel"/> materials per voxel (the largest shares), densities in steps of
    /// 1/<see cref="DensitySteps"/> g/cm³. Material slots are <see cref="VoxelTissueMap.Materials"/>.
    /// </summary>
    public static TransportGrid FromCtVoxels(CtVoxelVolume volume, Transform3 phantomToScanner, double voxelMm, VoxelTissueOptions? options = null,
        int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(volume);
        if (!(voxelMm > 0)) throw new ArgumentOutOfRangeException(nameof(voxelMm), voxelMm, "The transport voxel must be positive (mm).");
        VoxelTissueOptions o = options ?? new VoxelTissueOptions();
        if (o.Iodine is { } map && !map.Fits(volume)) throw new ArgumentException("The iodine map does not fit the volume's grid.", nameof(options));
        double iodineHu = o.Iodine?.SourceHuPerMgPerMl ?? 0.0;
        VoxelTissueMap.LabelKind[]? kinds = o.Labels is null ? null : VoxelTissueMap.Kinds(o.Labels);
        (int i0, int i1, int j0, int j1, int k0, int k1) = BodyIndexBox(volume, maxDegreeOfParallelism, cancellationToken);
        var bodyBox = new Box3(
            new Vec3(volume.OriginMm.X + (i0 - 0.5) * volume.DxMm, volume.OriginMm.Y + (j0 - 0.5) * volume.DyMm, volume.OriginMm.Z + (k0 - 0.5) * volume.DzMm),
            new Vec3(volume.OriginMm.X + (i1 + 0.5) * volume.DxMm, volume.OriginMm.Y + (j1 + 0.5) * volume.DyMm, volume.OriginMm.Z + (k1 + 0.5) * volume.DzMm));
        Box3 box = Box3.Empty;
        foreach (Vec3 corner in Corners(bodyBox)) box = box.Union(new Box3(phantomToScanner.TransformPoint(corner), phantomToScanner.TransformPoint(corner)));
        int nx = Math.Max(1, (int)Math.Ceiling((box.Max.X - box.Min.X) / voxelMm)), ny = Math.Max(1, (int)Math.Ceiling((box.Max.Y - box.Min.Y) / voxelMm)),
            nz = Math.Max(1, (int)Math.Ceiling((box.Max.Z - box.Min.Z) / voxelMm));
        // centre the grid on the box
        var min = new Vec3((box.Min.X + box.Max.X - nx * voxelMm) / 2, (box.Min.Y + box.Max.Y - ny * voxelMm) / 2, (box.Min.Z + box.Max.Z - nz * voxelMm) / 2);
        Transform3 toPhantom = phantomToScanner.Inverse();
        int sx = Math.Max(1, (int)Math.Round(voxelMm / volume.DxMm)), sy = Math.Max(1, (int)Math.Round(voxelMm / volume.DyMm)),
            sz = Math.Max(1, (int)Math.Round(voxelMm / volume.DzMm));
        double weight = 1.0 / (sx * sy * sz);
        var keys = new ulong[(long)nx * ny * nz];
        var po = Compute.ParallelLimits.Options(maxDegreeOfParallelism, cancellationToken);
        Parallel.For(0, nz, po, k =>
        {
            Span<double> acc = stackalloc double[VoxelTissueMap.Count];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    acc.Clear();
                    for (int c = 0; c < sz; c++)
                        for (int b = 0; b < sy; b++)
                            for (int a = 0; a < sx; a++)
                            {
                                var p = new Vec3(min.X + (i + (a + 0.5) / sx) * voxelMm, min.Y + (j + (b + 0.5) / sy) * voxelMm, min.Z + (k + (c + 0.5) / sz) * voxelMm);
                                Vec3 q = toPhantom.TransformPoint(p);
                                int vi = (int)Math.Round((q.X - volume.OriginMm.X) / volume.DxMm), vj = (int)Math.Round((q.Y - volume.OriginMm.Y) / volume.DyMm),
                                    vk = (int)Math.Round((q.Z - volume.OriginMm.Z) / volume.DzMm);
                                short hu = volume.At(vi, vj, vk);
                                if (hu < VoxelTissueMap.AirHu) continue;
                                VoxelTissueMap.LabelKind kind = kinds is null ? VoxelTissueMap.LabelKind.None : kinds[o.Labels!.AtBodyVoxel(volume, vi, vj, vk)];
                                double iodine = o.Iodine?.At(vi, vj, vk) ?? 0.0;
                                VoxelTissueMap.Add(hu, kind, iodine, iodineHu, acc, weight);
                            }
                    keys[i + (long)nx * (j + (long)ny * k)] = Pack(acc);
                }
        });
        var compositions = new List<(int, double)[]>();
        var byKey = new Dictionary<ulong, int>();
        var composition = new int[keys.Length];
        for (long v = 0; v < keys.LongLength; v++)
        {
            ulong key = keys[v];
            if (key == 0) { composition[v] = -1; continue; }
            if (!byKey.TryGetValue(key, out int c))
            {
                c = compositions.Count;
                byKey.Add(key, c);
                compositions.Add(Unpack(key));
            }
            composition[v] = c;
        }
        TransportMaterial[] materials = VoxelTissueMap.Materials().Select(Prepare).ToArray();
        return new TransportGrid(min, voxelMm, nx, ny, nz, materials, composition, compositions);
    }

    /// <summary>The (up to <see cref="SlotsPerVoxel"/>) largest partial densities of <paramref name="acc"/> as 16-bit (material, steps) fields; 0 = vacuum.</summary>
    private static ulong Pack(ReadOnlySpan<double> acc)
    {
        Span<int> order = stackalloc int[acc.Length];
        for (int m = 0; m < acc.Length; m++) order[m] = m;
        // largest first (a handful of slots: insertion sort)
        for (int a = 1; a < order.Length; a++)
            for (int b = a; b > 0 && acc[order[b]] > acc[order[b - 1]]; b--) (order[b], order[b - 1]) = (order[b - 1], order[b]);
        Span<int> kept = stackalloc int[SlotsPerVoxel];
        int n = 0;
        for (int s = 0; s < order.Length && n < SlotsPerVoxel; s++)
        {
            int q = (int)Math.Round(acc[order[s]] * StepsPerGPerCm3(order[s]));
            if (q < 1) break;
            kept[n++] = (order[s] << 12) | Math.Min(q, 0xFFF);
        }
        kept[..n].Sort();
        ulong key = 0;
        for (int s = 0; s < n; s++) key |= (ulong)(uint)kept[s] << (16 * s);
        return key;
    }

    /// <summary>Density steps per g/cm³ of material slot <paramref name="m"/>: <see cref="DensitySteps"/>, or <see cref="IodineDensitySteps"/> for iodine.</summary>
    private static double StepsPerGPerCm3(int m) => m == VoxelTissueMap.Iodine ? IodineDensitySteps : DensitySteps;

    private static (int, double)[] Unpack(ulong key)
    {
        var pairs = new List<(int, double)>(SlotsPerVoxel);
        for (int s = 0; s < SlotsPerVoxel; s++)
        {
            int field = (int)((key >> (16 * s)) & 0xFFFF);
            if (field == 0) break;
            pairs.Add((field >> 12, (field & 0xFFF) / StepsPerGPerCm3(field >> 12)));
        }
        return pairs.ToArray();
    }

    private static IEnumerable<Vec3> Corners(Box3 b)
    {
        for (int c = 0; c < 8; c++)
            yield return new Vec3((c & 1) == 0 ? b.Min.X : b.Max.X, (c & 2) == 0 ? b.Min.Y : b.Max.Y, (c & 4) == 0 ? b.Min.Z : b.Max.Z);
    }

    /// <summary>The index box of the voxels above <see cref="VoxelTissueMap.AirHu"/> (the whole grid when there are none).</summary>
    private static (int I0, int I1, int J0, int J1, int K0, int K1) BodyIndexBox(CtVoxelVolume v, int threads, CancellationToken ct)
    {
        int i0 = int.MaxValue, i1 = -1, j0 = int.MaxValue, j1 = -1, k0 = int.MaxValue, k1 = -1;
        object gate = new();
        Parallel.For(0, v.Nz, Compute.ParallelLimits.Options(threads, ct), k =>
        {
            int a0 = int.MaxValue, a1 = -1, b0 = int.MaxValue, b1 = -1;
            long o = (long)k * v.Nx * v.Ny;
            for (int j = 0; j < v.Ny; j++)
                for (int i = 0; i < v.Nx; i++)
                    if (v.Hu[o + (long)j * v.Nx + i] >= VoxelTissueMap.AirHu)
                    {
                        if (i < a0) a0 = i;
                        if (i > a1) a1 = i;
                        if (j < b0) b0 = j;
                        if (j > b1) b1 = j;
                    }
            if (a1 < 0) return;
            lock (gate)
            {
                i0 = Math.Min(i0, a0); i1 = Math.Max(i1, a1); j0 = Math.Min(j0, b0); j1 = Math.Max(j1, b1); k0 = Math.Min(k0, k); k1 = Math.Max(k1, k);
            }
        });
        return i1 < 0 ? (0, v.Nx - 1, 0, v.Ny - 1, 0, v.Nz - 1) : (i0, i1, j0, j1, k0, k1);
    }
}
