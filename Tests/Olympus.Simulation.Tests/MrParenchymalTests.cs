using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Bleeds inside the brain on an MR head (D210, D211): CT's own clots (painted on the head's stand-in CT) as hyperacute clot, with CT's
/// oedema round them moved into the oedema maps. Ball head: white matter to 40 mm, grey to 76 mm, CSF to 80 mm, skull to 86 mm.
/// </summary>
public class MrParenchymalTests(ITestOutputHelper output)
{
    private const int N = 100;
    private const double Spacing = 2.0;
    private static readonly string[] Keys = ["brain-grey", "brain-white", "csf", "bone-cortical"];
    private static readonly double O = -(N - 1) * Spacing / 2;

    private static MrHeadModel Ball()
    {
        var maps = Keys.Select(_ => new byte[N * N * N]).ToArray();
        for (int z = 0; z < N; z++)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double r = Math.Sqrt(Math.Pow(O + x * Spacing, 2) + Math.Pow(O + y * Spacing, 2) + Math.Pow(O + z * Spacing, 2));
                    int key = r switch { < 40 => 1, < 76 => 0, < 80 => 2, < 86 => 3, _ => -1 };
                    if (key >= 0) maps[key][(z * N + y) * N + x] = 255;
                }
        return new MrHeadModel(N, N, N, Spacing, (O, O, O), Keys, maps);
    }

    [Fact]
    public void Contusions_are_cts_clusters_in_the_cortex_on_their_side_with_oedema_round_them()
    {
        MrHeadModel head = Ball();
        IntracranialBleed bleed = IntracranialBleed.Contusion(BleedSide.Right, 15.0);

        var (painted, ml) = MrLesions.WithParenchymal(head, (0, 0, 0), bleed);

        var keys = painted.TissueKeys.ToList();
        int core = keys.IndexOf(MrLesions.ClotCore), oedema = keys.IndexOf(MrLesions.GreyOedema);
        double left = 0, right = 0, deep = 0, oedemaSum = 0;
        for (int i = 0; i < N * N * N; i++)
        {
            oedemaSum += painted.Fractions(oedema)[i];
            byte b = painted.Fractions(core)[i];
            if (b == 0) continue;
            int x = i % N, y = i / N % N, z = i / (N * N);
            double px = O + x * Spacing, py = O + y * Spacing, pz = O + z * Spacing, r = Math.Sqrt(px * px + py * py + pz * pz);
            if (px > 0) left += b; else right += b;
            if (r < 50) deep += b;
        }
        // CT's own painter on the same head's stand-in CT (CT's frame: y flipped): the same blood, in the same place
        CtVoxelVolume ct = MrLesions.StandInCt(head);
        var centre = new Olympus.Simulation.Geometry.Vec3(0, 0, 0);
        float[] ctBlood = CtLesions.PaintParenchymal(ct, (short[])ct.Hu.Clone(), bleed, centre, CtLesions.InnerTable(ct, centre), Spacing);
        double ctMl = 0, cx = 0, cy = 0, cz = 0, mx = 0, my = 0, mz = 0, mrW = 0;
        for (int i = 0; i < N * N * N; i++)
        {
            int x = i % N, y = i / N % N, z = i / (N * N);
            float c = ctBlood[i];
            if (c > 0) { ctMl += c * 0.008; cx += c * (O + x * Spacing); cy += c * -(O + y * Spacing); cz += c * (O + z * Spacing); }
            byte b = painted.Fractions(core)[i];
            if (b > 0) { mrW += b; mx += b * (O + x * Spacing); my += b * (O + y * Spacing); mz += b * (O + z * Spacing); }
        }
        double ctW = ctMl / 0.008;
        double off = Math.Sqrt(Math.Pow(mx / mrW - cx / ctW, 2) + Math.Pow(my / mrW - cy / ctW, 2) + Math.Pow(mz / mrW - cz / ctW, 2));
        output.WriteLine($"CT paints {ctMl:F1} mL; MR's clot centre {off:F2} mm from CT's");
        Assert.InRange(ml, 0.97 * ctMl, 1.03 * ctMl);
        Assert.True(off < 0.5, $"{off:F2} mm");
        output.WriteLine($"contusion 15 mL asked: {ml:F1} mL painted, oedema {oedemaSum / 255 * 8 / 1000:F1} mL of grey matter");
        Assert.InRange(ml, 10.0, 20.0);
        Assert.Equal(0, left);        // its side of the falx
        Assert.Equal(0, deep);        // in the cortex, under the table
        Assert.True(oedemaSum > 0, "no oedema");
        Assert.True(head.Fractions(3) == painted.Fractions(3)); // bone is never written
    }

    [Fact]
    public void An_intraparenchymal_bleed_is_cts_lobulated_clot_with_a_deoxygenated_rim_and_oedema()
    {
        MrHeadModel head = Ball();
        IntracranialBleed bleed = IntracranialBleed.Intraparenchymal(BleedSide.Left, 30.0, ParenchymalSite.Lobar, ageHours: 12.0);

        var (painted, ml) = MrLesions.WithParenchymal(head, (0, 0, 0), bleed);

        var keys = painted.TissueKeys.ToList();
        int core = keys.IndexOf(MrLesions.ClotCore), rim = keys.IndexOf(MrLesions.ClotRim), oedema = keys.IndexOf(MrLesions.GreyOedema);
        CtVoxelVolume ct = MrLesions.StandInCt(head);
        var centre = new Olympus.Simulation.Geometry.Vec3(0, 0, 0);
        float[] ctBlood = CtLesions.PaintParenchymal(ct, (short[])ct.Hu.Clone(), bleed, centre, CtLesions.InnerTable(ct, centre), Spacing);
        double ctMl = 0, cx = 0, cy = 0, cz = 0, mx = 0, my = 0, mz = 0, mrW = 0, rimR = 0, coreR = 0, rimN = 0, coreN = 0, right = 0;
        for (int i = 0; i < N * N * N; i++)
        {
            int x = i % N, y = i / N % N, z = i / (N * N);
            float c = ctBlood[i];
            if (c > 0) { ctMl += c * 0.008; cx += c * (O + x * Spacing); cy += c * -(O + y * Spacing); cz += c * (O + z * Spacing); }
            double b = painted.Fractions(core)[i] + painted.Fractions(rim)[i];
            if (b > 0) { mrW += b; mx += b * (O + x * Spacing); my += b * (O + y * Spacing); mz += b * (O + z * Spacing); if (O + x * Spacing < 0) right += b; }
        }
        double ctW = ctMl / 0.008, ex = mx / mrW, ey = my / mrW, ez = mz / mrW;
        double off = Math.Sqrt(Math.Pow(ex - cx / ctW, 2) + Math.Pow(ey - cy / ctW, 2) + Math.Pow(ez - cz / ctW, 2));
        for (int i = 0; i < N * N * N; i++)
        {
            double d = Math.Sqrt(Math.Pow(O + i % N * Spacing - ex, 2) + Math.Pow(O + i / N % N * Spacing - ey, 2) + Math.Pow(O + i / (N * N) * Spacing - ez, 2));
            if (painted.Fractions(rim)[i] > 0) { rimR += d; rimN++; }
            if (painted.Fractions(core)[i] > 0) { coreR += d; coreN++; }
        }
        double oedemaSum = 0;
        foreach (byte v in painted.Fractions(oedema)) oedemaSum += v;
        output.WriteLine($"IPH 30 mL asked: MR {ml:F1} mL, CT {ctMl:F1} mL, centres {off:F2} mm apart; mean distance from the centre: rim {rimR / rimN:F1} mm, core {coreR / coreN:F1} mm");
        Assert.InRange(ml, 0.97 * ctMl, 1.03 * ctMl);
        Assert.InRange(ml, 27.0, 33.0);
        Assert.True(off < 0.5, $"{off:F2} mm");
        Assert.Equal(0, right);                                   // its side of the falx
        Assert.True(rimN > 0 && rimR / rimN > coreR / coreN + 3, "the rim is not outside the core");
        Assert.True(oedemaSum > 0, "no oedema");
    }

    [Fact]
    public void Other_kinds_leave_the_head_alone()
    {
        MrHeadModel head = Ball();

        Assert.Same(head, MrLesions.WithParenchymal(head, (0, 0, 0), new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 10.0)).Model);
    }
}
