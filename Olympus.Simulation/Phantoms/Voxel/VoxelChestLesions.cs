using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>
/// Chest lesions painted into a labelled CT body (D246), as <see cref="ChestLesions"/> paints them over the mesh lungs (D223, D224), on
/// the CT numbers of the lung labels' voxels (phantom frame: +x the patient's left, +y anterior, +z head):
/// <list type="bullet">
/// <item>A pneumothorax turns the side's lung voxels to air and puts the lung back collapsed round its hilum (the lung voxels nearest
/// its root against the mediastinum, weighed so it lies flat along it, <see cref="CollapseAcrossWeight"/>), airless: it keeps its mass,
/// so it fills the share of its volume its mean density over 1.05 g/cm³ gives (ICRU-44 lung at tissue density; densities by
/// <see cref="VoxelTissueMap"/>'s lung segment, 1.05·(HU + 1000)/1040), at <see cref="CollapsedLungHu"/>. Being a tension one (Sim
/// Med's), it pushes the mediastinum <see cref="ChestLesions.MediastinalShiftMm"/> away from its side, the whole trachea and, within the lungs' height, the heart,
/// the left atrial appendage, the pulmonary veins, the superior vena cava, the brachiocephalic trunk and veins, the trachea and the aorta
/// in front of the trachea (ascending and arch; the descending aorta stays with the spine). The space they leave is air.</item>
/// <item>A haemothorax lifts the side's lung against gravity (erect up, supine forward) by whole voxels until the lung voxels it leaves
/// hold the blood's volume, and those become clot (<see cref="BodyLesions.HaematomaHu"/>): a meniscus erect, a posterior layer supine.</item>
/// </list>
/// The labels are not changed (moved structures keep their CT numbers; the tissue map reads a lung-labelled voxel at soft-tissue CT numbers
/// as soft tissue, and one at air's as air).
/// </summary>
public static class VoxelChestLesions
{
    /// <summary>
    /// The collapsed lung's CT number, HU: mass kept means 1.05 g/cm³ (airless ICRU-44 lung), which <see cref="VoxelTissueMap"/>'s lung
    /// segment, 1.05·(HU + 1000)/1040, reaches at +40 HU; the map reads a voxel there as soft tissue at 1.06 g/cm³ (its soft segment), 1 %
    /// heavier.
    /// </summary>
    public const short CollapsedLungHu = 40;

    private static readonly HashSet<string> Mediastinal = new(StringComparer.OrdinalIgnoreCase)
    {
        "heart", "atrial_appendage_left", "pulmonary_vein", "superior_vena_cava", "brachiocephalic_trunk", "brachiocephalic_vein_left",
        "brachiocephalic_vein_right", "trachea", "aorta",
    };

    /// <summary>
    /// <paramref name="body"/> with <paramref name="lesions"/> painted in (pneumothoraces first, blood over them), for a <paramref name="supine"/>
    /// or erect film; the same volume when there are none.
    /// </summary>
    public static CtVoxelVolume Apply(CtVoxelVolume body, BodyLabels labels, IReadOnlyList<ChestLesion> lesions, bool supine)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(lesions);
        if (lesions.Count == 0) return body;
        int nx = body.Nx, ny = body.Ny, nz = body.Nz;
        long n = (long)nx * ny * nz;
        // each body voxel's label, once
        var ids = new byte[n];
        Parallel.For(0, nz, k =>
        {
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++) ids[((long)k * ny + j) * nx + i] = labels.AtBodyVoxel(body, i, j, k);
        });
        var leftLung = new bool[256];
        var rightLung = new bool[256];
        foreach (int id in labels.IdsStartingWith("lung_"))
            if (labels.Classes[id].Contains("left", StringComparison.OrdinalIgnoreCase)) leftLung[id] = true; else rightLung[id] = true;
        short[] hu = (short[])body.Hu.Clone();

        // Each lung first (collapse, then blood), the mediastinal shift last: the shift moves the heart over lung-labelled voxels, which a
        // later bleed would otherwise lift with the lung.
        foreach (ChestLesion lesion in lesions.Where(l => l.Kind == ChestLesionKind.Pneumothorax))
            Collapse(hu, ids, lesion.PatientLeft ? leftLung : rightLung, body, lesion.PatientLeft);
        foreach (ChestLesion lesion in lesions.Where(l => l.Kind == ChestLesionKind.Haemothorax))
            Bleed(hu, ids, lesion.PatientLeft ? leftLung : rightLung, body, lesion.VolumeMl, supine);
        foreach (ChestLesion lesion in lesions.Where(l => l.Kind == ChestLesionKind.Pneumothorax))
            Shift(hu, ids, labels, body, leftLung, rightLung, lesion.PatientLeft ? -1 : +1);
        return new CtVoxelVolume(body.Key, body.Version, nx, ny, nz, body.DxMm, body.DyMm, body.DzMm, body.OriginMm, body.SourceKv, hu);
    }

    /// <summary>
    /// The share of its volume a lung keeps when it collapses airless (mass kept): its mean density (by <see cref="VoxelTissueMap"/>'s lung
    /// segment) over 1.05 g/cm³; and its voxel count.
    /// </summary>
    public static (double Fraction, long Voxels) KeptFraction(CtVoxelVolume body, BodyLabels labels, bool patientLeft)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        var side = new bool[256];
        foreach (int id in labels.IdsStartingWith("lung_"))
            if (labels.Classes[id].Contains("left", StringComparison.OrdinalIgnoreCase) == patientLeft) side[id] = true;
        double mass = 0;
        long count = 0;
        for (int k = 0; k < body.Nz; k++)
            for (int j = 0; j < body.Ny; j++)
                for (int i = 0; i < body.Nx; i++)
                {
                    if (!side[labels.AtBodyVoxel(body, i, j, k)]) continue;
                    count++;
                    mass += Math.Max(0, 1.05 * (body.At(i, j, k) + 1000) / 1040.0);
                }
        return (count == 0 ? 0 : Math.Min(1, mass / count / 1.05), count);
    }

    /// <summary>
    /// How a collapsed lung's shape is weighed (mm scale per axis, across, front to back, up and down): it lies flattened against the
    /// mediastinum and gathers round its root, so a step across counts <see cref="CollapseAcrossWeight"/> times one front to back and
    /// a step up or down <see cref="CollapseAlongWeight"/> times (a choice to match how films show it; no measured shape was found).
    /// </summary>
    public const double CollapseAcrossWeight = 2.0, CollapseAlongWeight = 1.3;

    /// <summary>Where the collapsed lung's root sits from the medial side of the lung's box toward the lateral (a choice, against the mediastinum).</summary>
    public const double CollapseFromMedial = 0.05;

    // The collapsed lung: the lung voxels nearest its root by the weighed distance above, as many as hold the kept share; the rest of the
    // side's lung voxels air.
    private static void Collapse(short[] hu, byte[] ids, bool[] side, CtVoxelVolume b, bool left)
    {
        var inside = new List<long>();
        int i0 = int.MaxValue, i1 = -1, j0 = int.MaxValue, j1 = -1, k0 = int.MaxValue, k1 = -1;
        double mass = 0;
        for (long p = 0; p < ids.Length; p++)
        {
            if (!side[ids[p]]) continue;
            inside.Add(p);
            int i = (int)(p % b.Nx), j = (int)(p / b.Nx % b.Ny), k = (int)(p / ((long)b.Nx * b.Ny));
            i0 = Math.Min(i0, i); i1 = Math.Max(i1, i); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j); k0 = Math.Min(k0, k); k1 = Math.Max(k1, k);
            mass += Math.Max(0, 1.05 * (hu[p] + 1000) / 1040.0);
        }
        if (inside.Count == 0) return;
        double keep = Math.Min(1, mass / inside.Count / 1.05);
        // hilum: from the medial side toward the lateral, from the base up (+x is the patient's left)
        double medial = left ? i0 : i1, lateral = left ? i1 : i0;
        double ci = medial + CollapseFromMedial * (lateral - medial), cj = (j0 + j1) / 2.0, ck = k0 + ChestLesions.HilumFromBase * (k1 - k0);
        double D2(long p)
        {
            double di = (p % b.Nx - ci) * b.DxMm * CollapseAcrossWeight, dj = (p / b.Nx % b.Ny - cj) * b.DyMm, dk = (p / ((long)b.Nx * b.Ny) - ck) * b.DzMm * CollapseAlongWeight;
            return di * di + dj * dj + dk * dk;
        }
        // the kept share's radius: the k-th smallest distance, k = keep × count
        var d2 = inside.Select(D2).ToArray();
        int target = Math.Clamp((int)Math.Round(keep * inside.Count), 0, d2.Length);
        double r2 = target == 0 ? -1 : d2.OrderBy(x => x).ElementAt(target - 1);
        for (int n = 0; n < inside.Count; n++) hu[inside[n]] = d2[n] <= r2 ? CollapsedLungHu : CtVoxelVolume.AirHu;
    }

    private static void Shift(short[] hu, byte[] ids, BodyLabels labels, CtVoxelVolume b, bool[] leftLung, bool[] rightLung, int direction)
    {
        var moves = new bool[256];
        foreach ((int id, string name) in labels.Classes) if (id is > 0 and < 256 && Mediastinal.Contains(name)) moves[id] = true;
        int aorta = labels.IdOf("aorta"), trachea = labels.IdOf("trachea");
        // the lungs' height, and the trachea's mean y (the aorta in front of it moves)
        int kLo = int.MaxValue, kHi = -1;
        double ty = 0;
        long tn = 0;
        for (long p = 0; p < ids.Length; p++)
        {
            byte id = ids[p];
            int k = (int)(p / ((long)b.Nx * b.Ny));
            if (leftLung[id] || rightLung[id]) { kLo = Math.Min(kLo, k); kHi = Math.Max(kHi, k); }
            if (id == trachea && trachea >= 0) { ty += p / b.Nx % b.Ny; tn++; }
        }
        if (kHi < 0) return;
        double tracheaY = tn > 0 ? ty / tn : double.NegativeInfinity;
        int shift = (int)Math.Round(ChestLesions.MediastinalShiftMm / b.DxMm) * direction; // +1: toward the patient's left
        short[] old = (short[])hu.Clone();
        var moving = new bool[ids.Length];
        for (long p = 0; p < ids.Length; p++)
        {
            byte id = ids[p];
            if (!moves[id]) continue;
            int k = (int)(p / ((long)b.Nx * b.Ny));
            if (id != trachea && (k < kLo || k > kHi)) continue; // the whole trachea moves (as the mesh's), the rest within the lungs' height
            if (id == aorta && p / b.Nx % b.Ny < tracheaY) continue; // the descending aorta, behind the trachea, stays
            moving[p] = true;
        }
        for (long p = 0; p < ids.Length; p++) if (moving[p]) hu[p] = CtVoxelVolume.AirHu; // the space they leave
        for (long p = 0; p < ids.Length; p++)
        {
            if (!moving[p]) continue;
            int i = (int)(p % b.Nx) + shift;
            if (i < 0 || i >= b.Nx) continue;
            hu[p - p % b.Nx + i] = old[p];
        }
    }

    private static void Bleed(short[] hu, byte[] ids, bool[] side, CtVoxelVolume b, double ml, bool supine)
    {
        long plane = (long)b.Nx * b.Ny;
        double voxelMl = b.DxMm * b.DyMm * b.DzMm / 1000.0;
        long target = (long)Math.Round(ml / voxelMl);
        var inside = new List<long>();
        for (long p = 0; p < ids.Length; p++) if (side[ids[p]]) inside.Add(p);
        if (inside.Count == 0) return;
        var mask = new bool[ids.Length];
        foreach (long p in inside) mask[p] = true;
        // lifted by n voxels: erect +z, so a voxel's source is n slices down; supine +y (forward), so n rows back
        long Source(long p, int n)
        {
            if (supine)
            {
                long j = p / b.Nx % b.Ny - n;
                return j < 0 ? -1 : p - n * (long)b.Nx;
            }
            long k = p / plane - n;
            return k < 0 ? -1 : p - n * plane;
        }
        long Freed(int n)
        {
            long c = 0;
            foreach (long p in inside) { long s = Source(p, n); if (s < 0 || !mask[s]) c++; }
            return c;
        }
        int lo = 0, hi = supine ? b.Ny : b.Nz;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (Freed(mid) < target) lo = mid + 1; else hi = mid;
        }
        short[] old = (short[])hu.Clone();
        foreach (long p in inside)
        {
            long s = Source(p, lo);
            hu[p] = s >= 0 && mask[s] ? old[s] : (short)BodyLesions.HaematomaHu;
        }
    }
}
