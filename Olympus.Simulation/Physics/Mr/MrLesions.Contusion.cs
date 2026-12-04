using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Contusions on an MR head (D210): CT's own clusters (<see cref="CtLesions.PaintParenchymal"/> on the head's stand-in CT: 5-12 small
/// cortical clots, partly mixed with brain, round the coup or contrecoup site, on its side of the falx) with CT's oedema round them.
/// Each voxel's blood share replaces that share of its soft tissue with the hyperacute clot core (<see cref="ClotCore"/>), and its oedema
/// weight (CT's mottle × fade, at most 1) moves that share of its grey and white matter into the oedema maps (<see cref="GreyOedema"/>,
/// <see cref="WhiteOedema"/>, valued by <see cref="PerihaematomalOedema"/>: a stand-in for a contusion's oedema, which is part cytotoxic).
/// </summary>
public static partial class MrLesions
{
    /// <summary>
    /// <paramref name="model"/> with <paramref name="bleed"/>'s contusions and their oedema (contusion only; others: the model back, 0 mL).
    /// Returns the new model and the blood's volume, mL.
    /// </summary>
    public static (MrHeadModel Model, double VolumeMl) WithContusion(MrHeadModel model, (double X, double Y, double Z) headCentreMm, IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(bleed);
        if (bleed.Kind != BleedKind.Contusion || !(bleed.ThicknessMm > 0)) return (model, 0);
        int nx = model.Nx, ny = model.Ny, nz = model.Nz;
        double sp = model.SpacingMm;
        CtVoxelVolume ct = StandInCt(model);
        var centre = new Vec3(headCentreMm.X, -headCentreMm.Y, headCentreMm.Z); // CT's frame: +y anterior
        var oedema = new float[ct.Hu.Length];
        float[] blood = CtLesions.PaintParenchymal(ct, (short[])ct.Hu.Clone(), bleed, centre, CtLesions.InnerTable(ct, centre), sp, oedema);

        var keys = model.TissueKeys.ToList();
        foreach (string key in new[] { ClotCore, GreyOedema, WhiteOedema })
            if (!keys.Contains(key)) keys.Add(key);
        int bone = keys.IndexOf("bone-cortical"), core = keys.IndexOf(ClotCore);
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
                            if (t == bone || t == core) continue;
                            byte v = maps[t][idx];
                            if (v != 0) maps[t][idx] = (byte)Math.Round(v * (1 - b));
                        }
                        double add = b * soft;
                        maps[core][idx] = (byte)Math.Clamp(maps[core][idx] + Math.Round(add), 0, 255);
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
}
