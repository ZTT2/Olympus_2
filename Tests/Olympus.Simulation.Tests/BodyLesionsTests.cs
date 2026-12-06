using System.IO.Compression;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Liver injuries and free blood painted into a synthetic abdomen (<see cref="BodyLesions"/>): an elliptical trunk (fat, a muscle wall),
/// liver, spleen, kidneys, bowel, bladder, spine and vessels, 1.5 mm body voxels with labels on a 3 mm grid.
/// </summary>
public class BodyLesionsTests
{
    private const double BodyVoxel = 1.5, LabelVoxel = 3.0, HalfX = 150, HalfY = 110, Height = 270;

    private static readonly Dictionary<int, string> Classes = new()
    {
        [1] = "spleen", [2] = "kidney_right", [3] = "kidney_left", [4] = "gallbladder", [5] = "liver", [6] = "stomach", [11] = "lung_lower_lobe_left",
        [14] = "lung_lower_lobe_right", [18] = "small_bowel", [20] = "colon", [21] = "urinary_bladder", [31] = "vertebrae_L1", [52] = "aorta",
        [63] = "inferior_vena_cava", [64] = "portal_vein_and_splenic_vein", [88] = "iliopsoas_left", [89] = "iliopsoas_right",
    };

    /// <summary>The class and CT number at (x, y, z) mm (x patient left, y anterior, z cranial; trunk centred on x = y = 0).</summary>
    private static (byte Id, short Hu) Classify(double x, double y, double z)
    {
        double e = Math.Sqrt(x * x / (HalfX * HalfX) + y * y / (HalfY * HalfY));
        if (e > 0.99) return (0, -1000);
        if (e > 0.88) return (0, -100); // subcutaneous fat
        if (e > 0.82) return (0, 50); // muscle wall
        static double Q(double v, double c, double r) => (v - c) * (v - c) / (r * r);
        if (z > 240) return (x > 0 ? (byte)11 : (byte)14, -850);
        if (x * x + (y + 80) * (y + 80) < 22 * 22) return (31, 500);
        if ((x + 15) * (x + 15) + y * y + (z - 170) * (z - 170) < 8 * 8) return (64, 170);
        if ((x + 20) * (x + 20) + (y + 45) * (y + 45) < 11 * 11 && z > 60 && z < 235) return (63, 150);
        if ((x - 15) * (x - 15) + (y + 50) * (y + 50) < 11 * 11 && z > 40 && z < 235) return (52, 200);
        if (Q(x, -10, 15) + Q(y, 45, 15) + Q(z, 150, 15) < 1) return (4, 10);
        if (Q(x, -45, 75) + Q(y, 5, 75) + Q(z, 185, 55) < 1) return (5, 100);
        if (Q(x, -65, 30) + Q(y, -55, 25) + Q(z, 130, 50) < 1) return (2, 180);
        if (Q(x, 65, 30) + Q(y, -55, 25) + Q(z, 130, 50) < 1) return (3, 180);
        if (Q(x, 80, 35) + Q(y, -20, 45) + Q(z, 180, 45) < 1) return (1, 120);
        if (Q(x, 45, 35) + Q(y, 30, 30) + Q(z, 175, 35) < 1) return (6, 30);
        if ((Math.Abs(x) - 40) * (Math.Abs(x) - 40) + (y + 70) * (y + 70) < 18 * 18 && z < 120) return (x > 0 ? (byte)88 : (byte)89, 50);
        if ((Math.Abs(x) - 95) * (Math.Abs(x) - 95) + (y + 10) * (y + 10) < 18 * 18 && z > 50 && z < 140) return (20, -200);
        if (Q(x, 0, 40) + Q(y, 20, 35) + Q(z, 25, 30) < 1) return (21, 5);
        foreach (double bx in new[] { -60.0, -20, 20, 60 })
            foreach (double by in new[] { -10.0, 30 })
                foreach (double bz in new[] { 60.0, 100 })
                    if (Q(x, bx, 16) + Q(y, by, 16) + Q(z, bz, 16) < 1) return (18, 40);
        return (0, -100);
    }

    private static (CtVoxelVolume Body, BodyLabels Labels) Build()
    {
        int nx = (int)(2 * HalfX / BodyVoxel), ny = (int)(2 * HalfY / BodyVoxel), nz = (int)(Height / BodyVoxel);
        var hu = new short[(long)nx * ny * nz];
        Parallel.For(0, nz, k =>
        {
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                    hu[((long)k * ny + j) * nx + i] = Classify(i * BodyVoxel - HalfX, j * BodyVoxel - HalfY, k * BodyVoxel).Hu;
        });
        int lx = (int)(2 * HalfX / LabelVoxel), ly = (int)(2 * HalfY / LabelVoxel), lz = (int)(Height / LabelVoxel);
        var ids = new byte[(long)lx * ly * lz];
        for (int c = 0; c < lz; c++)
            for (int b = 0; b < ly; b++)
                for (int a = 0; a < lx; a++)
                    ids[((long)c * ly + b) * lx + a] = Classify(a * LabelVoxel - HalfX, b * LabelVoxel - HalfY, c * LabelVoxel).Id;
        var body = new CtVoxelVolume("test-body", 1, nx, ny, nz, BodyVoxel, BodyVoxel, BodyVoxel, new Vec3(-HalfX, -HalfY, 0), 120, hu);
        return (body, new BodyLabels(lx, ly, lz, LabelVoxel, LabelVoxel, LabelVoxel, ids, Classes));
    }

    private static readonly Lazy<(CtVoxelVolume Body, BodyLabels Labels)> Synthetic = new(Build);
    private static CtVoxelVolume Body => Synthetic.Value.Body;
    private static BodyLabels Labels => Synthetic.Value.Labels;
    private static readonly Dictionary<int, PaintedBody> Grades = [];

    private static PaintedBody Grade(int g)
    {
        lock (Grades)
        {
            if (!Grades.TryGetValue(g, out PaintedBody? p)) Grades[g] = p = BodyLesions.Paint(Body, Labels, [new LiverLaceration(g)]);
            return p;
        }
    }

    [Fact]
    public void No_injuries_give_back_the_same_body()
    {
        PaintedBody p = BodyLesions.Paint(Body, Labels, []);
        Assert.Same(Body, p.Volume);
        Assert.Empty(p.Measures);
    }

    [Fact]
    public void The_painter_can_record_where_it_put_blood()
    {
        PaintedBody plain = BodyLesions.Paint(Body, Labels, [new LiverLaceration(3), new Haemoperitoneum(300)]);
        PaintedBody marked = BodyLesions.Paint(Body, Labels, [new LiverLaceration(3), new Haemoperitoneum(300)], recordBlood: true);

        Assert.Null(plain.Blood);                                           // CT does not pay for it
        Assert.Equal(plain.Volume.Hu, marked.Volume.Hu);                    // recording changes no CT number
        byte[] blood = marked.Blood!;
        Assert.Equal(Body.Hu.LongLength, blood.LongLength);
        long changed = 0, marks = 0, stray = 0;
        for (long v = 0; v < blood.LongLength; v++)
        {
            bool painted = marked.Volume.Hu[v] != Body.Hu[v];
            if (painted) changed++;
            if (blood[v] > 0) marks++;
            if (blood[v] > 0 && !painted && blood[v] > 128) stray++;        // a mostly-blood voxel always changed its CT number
        }
        Assert.True(marks > 0 && marks >= changed * 0.9, $"{marks} marked, {changed} changed");
        Assert.Equal(0, stray);
        double ml = blood.Sum(b => b / 255.0) * Body.DxMm * Body.DyMm * Body.DzMm / 1000;
        double paintedMl = marked.Measures[0].VolumeMl + marked.Measures[1].VolumeMl;      // the laceration's clefts and clot, and the free blood
        Assert.InRange(ml, 0.9 * paintedMl, 1.2 * paintedMl + 5);
    }

    [Fact]
    public void Painting_is_deterministic_for_a_seed_and_keeps_the_key()
    {
        PaintedBody a = Grade(3), b = BodyLesions.Paint(Body, Labels, [new LiverLaceration(3)]), c = BodyLesions.Paint(Body, Labels, [new LiverLaceration(3, Seed: 2)]);
        Assert.Equal(a.Volume.ContentHash, b.Volume.ContentHash);
        Assert.NotEqual(a.Volume.ContentHash, c.Volume.ContentHash);
        Assert.NotEqual(Body.ContentHash, a.Volume.ContentHash);
        Assert.Equal(Body.KeyAtVersion, a.Volume.KeyAtVersion);
    }

    [Fact]
    public void Grades_follow_the_AAST_scale_deeper_and_larger_with_grade()
    {
        BodyInjuryMeasure[] m = [.. Enumerable.Range(1, 5).Select(g => Grade(g).Measures[0])];
        Assert.InRange(m[0].DepthMm, 2.0, 10.0);
        Assert.InRange(m[1].DepthMm, 10.0, 30.0);
        Assert.True(m[2].DepthMm > 30.0, $"grade III depth {m[2].DepthMm:F1} mm");
        Assert.True(m[3].DepthMm >= m[2].DepthMm && m[4].DepthMm >= m[2].DepthMm, "grades IV and V are at least as deep as III");
        Assert.InRange(m[0].SubcapsularSurfacePercent, 2.0, 10.0);
        Assert.InRange(m[1].SubcapsularSurfacePercent, 10.0, 50.0);
        Assert.True(m[2].SubcapsularSurfacePercent > 50.0, $"grade III haematoma covers {m[2].SubcapsularSurfacePercent:F0} %");
        Assert.InRange(m[1].LengthMm, 10.0, 100.0);
        Assert.InRange(m[3].DisruptedLobePercent, 25.0, 75.0);
        Assert.True(m[4].DisruptedLobePercent > 75.0, $"grade V disrupts {m[4].DisruptedLobePercent:F0} %");
        Assert.All(m[..3], x => Assert.Equal(0.0, x.ActiveBleedingMl));
        Assert.All(m[3..], x => Assert.True(x.ActiveBleedingMl > 0.2));
        for (int g = 1; g < 5; g++) Assert.True(m[g].VolumeMl > m[g - 1].VolumeMl, $"grade {g + 1} ({m[g].VolumeMl:F0} mL) larger than grade {g} ({m[g - 1].VolumeMl:F0} mL)");
    }

    [Fact]
    public void A_laceration_stays_in_the_liver_and_reads_below_it()
    {
        CtVoxelVolume v = Grade(3).Volume;
        var lac = new List<double>();
        for (long n = 0; n < v.Hu.Length; n++)
        {
            if (v.Hu[n] == Body.Hu[n]) continue;
            int i = (int)(n % v.Nx), j = (int)(n / v.Nx % v.Ny), k = (int)(n / ((long)v.Nx * v.Ny));
            (byte id, _) = Classify(i * BodyVoxel - HalfX, j * BodyVoxel - HalfY, k * BodyVoxel);
            Assert.True(id == 5 || NearLiver(i, j, k), $"grade III painted outside the liver at ({i}, {j}, {k})");
            if (Body.Hu[n] == 100 && v.Hu[n] < 85) lac.Add(v.Hu[n]);
        }
        Assert.NotEmpty(lac);
        lac.Sort();
        Assert.InRange(lac[lac.Count / 2], 50.0, 75.0); // clefts 38 below and clot 55 HU in a 100 HU liver
    }

    /// <summary>Within one label voxel of the liver (the label grid is coarser than the body's).</summary>
    private static bool NearLiver(int i, int j, int k) => Near(i, j, k, 2, 5, 5);

    /// <summary>Within <paramref name="r"/> body voxels of class <paramref name="a"/> or <paramref name="b"/>.</summary>
    private static bool Near(int i, int j, int k, int r, byte a, byte b)
    {
        for (int dk = -r; dk <= r; dk++)
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                    if (Classify((i + di) * BodyVoxel - HalfX, (j + dj) * BodyVoxel - HalfY, (k + dk) * BodyVoxel).Id is var id && (id == a || id == b)) return true;
        return false;
    }

    [Theory]
    [InlineData(200.0)]
    [InlineData(1000.0)]
    public void Free_blood_has_the_volume_asked_and_stays_in_the_peritoneal_space(double ml)
    {
        PaintedBody p = BodyLesions.Paint(Body, Labels, [new Haemoperitoneum(ml)]);
        Assert.InRange(p.Measures[0].VolumeMl, 0.9 * ml, 1.1 * ml);
        Assert.True(p.Measures[0].ClotMl > 1.0 && p.Measures[0].ClotMl < 0.5 * ml, $"sentinel clot {p.Measures[0].ClotMl:F0} mL");
        BodyLesions.PeritonealSpace space = BodyLesions.PeritonealCavity(Body, Labels)!;
        CtVoxelVolume v = p.Volume;
        var blood = new List<double>();
        for (long n = 0; n < v.Hu.Length; n++)
        {
            if (v.Hu[n] == Body.Hu[n]) continue;
            int i = (int)(n % v.Nx), j = (int)(n / v.Nx % v.Ny), k = (int)(n / ((long)v.Nx * v.Ny));
            double x = i * BodyVoxel - HalfX, y = j * BodyVoxel - HalfY, z = k * BodyVoxel;
            Assert.Equal(0, Labels.AtBodyVoxel(Body, i, j, k));
            // the wall only in the potential space against the liver or spleen (no mass effect: blood stands in for the abutting wall there)
            Assert.True(x * x / (HalfX * HalfX) + y * y / (HalfY * HalfY) < 0.82 * 0.82 || Near(i, j, k, 4, 5, 1), $"blood in the abdominal wall at ({x}, {y}, {z})");
            Assert.True(InCavity(space, i, j, k), $"blood outside the peritoneal space at ({x}, {y}, {z})");
            if (Body.Hu[n] == -100 && v.Hu[n] > 20) blood.Add(v.Hu[n]);
        }
        blood.Sort();
        Assert.InRange(blood[blood.Count / 2], 33.0, 48.0);
    }

    /// <summary>The body voxel's nearest label voxel, or one next to it, is in the cavity approximation (edges blend over one label voxel).</summary>
    private static bool InCavity(BodyLesions.PeritonealSpace space, int i, int j, int k)
    {
        int a = (int)Math.Round(i * BodyVoxel / LabelVoxel), b = (int)Math.Round(j * BodyVoxel / LabelVoxel), c = (int)Math.Round(k * BodyVoxel / LabelVoxel);
        for (int dc = -1; dc <= 1; dc++)
            for (int db = -1; db <= 1; db++)
                for (int da = -1; da <= 1; da++)
                    if (space.Box.Contains(a + da, b + db, c + dc) && space.Candidate[space.Box.Index(a + da, b + db, c + dc)] != 0) return true;
        return false;
    }

    [Fact]
    public void Free_blood_fills_the_hepatorenal_space_before_the_left_upper_quadrant()
    {
        CtVoxelVolume v = BodyLesions.Paint(Body, Labels, [new Haemoperitoneum(200)]).Volume;
        int right = 0, left = 0;
        for (long n = 0; n < v.Hu.Length; n++)
        {
            if (v.Hu[n] == Body.Hu[n]) continue;
            int i = (int)(n % v.Nx), k = (int)(n / ((long)v.Nx * v.Ny));
            double x = i * BodyVoxel - HalfX, z = k * BodyVoxel;
            if (z > 110 && x < 0) right++;
            if (z > 110 && x > 40) left++;
        }
        Assert.True(right > 5 * Math.Max(1, left), $"right upper {right}, left upper {left} voxels");
    }

    [Fact]
    public void A_laceration_is_the_source_of_the_free_blood_painted_with_it()
    {
        PaintedBody p = BodyLesions.Paint(Body, Labels, [new LiverLaceration(4), new Haemoperitoneum(500)]);
        Assert.Equal(2, p.Measures.Count);
        Assert.True(p.Measures[0].DepthMm > 30);
        Assert.InRange(p.Measures[1].VolumeMl, 450.0, 550.0);
    }

    [Fact]
    public void Bad_injuries_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BodyLesions.Paint(Body, Labels, [new LiverLaceration(6)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => BodyLesions.Paint(Body, Labels, [new Haemoperitoneum(0)]));
    }

    [Fact]
    public void Labels_read_from_a_gzipped_nifti_map_onto_the_body()
    {
        var ids = new byte[4 * 3 * 2];
        for (int n = 0; n < ids.Length; n++) ids[n] = (byte)(n % 7);
        var hdr = new byte[352];
        BitConverter.GetBytes(348).CopyTo(hdr, 0);
        BitConverter.GetBytes((short)3).CopyTo(hdr, 40);
        BitConverter.GetBytes((short)4).CopyTo(hdr, 42);
        BitConverter.GetBytes((short)3).CopyTo(hdr, 44);
        BitConverter.GetBytes((short)2).CopyTo(hdr, 46);
        BitConverter.GetBytes((short)2).CopyTo(hdr, 70);
        BitConverter.GetBytes(-1.5f).CopyTo(hdr, 80);
        BitConverter.GetBytes(1.5f).CopyTo(hdr, 84);
        BitConverter.GetBytes(2.0f).CopyTo(hdr, 88);
        BitConverter.GetBytes(352f).CopyTo(hdr, 108);
        BitConverter.GetBytes(1f).CopyTo(hdr, 112);
        var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true)) { gz.Write(hdr); gz.Write(ids); }
        ms.Position = 0;
        BodyLabels l = BodyLabels.ReadNifti(ms, BodyLabels.ReadClasses("{\"5\": \"liver\", \"1\": \"spleen\"}"));
        Assert.Equal((4, 3, 2), (l.Nx, l.Ny, l.Nz));
        Assert.Equal((1.5, 1.5, 2.0), (l.DxMm, l.DyMm, l.DzMm));
        Assert.Equal(ids, l.Ids);
        Assert.Equal(5, l.IdOf("Liver"));
        Assert.Equal(-1, l.IdOf("kidney_left"));
        var body = new CtVoxelVolume("b", 1, 8, 6, 4, 0.75, 0.75, 1.0, Vec3.Zero, 120, new short[8 * 6 * 4]);
        Assert.Equal(l.At(2, 1, 1), l.AtBodyVoxel(body, 4, 2, 2)); // 4·0.75/1.5 = 2, 2·0.75/1.5 = 1, 2·1/2 = 1
    }
}
