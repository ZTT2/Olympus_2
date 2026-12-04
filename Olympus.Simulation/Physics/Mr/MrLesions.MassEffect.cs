using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Mass effect of a brain bleed on an MR head (D204): the brain is pushed exactly as on CT. The MR head is turned into a stand-in CT
/// (<see cref="StandInHu"/>, CT's frame), CT's own row maps (<see cref="CtLesions.DisplacementMaps"/>: the midline shift, the compressed
/// cortex, CSF giving way first) are worked out on it, and every tissue map is resampled through them; CSF left in compressed cortex
/// moves to grey matter (CT's sulcal effacement, <see cref="CtLesions.Effacement"/>).
/// </summary>
public static partial class MrLesions
{
    /// <summary>
    /// Stand-in CT numbers (HU) per tissue, only to find the inner table and the CSF for CT's push; never imaged. Brain, CSF, fat and
    /// muscle are typical unenhanced head-CT values; bone is set so a voxel half bone, half brain sits exactly on CT's bone threshold
    /// (<see cref="CtLesions.BoneHu"/>), the same half-bone table <see cref="TableBoneFraction"/> MR paints under. Marrow counts as bone:
    /// in the head it is the skull's diploë between its two tables, which CT sees as one bone (CT's table finder needs
    /// <see cref="CtLesions.MinTableMm"/> of it). Unlisted tissues: 40.
    /// </summary>
    internal static double StandInHu(string tissueKey)
    {
        int hash = tissueKey.IndexOf('#', StringComparison.Ordinal);
        string key = hash < 0 ? tissueKey : tissueKey[..hash];
        return key switch
        {
            "bone-cortical" or "marrow-yellow" => 2.0 * CtLesions.BoneHu - 35.0,
            "csf" => 8.0,
            "brain-grey" => 38.0,
            "brain-white" => 28.0,
            "adipose" => -100.0,
            "muscle-skeletal" => 50.0,
            _ => 40.0,
        };
    }

    /// <summary>
    /// <paramref name="model"/> with its brain pushed away from <paramref name="bleed"/> as CT pushes it (subdural and epidural: the
    /// row-by-row midline shift of D188/D197), around <paramref name="headCentreMm"/> (LPS mm). Other kinds, or a head CT's push finds
    /// nothing to move in: the model itself back. Maps with nothing in the moving brain stay shared.
    /// </summary>
    public static MrHeadModel WithMassEffect(MrHeadModel model, (double X, double Y, double Z) headCentreMm, IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(bleed);
        bool rows = bleed.Kind is BleedKind.AcuteSubdural or BleedKind.Epidural;
        if (!(rows || bleed.Kind is BleedKind.Intraparenchymal or BleedKind.Contusion) || !(bleed.ThicknessMm > 0)) return model; // CT pushes these (D210: contusions too)
        int nx = model.Nx, ny = model.Ny, nz = model.Nz;
        double sp = model.SpacingMm;
        CtVoxelVolume ct = StandInCt(model);
        var centre = new Vec3(headCentreMm.X, -headCentreMm.Y, headCentreMm.Z); // CT's frame: +y anterior
        float[] table = CtLesions.InnerTable(ct, centre);
        if (!rows) return PushRadially(model, ct, centre, table, bleed);
        if (CtLesions.DisplacementMaps(ct, [bleed], centre, table, sp) is not { } maps) return model;

        // CT's row r = k·Ny + j' is the MR row j = Ny − 1 − j'.
        var keys = model.TissueKeys;
        int csf = IndexOf(keys, "csf"), grey = IndexOf(keys, "brain-grey");
        var src = new byte[keys.Count][];
        var dst = new byte[keys.Count][];
        for (int t = 0; t < keys.Count; t++)
        {
            src[t] = model.SharedFractions(t);
            bool moves = false;
            for (int r = 0; r < ny * nz && !moves; r++)
            {
                int lo = maps.Walls[2 * r], hi = maps.Walls[2 * r + 1];
                if (lo < 0 || maps.Shift[r] is null) continue;
                long row = ((long)(r / ny) * ny + (ny - 1 - r % ny)) * nx;
                for (int i = lo; i <= hi && !moves; i++) moves = src[t][row + i] != 0;
            }
            dst[t] = moves || t == csf || t == grey ? (byte[])src[t].Clone() : src[t];
        }
        Parallel.For(0, nz, k =>
        {
            var s = new double[nx];
            for (int jj = 0; jj < ny; jj++)
            {
                int r = k * ny + jj, lo = maps.Walls[2 * r], hi = maps.Walls[2 * r + 1];
                float[]? d = maps.Shift[r], g = maps.Gap[r];
                if (lo < 0 || d is null || g is null) continue;
                long row = ((long)k * ny + (ny - 1 - jj)) * nx + lo;
                int n = hi - lo + 1;
                for (int t = 0; t < n; t++)
                {
                    s[t] = Math.Clamp(t + d[t], 0, n - 1);
                    if (t > 0 && s[t] < s[t - 1]) s[t] = s[t - 1];
                }
                bool left = (maps.Sides[r] & 1) != 0, right = (maps.Sides[r] & 2) != 0;
                for (int t = 0; t < n; t++)
                {
                    int p = Math.Min((int)s[t], Math.Max(0, n - 2));
                    double f = n > 1 ? s[t] - p : 0;
                    for (int m = 0; m < src.Length; m++)
                    {
                        if (ReferenceEquals(src[m], dst[m])) continue;
                        byte[] a = src[m];
                        double v = n > 1 ? (1 - f) * a[row + p] + f * a[row + p + 1] : a[row];
                        dst[m][row + t] = (byte)Math.Clamp(Math.Round(v), 0, 255);
                    }
                    if (csf >= 0 && grey >= 0)
                    {
                        double w = CtLesions.Effacement(CtLesions.Squeeze(s, n, t, g[t]), s[t], n, sp, left, right);
                        int moved = (int)Math.Round(w * dst[csf][row + t]);
                        if (moved > 0)
                        {
                            dst[csf][row + t] -= (byte)moved;
                            dst[grey][row + t] = (byte)Math.Min(255, dst[grey][row + t] + moved);
                        }
                    }
                }
            }
        });
        return new MrHeadModel(nx, ny, nz, sp, model.OriginMm, keys, dst);
    }

    /// <summary>
    /// An intraparenchymal bleed's push (CT's <see cref="CtLesions.ParenchymalPush"/> on the stand-in CT: radially out from CT's clot by
    /// its volume plus the swelling, held by the skull): every tissue map resampled trilinearly from where CT takes each voxel, nothing
    /// taken across bone or air (as CT), CSF moved to grey matter by CT's effacement weight.
    /// </summary>
    private static MrHeadModel PushRadially(MrHeadModel model, CtVoxelVolume ct, Vec3 centre, float[] table, IntracranialBleed bleed)
    {
        int nx = model.Nx, ny = model.Ny;
        var keys = model.TissueKeys;
        int csf = IndexOf(keys, "csf"), grey = IndexOf(keys, "brain-grey");
        byte[][] src = Enumerable.Range(0, keys.Count).Select(model.SharedFractions).ToArray();
        byte[][] dst = src.Select(a => (byte[])a.Clone()).ToArray();
        short[] hu = ct.Hu;
        CtLesions.ParenchymalPush(ct, hu, bleed, centre, table, (idx, sx, sy, sz, efface) =>
        {
            int i0 = (int)Math.Floor(sx), j0 = (int)Math.Floor(sy), k0 = (int)Math.Floor(sz);
            for (int c = 0; c < 8; c++)
            {
                short s = hu[((long)(k0 + (c >> 2)) * ny + j0 + ((c >> 1) & 1)) * nx + i0 + (c & 1)];
                if (s >= CtLesions.BoneHu || s < -200) return; // as CT: nothing taken across bone or air
            }
            // CT's voxel (i, j', k) is MR's (i, Ny − 1 − j', k); its source y likewise
            long i = idx % nx, jj = idx / nx % ny, k = idx / ((long)nx * ny);
            long to = (k * ny + (ny - 1 - jj)) * nx + i;
            double my = ny - 1 - sy;
            int mj0 = Math.Min((int)Math.Floor(my), ny - 2);
            double fx = sx - i0, fy = my - mj0, fz = sz - k0;
            for (int m = 0; m < src.Length; m++)
            {
                byte[] a = src[m];
                double v = 0;
                for (int c = 0; c < 8; c++)
                {
                    int di = c & 1, dj = (c >> 1) & 1, dk = c >> 2;
                    v += (di == 0 ? 1 - fx : fx) * (dj == 0 ? 1 - fy : fy) * (dk == 0 ? 1 - fz : fz) * a[((long)(k0 + dk) * ny + mj0 + dj) * nx + i0 + di];
                }
                dst[m][to] = (byte)Math.Clamp(Math.Round(v), 0, 255);
            }
            if (csf >= 0 && grey >= 0)
            {
                int moved = (int)Math.Round(efface * dst[csf][to]);
                if (moved > 0)
                {
                    dst[csf][to] -= (byte)moved;
                    dst[grey][to] = (byte)Math.Min(255, dst[grey][to] + moved);
                }
            }
        });
        return new MrHeadModel(nx, ny, model.Nz, model.SpacingMm, model.OriginMm, keys, dst);
    }

    private static int IndexOf(IReadOnlyList<string> keys, string key)
    {
        for (int t = 0; t < keys.Count; t++) if (keys[t] == key) return t;
        return -1;
    }

    /// <summary>The stand-in CT of <paramref name="model"/> in CT's frame (y flipped: +y anterior), air where no tissue is.</summary>
    internal static CtVoxelVolume StandInCt(MrHeadModel model)
    {
        int nx = model.Nx, ny = model.Ny, nz = model.Nz;
        double[] hu = model.TissueKeys.Select(StandInHu).ToArray();
        byte[][] maps = Enumerable.Range(0, hu.Length).Select(model.SharedFractions).ToArray();
        var ct = new short[(long)nx * ny * nz];
        Parallel.For(0, nz, k =>
        {
            for (int jj = 0; jj < ny; jj++)
            {
                long to = ((long)k * ny + jj) * nx, from = ((long)k * ny + (ny - 1 - jj)) * nx;
                for (int i = 0; i < nx; i++)
                {
                    double sum = 0, total = 0;
                    for (int t = 0; t < maps.Length; t++)
                    {
                        byte f = maps[t][from + i];
                        if (f == 0) continue;
                        sum += f * hu[t];
                        total += f;
                    }
                    double air = Math.Max(0, 255 - total);
                    ct[to + i] = (short)Math.Round((sum + air * CtVoxelVolume.AirHu) / Math.Max(255, total));
                }
            }
        });
        double oy = -(model.OriginMm.Y + (ny - 1) * model.SpacingMm);
        return new CtVoxelVolume("mr-stand-in-ct", 1, nx, ny, nz, model.SpacingMm, model.SpacingMm, model.SpacingMm,
            new Vec3(model.OriginMm.X, oy, model.OriginMm.Z), 120.0, ct);
    }
}
