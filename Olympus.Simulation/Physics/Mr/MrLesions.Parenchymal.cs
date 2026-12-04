using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Bleeds inside the brain on an MR head (D210, D211): CT's own clots (<see cref="CtLesions.PaintParenchymal"/> on the head's stand-in
/// CT): an intraparenchymal haemorrhage's single lobulated clot (D197: ellipsoid stretches, value-noise lobes, sized to the asked
/// volume) or a contusion's cluster of small cortical clots, on their side of the falx, with CT's oedema round them. Each voxel's blood
/// share replaces that share of its soft tissue with clot: an intraparenchymal clot's outer <see cref="ClotRimMm"/> is the deoxygenated
/// rim (<see cref="ClotRim"/>, Atlas and Thulborn's T2-dark band, D196), the rest and a contusion's small clots the oxygenated core
/// (<see cref="ClotCore"/>). Each voxel's oedema weight (CT's mottle × fade, at most 1) moves that share of its grey and white matter
/// into the oedema maps (<see cref="GreyOedema"/>, <see cref="WhiteOedema"/>, valued by <see cref="PerihaematomalOedema"/>; for a
/// contusion, whose oedema is partly cytotoxic, a stand-in).
/// </summary>
public static partial class MrLesions
{
    /// <summary>
    /// <paramref name="model"/> with <paramref name="bleed"/>'s clot(s) and their oedema (intraparenchymal or contusion; others: the model
    /// back, 0 mL). Returns the new model and the blood's volume, mL.
    /// </summary>
    public static (MrHeadModel Model, double VolumeMl) WithParenchymal(MrHeadModel model, (double X, double Y, double Z) headCentreMm, IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(bleed);
        if (bleed.Kind is not (BleedKind.Intraparenchymal or BleedKind.Contusion) || !(bleed.ThicknessMm > 0)) return (model, 0);
        int nx = model.Nx, ny = model.Ny, nz = model.Nz;
        double sp = model.SpacingMm;
        CtVoxelVolume ct = StandInCt(model);
        var centre = new Vec3(headCentreMm.X, -headCentreMm.Y, headCentreMm.Z); // CT's frame: +y anterior
        var oedema = new float[ct.Hu.Length];
        float[] blood = CtLesions.PaintParenchymal(ct, (short[])ct.Hu.Clone(), bleed, centre, CtLesions.InnerTable(ct, centre), sp, oedema);
        bool[]? rimOf = bleed.Kind == BleedKind.Intraparenchymal ? RimOf(blood, nx, ny, nz, sp) : null;

        var keys = model.TissueKeys.ToList();
        foreach (string key in new[] { ClotCore, ClotRim, GreyOedema, WhiteOedema })
            if (!keys.Contains(key)) keys.Add(key);
        int bone = keys.IndexOf("bone-cortical"), core = keys.IndexOf(ClotCore), rim = keys.IndexOf(ClotRim);
        int grey = keys.IndexOf("brain-grey"), white = keys.IndexOf("brain-white");
        int greyTo = keys.IndexOf(GreyOedema), whiteTo = keys.IndexOf(WhiteOedema);
        long voxels = (long)nx * ny * nz;
        var maps = new byte[keys.Count][];
        for (int t = 0; t < keys.Count; t++)
            maps[t] = t >= model.TissueKeys.Count ? new byte[voxels] : t == bone ? model.SharedFractions(t) : model.SharedFractions(t).ToArray();
        double voxelMl = sp * sp * sp / 1000.0;
        var partial = new double[nz];
        Parallel.For(0, nz, k =>
        {
            double sum = 0;
            for (int jj = 0; jj < ny; jj++)
            {
                long from = ((long)k * ny + jj) * nx, row = ((long)k * ny + (ny - 1 - jj)) * nx; // CT's row j' is MR's Ny − 1 − j'
                for (int i = 0; i < nx; i++)
                {
                    float b = blood[from + i], w = Math.Min(1f, oedema[from + i]);
                    if (b <= 0 && w <= 0) continue;
                    long idx = row + i;
                    if (b > 0)
                    {
                        int soft = 255 - (bone >= 0 ? maps[bone][idx] : 0);
                        for (int t = 0; t < maps.Length; t++)
                        {
                            if (t == bone || t == core || t == rim) continue;
                            byte v = maps[t][idx];
                            if (v != 0) maps[t][idx] = (byte)Math.Round(v * (1 - b));
                        }
                        double add = b * soft;
                        int to = rimOf is not null && rimOf[from + i] ? rim : core;
                        maps[to][idx] = (byte)Math.Clamp(maps[to][idx] + Math.Round(add), 0, 255);
                        sum += add / 255.0 * voxelMl;
                    }
                    if (w > 0)
                    {
                        if (grey >= 0) Shift(maps[grey], maps[greyTo], idx, w);
                        if (white >= 0) Shift(maps[white], maps[whiteTo], idx, w);
                    }
                }
            }
            partial[k] = sum;
        });
        return (new MrHeadModel(nx, ny, nz, sp, model.OriginMm, keys, maps), partial.Sum());

        static void Shift(byte[] from, byte[] to, long idx, double share)
        {
            int moved = (int)Math.Round(from[idx] * share);
            if (moved <= 0) return;
            from[idx] -= (byte)moved;
            to[idx] = (byte)Math.Min(255, to[idx] + moved);
        }
    }

    /// <summary>
    /// Which voxels of a clot (blood shares <paramref name="blood"/>, CT's frame) are its outer <see cref="ClotRimMm"/>: its
    /// partial-volume edge (under half blood) and every voxel within that distance of a voxel under half blood.
    /// </summary>
    private static bool[] RimOf(float[] blood, int nx, int ny, int nz, double spacingMm)
    {
        int reach = Math.Max(1, (int)Math.Ceiling(ClotRimMm / spacingMm));
        double r2 = Math.Max(1.0, ClotRimMm * ClotRimMm / (spacingMm * spacingMm));
        var offsets = new List<(int, int, int)>();
        for (int dk = -reach; dk <= reach; dk++)
            for (int dj = -reach; dj <= reach; dj++)
                for (int di = -reach; di <= reach; di++)
                    if ((di | dj | dk) != 0 && di * di + dj * dj + dk * dk <= r2) offsets.Add((di, dj, dk));
        var rim = new bool[blood.Length];
        Parallel.For(0, nz, k =>
        {
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    long idx = ((long)k * ny + j) * nx + i;
                    float b = blood[idx];
                    if (b <= 0) continue;
                    if (b < 0.5f) { rim[idx] = true; continue; }
                    foreach (var (di, dj, dk) in offsets)
                    {
                        int a = i + di, c = j + dj, e = k + dk;
                        if ((uint)a >= (uint)nx || (uint)c >= (uint)ny || (uint)e >= (uint)nz || blood[((long)e * ny + c) * nx + a] < 0.5f) { rim[idx] = true; break; }
                    }
                }
        });
        return rim;
    }
}
