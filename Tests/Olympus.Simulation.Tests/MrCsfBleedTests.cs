using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Subarachnoid and intraventricular blood on an MR head (D206): CT's blood in the CSF spaces (found on the head's stand-in CT), as
/// bloody CSF: CSF and hyperacute blood in fast exchange. Ball head: grey matter, a CSF layer under the skull (the convexity's sulci)
/// and two lateral ventricles.
/// </summary>
public class MrCsfBleedTests(ITestOutputHelper output)
{
    private const int N = 100;
    private const double Spacing = 2.0;
    private static readonly string[] Keys = ["brain-grey", "csf", "bone-cortical", "adipose"];
    private static readonly double O = -(N - 1) * Spacing / 2;

    /// <summary>Grey matter to 74 mm, CSF 74-80 mm, skull 80-86 mm, fat to 90 mm; ventricles: ellipsoids at x = ±14 mm (6 × 28 × 10 mm).</summary>
    private static MrHeadModel Ball()
    {
        var maps = Keys.Select(_ => new byte[N * N * N]).ToArray();
        for (int z = 0; z < N; z++)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double px = O + x * Spacing, py = O + y * Spacing, pz = O + z * Spacing, r = Math.Sqrt(px * px + py * py + pz * pz);
                    bool ventricle = Math.Pow((Math.Abs(px) - 14) / 6, 2) + Math.Pow(py / 28, 2) + Math.Pow((pz - 8) / 10, 2) < 1;
                    int key = r switch { < 74 => ventricle ? 1 : 0, < 80 => 1, < 86 => 2, < 90 => 3, _ => -1 };
                    if (key >= 0) maps[key][(z * N + y) * N + x] = 255;
                }
        return new MrHeadModel(N, N, N, Spacing, (O, O, O), Keys, maps);
    }

    private static (double Left, double Right, double Ventricles, double Shell) Where(MrHeadModel m)
    {
        int b = m.TissueKeys.ToList().IndexOf(MrLesions.BloodyCsf);
        double left = 0, right = 0, ventricles = 0, shell = 0;
        ReadOnlySpan<byte> f = m.Fractions(b);
        for (int i = 0; i < f.Length; i++)
        {
            if (f[i] == 0) continue;
            int x = i % N, y = i / N % N, z = i / (N * N);
            double px = O + x * Spacing, py = O + y * Spacing, pz = O + z * Spacing, r = Math.Sqrt(px * px + py * py + pz * pz);
            if (px > 0) left += f[i]; else right += f[i];
            if (r < 60) ventricles += f[i]; else shell += f[i];
        }
        return (left, right, ventricles, shell);
    }

    [Fact]
    public void A_traumatic_subarachnoid_bleed_fills_the_sulci_under_its_side_of_the_vault()
    {
        var bleed = new IntracranialBleed(BleedKind.Subarachnoid, BleedSide.Left, 1.0, AzimuthDeg: 90, ElevationDeg: 20);

        var (painted, ml) = MrLesions.WithCsfBleed(Ball(), (0, 0, 0), bleed);

        var w = Where(painted);
        output.WriteLine($"SAH: {ml:F1} mL; left {w.Left:F0}, right {w.Right:F0}, ventricles {w.Ventricles:F0}, sulci {w.Shell:F0}");
        Assert.True(ml > 0.5, $"{ml:F2} mL");
        Assert.Equal(0, w.Right);       // its side only
        Assert.Equal(0, w.Ventricles);  // the sulci, not the ventricles
    }

    [Fact]
    public void An_intraventricular_bleed_layers_in_the_back_of_the_ventricles()
    {
        MrHeadModel head = Ball();
        var bleed = new IntracranialBleed(BleedKind.Intraventricular, BleedSide.Left, 15.0);

        var (painted, ml) = MrLesions.WithCsfBleed(head, (0, 0, 0), bleed);

        var w = Where(painted);
        int b = painted.TissueKeys.ToList().IndexOf(MrLesions.BloodyCsf);
        // the ventricles run y −28 … +28 mm; LPS +y is posterior, so supine the blood lies at the +y end, up to 15 mm from it
        double front = 0, back = 0;
        for (int y = 0; y < N; y++)
        {
            double py = O + y * Spacing, s = 0;
            for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) s += painted.Fractions(b)[(z * N + y) * N + x];
            if (py < 0) front += s; else back += s;
            if (py < 28 - 15 - 3 * Spacing) Assert.True(s == 0, $"blood at y {py} mm, above the level");
        }
        output.WriteLine($"IVH: {ml:F2} mL; front {front:F0}, back {back:F0}, sulci {w.Shell:F0}");
        Assert.True(ml > 0.3, $"{ml:F2} mL");
        Assert.Equal(0, w.Shell);
        Assert.True(back > 0 && front == 0);
    }

    [Fact]
    public void Only_csf_gives_way_and_the_other_maps_stay_shared()
    {
        MrHeadModel head = Ball();

        var (painted, _) = MrLesions.WithCsfBleed(head, (0, 0, 0), new IntracranialBleed(BleedKind.Intraventricular, BleedSide.Left, 15.0));

        Assert.True(head.Fractions(0) == painted.Fractions(0)); // grey matter
        Assert.True(head.Fractions(2) == painted.Fractions(2)); // bone
        Assert.False(head.Fractions(1) == painted.Fractions(1)); // CSF gave way
        int b = painted.TissueKeys.ToList().IndexOf(MrLesions.BloodyCsf);
        for (int i = 0; i < N * N * N; i++)
            Assert.Equal(head.Fractions(1)[i], painted.Fractions(1)[i] + painted.Fractions(b)[i]);
    }

    [Fact]
    public void Bloody_csf_has_a_shorter_t1_the_more_blood_it_holds()
    {
        MrTissue csf = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("csf"), 1.5);
        double T1(IntracranialBleed b) => csf.With(MrLesions.BloodyCsfOverride(1.5, b)[MrLesions.BloodyCsf]).T1Ms;

        double thin = T1(new IntracranialBleed(BleedKind.Subarachnoid, BleedSide.Left, 0.5));   // diluted to 35 % blood
        double thick = T1(new IntracranialBleed(BleedKind.Subarachnoid, BleedSide.Left, 2.0));  // whole blood
        double ivh = T1(new IntracranialBleed(BleedKind.Intraventricular, BleedSide.Left, 10.0));
        double blood = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("blood-arterial"), 1.5).T1Ms;
        output.WriteLine($"T1 at 1.5 T: CSF {csf.T1Ms:F0}, thin SAH {thin:F0}, thick SAH {thick:F0}, IVH {ivh:F0}, blood {blood:F0} ms");

        Assert.True(thin < csf.T1Ms && thick < thin);
        Assert.Equal(blood, thick, 6);
        Assert.Equal(blood, ivh, 6);
    }

    [Fact]
    public void Other_kinds_leave_the_head_alone()
    {
        MrHeadModel head = Ball();

        Assert.Same(head, MrLesions.WithCsfBleed(head, (0, 0, 0), new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 10.0)).Model);
    }
}
