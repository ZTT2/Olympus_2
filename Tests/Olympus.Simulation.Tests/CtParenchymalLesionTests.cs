using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>Bleeds inside the brain (<see cref="CtLesions"/>, D197): intraparenchymal haemorrhage and contusion, on a synthetic skull.</summary>
public class CtParenchymalLesionTests
{
    private const double Radius = 75.0, Shell = 6.0, Voxel = 1.0;

    /// <summary>A sphere of brain (30 HU) inside a bone shell in air, 1 mm voxels; a 1 mm marker sheet (−100 HU, not CSF, so never effaced) in the midline plane.</summary>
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
                    hu[((long)k * n + j) * n + i] = (short)(r < Radius ? (Math.Abs(x) < 0.6 ? -100 : 30) : r < Radius + Shell ? 1000 : -1000);
                }
        return new CtVoxelVolume("test-skull-midline", 1, n, n, n, Voxel, Voxel, Voxel, new Vec3(o, o, o), 120, hu);
    }

    private static readonly CtVoxelVolume Head = Skull();

    private static (double X, double Y, double Z) Position(CtVoxelVolume v, long idx)
    {
        int n = v.Nx;
        return (v.OriginMm.X + idx % n * v.DxMm, v.OriginMm.Y + idx / n % n * v.DyMm, v.OriginMm.Z + idx / ((long)n * n) * v.DzMm);
    }

    /// <summary>Where the midline marker sits (mm, +x = left) on the row through the head's centre.</summary>
    private static double Midline(CtVoxelVolume v)
    {
        Vec3 c = CtLesions.HeadCentre(Head);
        int k = (int)Math.Round((c.Z - v.OriginMm.Z) / v.DzMm), j = (int)Math.Round((c.Y - v.OriginMm.Y) / v.DyMm);
        double best = double.MaxValue, at = double.NaN;
        for (int i = 0; i < v.Nx; i++)
        {
            double x = v.OriginMm.X + i * v.DxMm;
            if (Math.Abs(x) <= 30 && v.At(i, j, k) < best) { best = v.At(i, j, k); at = x; }
        }
        return at;
    }

    [Fact]
    public void An_intraparenchymal_bleed_is_its_volume_of_acute_blood_inside_the_brain_on_its_side()
    {
        IntracranialBleed bleed = IntracranialBleed.Intraparenchymal(BleedSide.Right, 30.0);
        Assert.Equal(30.0, bleed.VolumeMl, 6);
        PaintedHead p = CtLesions.Paint(Head, [bleed], massEffect: false);
        Assert.InRange(p.VolumesMl[0], 27.0, 33.0);
        Assert.InRange(p.MaxThicknessMm[0], 37.0, 40.0); // the diameter of a 30 mL sphere: 38.5 mm
        var blood = new List<double>();
        for (long idx = 0; idx < Head.Hu.Length; idx++)
        {
            if (p.Volume.Hu[idx] == Head.Hu[idx]) continue;
            Assert.InRange(Head.Hu[idx], (short)-100, (short)60); // only the brain changes, never bone or air
            if (p.Volume.Hu[idx] > 50) { blood.Add(p.Volume.Hu[idx]); Assert.True(Position(Head, idx).X < 0, "blood on the left"); } // right = −x
        }
        double mean = blood.Average();
        Assert.InRange(mean, 57.0, 67.0); // CQ500 unanimous IPH: medians 57–67 HU
    }

    /// <summary>Mean CT number of the brain 2–6 mm outside the painted blood, and the voxels below 26 HU outside it.</summary>
    private static (double RimMean, int Dark) Oedema(CtVoxelVolume v)
    {
        int n = v.Nx;
        var blood = new bool[v.Hu.Length];
        for (long idx = 0; idx < v.Hu.Length; idx++) blood[idx] = v.Hu[idx] is > 45 and < 200;
        double sum = 0;
        int count = 0, dark = 0;
        for (long idx = 0; idx < v.Hu.Length; idx++)
        {
            if (blood[idx] || Head.Hu[idx] != 30) continue;
            if (v.Hu[idx] < 26) dark++;
            int i = (int)(idx % n), j = (int)(idx / n % n), k = (int)(idx / ((long)n * n));
            bool near = false, touching = false;
            for (int d = -6; d <= 6 && !touching; d += 1)
                foreach ((int di, int dj, int dk) in new[] { (d, 0, 0), (0, d, 0), (0, 0, d) })
                {
                    int ii = i + di, jj = j + dj, kk = k + dk;
                    if ((uint)ii >= (uint)n || (uint)jj >= (uint)n || (uint)kk >= (uint)n || !blood[((long)kk * n + jj) * n + ii]) continue;
                    if (Math.Abs(d) < 2) touching = true; else near = true;
                }
            if (near && !touching) { sum += v.Hu[idx]; count++; }
        }
        return (sum / count, dark);
    }

    [Fact]
    public void Oedema_darkens_the_brain_round_the_clot_and_widens_with_age()
    {
        (double early, int earlyDark) = Oedema(CtLesions.Paint(Head, [IntracranialBleed.Intraparenchymal(BleedSide.Left, 20.0, ageHours: 6)], massEffect: false).Volume);
        (double late, int lateDark) = Oedema(CtLesions.Paint(Head, [IntracranialBleed.Intraparenchymal(BleedSide.Left, 20.0, ageHours: 72)], massEffect: false).Volume);
        Assert.True(30 - early is >= 2.0 and <= 15.0, $"rim {early:F1} HU at 6 h"); // CQ500: 2–4 HU below the other side 3–12 mm out
        Assert.True(late < early, $"rim {early:F1} HU at 6 h, {late:F1} HU at 72 h");
        Assert.True(lateDark > 1.5 * earlyDark, $"oedema {earlyDark} voxels at 6 h, {lateDark} at 72 h");
    }

    [Fact]
    public void A_parenchymal_bleed_pushes_the_midline_away_more_for_a_bigger_one()
    {
        double Shift(double ml, bool mass = true) =>
            Midline(CtLesions.Paint(Head, [IntracranialBleed.Intraparenchymal(BleedSide.Left, ml, ParenchymalSite.Deep)], mass).Volume);
        Assert.Equal(0.0, Midline(Head), 0.6);
        Assert.Equal(0.0, Shift(40, mass: false), 0.6);
        double s15 = Shift(15), s40 = Shift(40), s70 = Shift(70);
        Assert.True(s15 <= 0 && s40 < s15 && s70 < s40, $"shifts {s15:F1}, {s40:F1}, {s70:F1} mm"); // left bleed: towards −x
        Assert.InRange(-s40, 2.0, 10.0);
    }

    [Fact]
    public void A_contusion_is_several_small_cortical_haemorrhages()
    {
        IntracranialBleed bleed = IntracranialBleed.Contusion(BleedSide.Right, 8.0, ParenchymalSite.InferiorFrontal);
        PaintedHead p = CtLesions.Paint(Head, [bleed]);
        Assert.InRange(p.VolumesMl[0], 5.0, 11.0); // some clots are mixed with brain
        CtVoxelVolume v = p.Volume;
        int n = v.Nx;
        Vec3 c = CtLesions.HeadCentre(Head);
        var seen = new bool[v.Hu.Length];
        int clusters = 0;
        for (long start = 0; start < v.Hu.Length; start++)
        {
            if (seen[start] || v.Hu[start] <= 48 || Head.Hu[start] >= CtLesions.BoneHu) continue;
            clusters++;
            var stack = new Stack<long>();
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                long q = stack.Pop();
                (double x, double y, double z) = Position(v, q);
                Assert.True(Math.Sqrt(x * x + y * y + z * z) > Radius - 25.0, "a contusion stays in the cortex");
                Assert.True(y - c.Y > 0, "frontal");
                foreach (long d in new long[] { 1, -1, n, -n, (long)n * n, -(long)n * n })
                {
                    long r = q + d;
                    if (r < 0 || r >= v.Hu.Length || seen[r] || v.Hu[r] <= 48 || Head.Hu[r] >= CtLesions.BoneHu) continue;
                    seen[r] = true;
                    stack.Push(r);
                }
            }
        }
        Assert.InRange(clusters, 3, 14);
    }

    [Fact]
    public void The_same_seed_paints_the_same_bleed_and_the_head_stays_untouched_without_one()
    {
        IntracranialBleed bleed = IntracranialBleed.Contusion(BleedSide.Left, 5.0, ParenchymalSite.AnteriorTemporal, seed: 3);
        string a = CtLesions.Paint(Head, [bleed]).Volume.ContentHash;
        Assert.Equal(a, CtLesions.Paint(Head, [bleed]).Volume.ContentHash);
        Assert.NotEqual(a, CtLesions.Paint(Head, [bleed with { Seed = 4 }]).Volume.ContentHash);
        Assert.Same(Head, CtLesions.Paint(Head, []).Volume);
        Assert.Equal(BleedKind.Intraparenchymal, IntracranialBleed.Intraparenchymal(BleedSide.Left, 10.0).Kind);
    }
}
