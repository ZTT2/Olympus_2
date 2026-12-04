using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Mass effect on an MR head (D204): the brain pushed away from a subdural or epidural through CT's own row maps, on a ball head
/// (inner table 80 mm from the centre) with a white-matter sheet on the midline to show the shift.
/// </summary>
public class MrMassEffectTests(ITestOutputHelper output)
{
    private const int N = 100;
    private const double Spacing = 2.0;
    private static readonly string[] Keys = ["brain-grey", "brain-white", "csf", "bone-cortical", "adipose"];
    private const int Grey = 0, White = 1, Csf = 2, Bone = 3, Fat = 4;
    private static readonly double O = -(N - 1) * Spacing / 2;

    /// <summary>Grey matter to 76 mm with a white sheet |x| &lt; 3 mm inside 60 mm, CSF to 80 mm, skull to 86 mm, fat to 90 mm.</summary>
    private static MrHeadModel Ball()
    {
        var maps = Keys.Select(_ => new byte[N * N * N]).ToArray();
        for (int z = 0; z < N; z++)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double px = O + x * Spacing, r = Math.Sqrt(px * px + Math.Pow(O + y * Spacing, 2) + Math.Pow(O + z * Spacing, 2));
                    int key = r switch { < 60 when Math.Abs(px) < 3 => White, < 76 => Grey, < 80 => Csf, < 86 => Bone, < 90 => Fat, _ => -1 };
                    if (key >= 0) maps[key][(z * N + y) * N + x] = 255;
                }
        return new MrHeadModel(N, N, N, Spacing, (O, O, O), Keys, maps);
    }

    /// <summary>Centre (x, mm) of the midline sheet in a box round (0, 0, 10): weights from <paramref name="weight"/> per voxel.</summary>
    private static double MidlineX(Func<long, double> weight)
    {
        double sum = 0, wx = 0;
        for (int z = 0; z < N; z++)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double px = O + x * Spacing, py = O + y * Spacing, pz = O + z * Spacing;
                    if (Math.Abs(px) > 20 || Math.Abs(py) > 20 || pz < 0 || pz > 20) continue;
                    double w = weight((z * N + y) * N + x);
                    sum += w;
                    wx += w * px;
                }
        return wx / sum;
    }

    private static IntracranialBleed LeftSubdural => new(BleedKind.AcuteSubdural, BleedSide.Left, 12.0, 90, 15);

    [Fact]
    public void A_left_subdural_pushes_the_midline_to_the_right_as_on_ct()
    {
        MrHeadModel head = Ball();

        MrHeadModel pushed = MrLesions.WithMassEffect(head, (0, 0, 0), LeftSubdural);

        double before = MidlineX(i => head.Fractions(White)[(int)i]), after = MidlineX(i => pushed.Fractions(White)[(int)i]);
        // CT on the same head (its stand-in CT, CT's frame), through CT's own Displace: the sheet is the voxels darker than grey matter
        CtVoxelVolume ct = MrLesions.StandInCt(head);
        var centre = new Vec3(0, 0, 0);
        short[] hu = CtLesions.Displace(ct, [LeftSubdural], centre, CtLesions.InnerTable(ct, centre), Spacing);
        double ctAfter = MidlineX(i => hu[i] > 18 ? Math.Clamp((38.0 - hu[i]) / 10.0, 0, 1) : 0);
        output.WriteLine($"midline x: before {before:F2} mm, MR after {after:F2} mm, CT after {ctAfter:F2} mm");
        Assert.InRange(before, -0.05, 0.05);
        Assert.InRange(after, -12.0, -2.0); // towards the patient's right
        Assert.InRange(after - ctAfter, -0.5, 0.5);
    }

    [Fact]
    public void A_deep_right_intraparenchymal_bleed_pushes_the_midline_left_as_on_ct()
    {
        MrHeadModel head = Ball();
        var bleed = IntracranialBleed.Intraparenchymal(BleedSide.Right, 40.0, ParenchymalSite.Deep);

        MrHeadModel pushed = MrLesions.WithMassEffect(head, (0, 0, 0), bleed);

        double after = MidlineX(i => pushed.Fractions(White)[(int)i]);
        // CT on its stand-in, through CT's own Paint (the push alone: the clot is painted elsewhere in its rows)
        CtVoxelVolume ct = MrLesions.StandInCt(head);
        var centre = new Vec3(0, 0, 0);
        short[] hu = (short[])ct.Hu.Clone();
        CtLesions.ParenchymalPush(ct, ct.Hu, bleed, centre, CtLesions.InnerTable(ct, centre), (idx, sx, sy, sz, _) =>
        {
            int i0 = (int)Math.Floor(sx), j0 = (int)Math.Floor(sy), k0 = (int)Math.Floor(sz);
            double fx = sx - i0, fy = sy - j0, fz = sz - k0, v = 0;
            for (int c = 0; c < 8; c++)
            {
                int di = c & 1, dj = (c >> 1) & 1, dk = c >> 2;
                short s = ct.Hu[((long)(k0 + dk) * N + j0 + dj) * N + i0 + di];
                if (s >= CtLesions.BoneHu || s < -200) return;
                v += (di == 0 ? 1 - fx : fx) * (dj == 0 ? 1 - fy : fy) * (dk == 0 ? 1 - fz : fz) * s;
            }
            hu[idx] = (short)Math.Round(v);
        });
        double ctAfter = MidlineX(i => hu[i] > 18 ? Math.Clamp((38.0 - hu[i]) / 10.0, 0, 1) : 0);
        output.WriteLine($"midline x after a 40 mL deep right IPH: MR {after:F2} mm, CT {ctAfter:F2} mm");
        Assert.InRange(after, 0.5, 10.0); // towards the patient's left
        Assert.InRange(after - ctAfter, -0.5, 0.5);
        Assert.True(head.Fractions(Bone) == pushed.Fractions(Bone) || head.Fractions(Bone).SequenceEqual(pushed.Fractions(Bone)), "bone moved");
    }

    [Fact]
    public void Bone_and_scalp_never_move_and_every_voxel_keeps_its_contents()
    {
        MrHeadModel head = Ball();

        MrHeadModel pushed = MrLesions.WithMassEffect(head, (0, 0, 0), LeftSubdural);

        Assert.True(head.Fractions(Bone) == pushed.Fractions(Bone));
        Assert.True(head.Fractions(Fat) == pushed.Fractions(Fat));
        Assert.False(head.Fractions(Grey) == pushed.Fractions(Grey));
        int worst = 0;
        for (int i = 0; i < N * N * N; i++)
        {
            int total = 0;
            for (int t = 0; t < Keys.Length; t++) total += pushed.Fractions(t)[i];
            int was = 0;
            for (int t = 0; t < Keys.Length; t++) was += head.Fractions(t)[i];
            if (was == 255) worst = Math.Max(worst, Math.Abs(total - 255));
        }
        Assert.True(worst <= Keys.Length, $"a voxel's fractions add up to 255 ± {worst}");
    }

    [Fact]
    public void Csf_squeezed_under_the_bleed_becomes_cortex()
    {
        MrHeadModel head = Ball();

        MrHeadModel pushed = MrLesions.WithMassEffect(head, (0, 0, 0), LeftSubdural);

        double Sum(MrHeadModel m, int t) { double s = 0; foreach (byte b in m.Fractions(t)) s += b; return s; }
        Assert.True(Sum(pushed, Csf) < Sum(head, Csf) * 0.98, "no CSF effaced");
    }

    [Theory]
    [InlineData(BleedKind.Subarachnoid)]
    [InlineData(BleedKind.Intraventricular)] // CSF kinds never push (D195); contusions do, as on CT (D210)
    public void Kinds_without_a_push_on_mr_leave_the_head_alone(BleedKind kind)
    {
        MrHeadModel head = Ball();

        Assert.Same(head, MrLesions.WithMassEffect(head, (0, 0, 0), new IntracranialBleed(kind, BleedSide.Left, 3.0)));
    }
}
