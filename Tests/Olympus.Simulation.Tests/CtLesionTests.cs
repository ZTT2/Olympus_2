using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>Bleeds painted into a voxel head (<see cref="CtLesions"/>), on a synthetic skull: a 6 mm bone shell around 30 HU brain.</summary>
public class CtLesionTests
{
    private const double Radius = 75.0, Shell = 6.0, Voxel = 1.0;

    /// <summary>A sphere of brain (30 HU) inside a bone shell (1000 HU) in air, centred at the origin, 1 mm voxels.</summary>
    private static CtVoxelVolume Skull()
    {
        int n = 170;
        var hu = new short[n * n * n];
        double o = -(n - 1) / 2.0 * Voxel;
        for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = o + i * Voxel, y = o + j * Voxel, z = o + k * Voxel, r = Math.Sqrt(x * x + y * y + z * z);
                    hu[((long)k * n + j) * n + i] = (short)(r < Radius ? 30 : r < Radius + Shell ? 1000 : -1000);
                }
        return new CtVoxelVolume("test-skull", 1, n, n, n, Voxel, Voxel, Voxel, new Vec3(o, o, o), 120, hu);
    }

    private static readonly CtVoxelVolume Head = Skull();

    [Fact]
    public void A_subdural_has_its_thickness_stays_on_its_side_and_looks_like_acute_blood()
    {
        PaintedHead p = CtLesions.Paint(Head, [new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 10.0, AzimuthDeg: 90, ElevationDeg: 20)]);
        Assert.InRange(p.MaxThicknessMm[0], 9.0, 11.5);
        Assert.InRange(p.VolumesMl[0], 40.0, 250.0);
        CtVoxelVolume v = p.Volume;
        int n = v.Nx, c = n / 2;
        var blood = new List<double>();
        for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    long idx = ((long)k * n + j) * n + i;
                    if (v.Hu[idx] == Head.Hu[idx]) continue;
                    Assert.True(i > c, "blood on the right of the falx"); // left = +x
                    if (Head.Hu[idx] == 30 && v.Hu[idx] > 45) blood.Add(v.Hu[idx]);
                }
        Assert.NotEmpty(blood);
        double mean = blood.Average(), sd = Math.Sqrt(blood.Average(b => (b - mean) * (b - mean)));
        Assert.InRange(mean, 58.0, 72.0);
        Assert.InRange(sd, 2.0, 6.0);
        Assert.Equal(Head.Hu.Length, v.Hu.Length);
        Assert.NotEqual(Head.ContentHash, v.ContentHash);
        Assert.Equal(Head.KeyAtVersion, v.KeyAtVersion);
    }

    [Fact]
    public void An_epidural_is_a_lens_thickest_at_its_centre_and_short_in_extent()
    {
        PaintedHead sdh = CtLesions.Paint(Head, [new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Right, 12.0)]);
        PaintedHead edh = CtLesions.Paint(Head, [new IntracranialBleed(BleedKind.Epidural, BleedSide.Right, 12.0)]);
        Assert.InRange(edh.MaxThicknessMm[0], 10.5, 13.5);
        Assert.True(edh.VolumesMl[0] < sdh.VolumesMl[0] / 3, $"epidural {edh.VolumesMl[0]:F0} mL against subdural {sdh.VolumesMl[0]:F0} mL");
    }

    [Fact]
    public void Painting_nothing_returns_the_head_and_the_same_seed_paints_the_same_bleed()
    {
        Assert.Same(Head, CtLesions.Paint(Head, []).Volume);
        var bleed = new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 8.0, Seed: 7);
        Assert.Equal(CtLesions.Paint(Head, [bleed]).Volume.ContentHash, CtLesions.Paint(Head, [bleed]).Volume.ContentHash);
        Assert.NotEqual(CtLesions.Paint(Head, [bleed]).Volume.ContentHash, CtLesions.Paint(Head, [bleed with { Seed = 8 }]).Volume.ContentHash);
    }

    /// <summary>The skull with a 1 mm CSF sheet (0 HU) in the midline plane (a septum/falx marker) and a 3 mm CSF layer under the table (sulci).</summary>
    private static CtVoxelVolume MarkedSkull()
    {
        var hu = (short[])Head.Hu.Clone();
        int n = Head.Nx;
        double o = Head.OriginMm.X;
        for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = o + i * Voxel, y = o + j * Voxel, z = o + k * Voxel, r = Math.Sqrt(x * x + y * y + z * z);
                    if (r >= Radius) continue;
                    if (Math.Abs(x) < 0.6 || r > Radius - 3.0) hu[((long)k * n + j) * n + i] = 0;
                }
        return new CtVoxelVolume("test-skull-marked", 1, n, n, n, Voxel, Voxel, Voxel, Head.OriginMm, 120, hu);
    }

    private static readonly CtVoxelVolume Marked = MarkedSkull();

    /// <summary>Where the midline marker sits (mm, +x = left) on the row through the head's centre: the lowest CT number within 30 mm of the midline.</summary>
    private static double Midline(CtVoxelVolume v)
    {
        Vec3 c = CtLesions.HeadCentre(Head);
        int k = (int)Math.Round((c.Z - v.OriginMm.Z) / v.DzMm), j = (int)Math.Round((c.Y - v.OriginMm.Y) / v.DyMm);
        double best = double.MaxValue, at = double.NaN;
        for (int i = 0; i < v.Nx; i++)
        {
            double x = v.OriginMm.X + i * v.DxMm;
            if (Math.Abs(x) > 30) continue;
            if (v.At(i, j, k) < best) { best = v.At(i, j, k); at = x; }
        }
        return at;
    }

    [Fact]
    public void A_bleed_pushes_the_midline_to_the_other_side_more_for_a_thicker_one()
    {
        double Shift(BleedKind kind, BleedSide side, double mm, bool mass = true) =>
            Midline(CtLesions.Paint(Marked, [new IntracranialBleed(kind, side, mm, AzimuthDeg: 90, ElevationDeg: 10)], mass).Volume);
        Assert.Equal(0.0, Midline(Marked), 0.6);
        Assert.Equal(0.0, Shift(BleedKind.AcuteSubdural, BleedSide.Left, 12, mass: false), 0.6);
        double s7 = Shift(BleedKind.AcuteSubdural, BleedSide.Left, 7), s12 = Shift(BleedKind.AcuteSubdural, BleedSide.Left, 12), s22 = Shift(BleedKind.AcuteSubdural, BleedSide.Left, 22);
        Assert.InRange(-s12, 5.0, 12.0); // CQ500: about 0.7 x the thickness
        Assert.True(-s7 < -s12 && -s12 < -s22, $"shifts {s7:F1}, {s12:F1}, {s22:F1} mm");
        Assert.InRange(Shift(BleedKind.AcuteSubdural, BleedSide.Right, 12), 5.0, 12.0);
        Assert.InRange(-Shift(BleedKind.Epidural, BleedSide.Left, 20), 2.0, 15.0);
    }

    [Fact]
    public void Mass_effect_moves_only_the_brain_and_effaces_the_sulci_under_the_bleed()
    {
        CtVoxelVolume v = CtLesions.Paint(Marked, [new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 12.0, AzimuthDeg: 90, ElevationDeg: 10)]).Volume;
        int n = v.Nx, c = n / 2;
        long csfLeftBefore = 0, csfLeftAfter = 0, csfRightBefore = 0, csfRightAfter = 0;
        for (long idx = 0; idx < v.Hu.Length; idx++)
        {
            if (Marked.Hu[idx] >= CtLesions.BoneHu || Marked.Hu[idx] <= -500) Assert.Equal(Marked.Hu[idx], v.Hu[idx]); // bone and air never move
            int i = (int)(idx % n);
            if (Math.Abs(i - c) < 3) continue;
            bool left = i > c;
            if (Marked.Hu[idx] is > -50 and < 15) { if (left) csfLeftBefore++; else csfRightBefore++; }
            if (v.Hu[idx] is > -50 and < 15) { if (left) csfLeftAfter++; else csfRightAfter++; }
        }
        Assert.True(csfLeftAfter < csfLeftBefore * 0.85, $"left sulci {csfLeftBefore} -> {csfLeftAfter} voxels");
        Assert.True(csfRightAfter > csfRightBefore * 0.9, $"right sulci {csfRightBefore} -> {csfRightAfter} voxels");
    }

    /// <summary>Blood depth (mm) from the inner table along the x row at y = <paramref name="yMm"/> through the head's centre plane.</summary>
    private static double DepthAt(CtVoxelVolume v, double yMm)
    {
        Vec3 c = CtLesions.HeadCentre(Head);
        int k = (int)Math.Round((c.Z - v.OriginMm.Z) / v.DzMm), j = (int)Math.Round((c.Y + yMm - v.OriginMm.Y) / v.DyMm);
        double depth = 0;
        for (int i = 0; i < v.Nx; i++)
            if (v.At(i, j, k) > 45 && v.At(i, j, k) < 200) depth += v.DxMm;
        return depth;
    }

    [Fact]
    public void An_epidural_has_a_rounded_inner_margin_not_an_apex()
    {
        CtVoxelVolume v = CtLesions.Paint(Head, [new IntracranialBleed(BleedKind.Epidural, BleedSide.Right, 20.0, AzimuthDeg: 90, ElevationDeg: 0)], massEffect: false).Volume;
        double centre = DepthAt(v, 0), off = DepthAt(v, 10);
        Assert.InRange(centre, 18.0, 22.0);
        Assert.True(off > 0.85 * centre, $"depth {centre:F0} mm at the centre, {off:F0} mm 10 mm away"); // a cone-like apex gave ~0.7
        Assert.Equal(20.0, CtLesions.EpiduralLensMm(20.0, 0.0), 6);
        Assert.Equal(0.0, CtLesions.EpiduralLensMm(20.0, CtLesions.EpiduralExtentDeg * Math.PI / 180.0), 6);
    }

    [Fact]
    public void A_big_bleed_moves_neighbouring_rows_of_brain_together()
    {
        // a CSF sheet 30 mm in from the right table: after a 22 mm epidural's push it must stay a smooth surface (no row-by-row steps)
        var hu = (short[])Head.Hu.Clone();
        int n = Head.Nx;
        double o = Head.OriginMm.X;
        for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = o + i * Voxel, y = o + j * Voxel, z = o + k * Voxel;
                    if (Math.Sqrt(x * x + y * y + z * z) < Radius && Math.Abs(x + 45.0) < 0.6) hu[((long)k * n + j) * n + i] = 0;
                }
        var sheet = new CtVoxelVolume("test-skull-sheet", 1, n, n, n, Voxel, Voxel, Voxel, Head.OriginMm, 120, hu);
        CtVoxelVolume v = CtLesions.Paint(sheet, [new IntracranialBleed(BleedKind.Epidural, BleedSide.Right, 22.0, AzimuthDeg: 90, ElevationDeg: 0)]).Volume;
        Vec3 c = CtLesions.HeadCentre(Head);
        int kc = (int)Math.Round((c.Z - v.OriginMm.Z) / v.DzMm), jc = (int)Math.Round((c.Y - v.OriginMm.Y) / v.DyMm);
        var at = new List<double>();
        for (int j = jc - 15; j <= jc + 15; j++)
        {
            double best = double.MaxValue; // the sheet: the lowest CT number between 50 and 15 mm right of the midline, sub-voxel centroid
            int bi = -1;
            for (int i = 0; i < n; i++)
            {
                double x = o + i * Voxel;
                if (x < -50 || x > -15 || v.At(i, j, kc) >= best) continue;
                best = v.At(i, j, kc);
                bi = i;
            }
            double sw = 0, sx = 0;
            for (int i = bi - 3; i <= bi + 3; i++)
            {
                double w = Math.Max(0, 26 - v.At(i, j, kc));
                sw += w;
                sx += w * (o + i * Voxel);
            }
            at.Add(sx / sw);
        }
        Assert.True(at[15] > -43.0, $"the sheet moved to {at[15]:F1} mm"); // pushed towards the midline
        for (int m = 1; m < at.Count - 1; m++)
            Assert.True(Math.Abs(at[m + 1] - 2 * at[m] + at[m - 1]) <= 0.6, $"rows {m - 1}..{m + 1}: {at[m - 1]:F1}, {at[m]:F1}, {at[m + 1]:F1} mm");
    }

    [Fact]
    public void The_inner_table_is_found_at_the_shell()
    {
        Vec3 centre = CtLesions.HeadCentre(Head);
        float[] table = CtLesions.InnerTable(Head, new Vec3(0, 0, 0));
        Assert.All(table.Where(t => !float.IsNaN(t)), t => Assert.InRange(t, Radius - 1.0, Radius + 1.0));
        Assert.InRange(centre.X, -1.0, 1.0);
        Assert.InRange(centre.Y, -1.0, 1.0);
    }
}
