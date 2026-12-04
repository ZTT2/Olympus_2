using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Pipeline;

public sealed partial class RadiographPipeline
{
    /// <summary>Above this CT number a voxel is the patient for the body's extent (skin and in; generic, between air and fat).</summary>
    internal const double CtBodyHu = -500.0;

    /// <summary>Edge of the Monte Carlo voxels of a CT anatomy, mm: D218's scatter grid (the whole body, as a CT run transports it).</summary>
    internal const double CtTransportVoxelMm = 2.0;

    /// <summary>
    /// A real patient's CT (<see cref="CtVoxelAnatomy"/>): the body's extent from its CT numbers (above <see cref="CtBodyHu"/>), the
    /// landmarks from its labels (hip bones for the pelvis, lung lobes for the chest; each to the patient's right or left by its box
    /// centre), the primary traced through the CT numbers (<see cref="CtVoxelRadiographTracer"/>) and the Monte Carlo on D218's transport
    /// grid of the whole body, all in LPS.
    /// </summary>
    private static Prepared PrepareCtVoxels(CtVoxelAnatomy anatomy, RadiographView view, int maxDop, CancellationToken ct)
    {
        CtVoxelVolume v = anatomy.Volume;
        BodyLabels labels = anatomy.Labels;
        Transform3 toLps = CtVoxelRadiographTracer.PhantomToLps;
        Box3 body = Lps(CtBodyBox(v, maxDop, ct), toLps);

        var landmarkIds = new HashSet<int>(view == RadiographView.PelvisAp ? labels.IdsStartingWith("hip_") : labels.IdsStartingWith("lung_"));
        var min = new (int A, int B, int C)[256];
        var max = new (int A, int B, int C)[256];
        var seen = new bool[256];
        byte[] ids = labels.Ids;
        for (int c = 0; c < labels.Nz; c++)
            for (int b = 0; b < labels.Ny; b++)
                for (int a = 0; a < labels.Nx; a++)
                {
                    byte id = ids[a + labels.Nx * (b + labels.Ny * c)];
                    if (id == 0 || !landmarkIds.Contains(id)) continue;
                    if (!seen[id]) { seen[id] = true; min[id] = max[id] = (a, b, c); continue; }
                    min[id] = (Math.Min(min[id].A, a), Math.Min(min[id].B, b), Math.Min(min[id].C, c));
                    max[id] = (Math.Max(max[id].A, a), Math.Max(max[id].B, b), Math.Max(max[id].C, c));
                }
        Box3 landmark = Box3.Empty, rightSide = Box3.Empty, leftSide = Box3.Empty;
        var half = new Vec3(labels.DxMm / 2, labels.DyMm / 2, labels.DzMm / 2);
        Vec3 At((int A, int B, int C) p) => v.OriginMm + new Vec3(p.A * labels.DxMm, p.B * labels.DyMm, p.C * labels.DzMm);
        foreach (int id in landmarkIds)
        {
            if (!seen[id]) continue;
            Box3 b = Lps(new Box3(At(min[id]) - half, At(max[id]) + half), toLps);
            landmark = landmark.Union(b);
            if (b.Min.X + b.Max.X < 0) rightSide = rightSide.Union(b); // LPS: −x is the patient's right
            else leftSide = leftSide.Union(b);
        }
        var options = new VoxelTissueOptions { Labels = labels };
        return new Prepared(body, landmark, rightSide, leftSide, new CtVoxelRadiographTracer(v, labels), null)
        {
            CtTransport = () => TransportGrid.FromCtVoxels(v, toLps, CtTransportVoxelMm, options, maxDop, ct),
        };
    }

    /// <summary>The phantom-frame box of <paramref name="v"/>'s voxels above <see cref="CtBodyHu"/>.</summary>
    private static Box3 CtBodyBox(CtVoxelVolume v, int maxDop, CancellationToken ct)
    {
        var boxes = new (int I0, int I1, int J0, int J1)[v.Nz];
        short[] hu = v.Hu;
        Parallel.For(0, v.Nz, ParallelLimits.Options(maxDop, ct), k =>
        {
            int i0 = int.MaxValue, i1 = -1, j0 = int.MaxValue, j1 = -1;
            for (int j = 0; j < v.Ny; j++)
            {
                int row = v.Nx * (j + v.Ny * k);
                for (int i = 0; i < v.Nx; i++)
                {
                    if (hu[row + i] < CtBodyHu) continue;
                    i0 = Math.Min(i0, i); i1 = Math.Max(i1, i); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j);
                }
            }
            boxes[k] = (i0, i1, j0, j1);
        });
        int ci0 = int.MaxValue, ci1 = -1, cj0 = int.MaxValue, cj1 = -1, k0 = int.MaxValue, k1 = -1;
        for (int k = 0; k < v.Nz; k++)
        {
            if (boxes[k].I1 < 0) continue;
            ci0 = Math.Min(ci0, boxes[k].I0); ci1 = Math.Max(ci1, boxes[k].I1); cj0 = Math.Min(cj0, boxes[k].J0); cj1 = Math.Max(cj1, boxes[k].J1);
            k0 = Math.Min(k0, k); k1 = k;
        }
        if (k1 < 0) return Box3.Empty;
        var halfVoxel = new Vec3(v.DxMm / 2, v.DyMm / 2, v.DzMm / 2);
        return new Box3(v.OriginMm + new Vec3(ci0 * v.DxMm, cj0 * v.DyMm, k0 * v.DzMm) - halfVoxel,
            v.OriginMm + new Vec3(ci1 * v.DxMm, cj1 * v.DyMm, k1 * v.DzMm) + halfVoxel);
    }

    /// <summary>The LPS box of a phantom-frame box.</summary>
    private static Box3 Lps(Box3 phantom, Transform3 toLps)
    {
        if (phantom.IsEmpty) return phantom;
        Vec3 a = toLps.TransformPoint(phantom.Min), b = toLps.TransformPoint(phantom.Max);
        return new Box3(new Vec3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z)), new Vec3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z)));
    }
}
