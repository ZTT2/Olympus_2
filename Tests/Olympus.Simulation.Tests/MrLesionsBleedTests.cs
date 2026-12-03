using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The brain bleed on an MR head (stand-in values): CT's bleed (kind, side, thickness) painted under the inner table on its side of the
/// falx, with a deoxygenated rim against the brain, on a ball head whose skull's inner table is 80 mm from the centre.
/// </summary>
public class MrLesionsBleedTests
{
    private const int N = 100;
    private const double Spacing = 2.0, TableMm = 80.0;
    private static readonly string[] Keys = ["brain-grey", "csf", "bone-cortical", "adipose"];

    /// <summary>Brain to 78 mm, CSF to 80 mm, skull 80-86 mm, scalp fat 86-90 mm; centred on the origin.</summary>
    private static MrHeadModel Ball()
    {
        var maps = Keys.Select(_ => new byte[N * N * N]).ToArray();
        double o = -(N - 1) * Spacing / 2;
        for (int z = 0; z < N; z++)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double r = Math.Sqrt(Math.Pow(o + x * Spacing, 2) + Math.Pow(o + y * Spacing, 2) + Math.Pow(o + z * Spacing, 2));
                    int key = r switch { < 78 => 0, < TableMm => 1, < 86 => 2, < 90 => 3, _ => -1 };
                    if (key >= 0) maps[key][(z * N + y) * N + x] = 255;
                }
        return new MrHeadModel(N, N, N, Spacing, (o, o, o), Keys, maps);
    }

    private static double Blood(MrHeadModel m, double x, double y, double z)
    {
        var keys = m.TissueKeys.ToList();
        return m.FractionAt(keys.IndexOf(MrLesions.ClotCore), x, y, z) + m.FractionAt(keys.IndexOf(MrLesions.ClotRim), x, y, z);
    }

    /// <summary>Blood thickness along the ray from the centre in direction (dx, dy, dz), mm.</summary>
    private static double Thickness(MrHeadModel m, double dx, double dy, double dz)
    {
        double sum = 0;
        for (double r = 40; r < 95; r += 0.25) sum += Blood(m, r * dx, r * dy, r * dz) * 0.25;
        return sum;
    }

    [Theory]
    [InlineData(BleedKind.AcuteSubdural, BleedSide.Left)]
    [InlineData(BleedKind.Epidural, BleedSide.Right)]
    public void The_bleed_lies_under_the_table_on_its_side_as_thick_as_on_CT(BleedKind kind, BleedSide side)
    {
        MrHeadModel head = Ball();
        var bleed = new IntracranialBleed(kind, side, 12.0, AzimuthDeg: 90, ElevationDeg: 15);

        var (painted, ml) = MrLesions.WithBleed(head, (0, 0, 0), bleed);

        double sx = side == BleedSide.Left ? 1 : -1, el = 15 * Math.PI / 180;
        var centre = (X: sx * Math.Cos(el), Y: 0.0, Z: Math.Sin(el)); // azimuth 90: straight lateral
        Assert.InRange(Thickness(painted, centre.X, centre.Y, centre.Z), 11.0, 13.0);
        Assert.True(Thickness(painted, -centre.X, centre.Y, centre.Z) < 0.01, "blood across the falx");
        Assert.True(Blood(painted, sx * (TableMm - 4) * Math.Cos(el), 0, (TableMm - 4) * Math.Sin(el)) > 0.9, "no blood just under the table");
        Assert.True(Blood(painted, sx * (TableMm + 3) * Math.Cos(el), 0, (TableMm + 3) * Math.Sin(el)) < 0.01, "blood in the bone");
        Assert.True(ml > 0);
        // the rim is the blood's inner surface, against the brain
        var keys = painted.TissueKeys.ToList();
        double innerR = TableMm - 12 + 0.6, outerR = TableMm - 3;
        Assert.True(painted.FractionAt(keys.IndexOf(MrLesions.ClotRim), sx * innerR * Math.Cos(el), 0, innerR * Math.Sin(el)) > 0.2); // 2 mm voxels against a 1.5 mm rim
        Assert.True(painted.FractionAt(keys.IndexOf(MrLesions.ClotCore), sx * outerR * Math.Cos(el), 0, outerR * Math.Sin(el)) > 0.8);
    }

    [Fact]
    public void A_subdural_spreads_wider_than_an_epidural()
    {
        MrHeadModel head = Ball();
        double Spread(BleedKind kind)
        {
            var (painted, _) = MrLesions.WithBleed(head, (0, 0, 0), new IntracranialBleed(kind, BleedSide.Left, 10.0, 90, 15));
            double a = 50 * Math.PI / 180, el = 15 * Math.PI / 180; // 40° from the centre, towards anterior
            return Thickness(painted, Math.Sin(a) * Math.Cos(el), -Math.Cos(a) * Math.Cos(el), Math.Sin(el));
        }
        Assert.True(Spread(BleedKind.AcuteSubdural) > 6.0); // subdural extent 70°: 10·√(1 − (40/70)⁴) ≈ 9.4 mm
        Assert.True(Spread(BleedKind.Epidural) < 0.5);       // epidural extent 27°: none at 40°
    }

    [Fact]
    public void An_epidural_has_cts_lens_shape()
    {
        var (painted, _) = MrLesions.WithBleed(Ball(), (0, 0, 0), new IntracranialBleed(BleedKind.Epidural, BleedSide.Left, 14.0, 90, 15));

        double off = 15.0, a = (90 - off) * Math.PI / 180, el = 15 * Math.PI / 180; // 15° in front of the centre, same elevation
        double expected = CtLesions.EpiduralLensMm(14.0, off * Math.PI / 180, TableMm);
        Assert.InRange(Thickness(painted, Math.Sin(a) * Math.Cos(el), -Math.Cos(a) * Math.Cos(el), Math.Sin(el)), expected - 1.5, expected + 1.5);
    }

    [Fact]
    public void An_intraparenchymal_bleed_is_cts_clot_inside_the_brain_on_its_side()
    {
        var bleed = IntracranialBleed.Intraparenchymal(BleedSide.Right, 30.0); // lobar: azimuth 40, elevation 20, 27 mm deep

        var (painted, ml) = MrLesions.WithBleed(Ball(), (0, 0, 0), bleed);

        Assert.InRange(ml, 27.0, 33.0);
        double d = TableMm - 27, az = 40 * Math.PI / 180, el = 20 * Math.PI / 180;
        var c = (X: -d * Math.Sin(az) * Math.Cos(el), Y: -d * Math.Cos(az) * Math.Cos(el), Z: d * Math.Sin(el)); // right, anterior (LPS)
        Assert.True(Blood(painted, c.X, c.Y, c.Z) > 0.95, "no blood at the clot's centre");
        Assert.True(Blood(painted, -c.X, c.Y, c.Z) < 0.01, "blood on the other side");
        var keys = painted.TissueKeys.ToList();
        Assert.True(painted.FractionAt(keys.IndexOf(MrLesions.ClotCore), c.X, c.Y, c.Z) > 0.95); // the core is oxygenated
        Assert.True(painted.Fractions(keys.IndexOf("csf")).SequenceEqual(Ball().Fractions(keys.IndexOf("csf"))), "the CSF under the table was reached");
        // the rim is the clot's outer shell
        double radius = 0.5 * CtLesions.EquivalentDiameterMm(30.0);
        ReadOnlySpan<byte> rim = painted.Fractions(keys.IndexOf(MrLesions.ClotRim));
        double o = -(N - 1) * Spacing / 2, nearest = double.MaxValue;
        int rimVoxels = 0;
        for (int i = 0; i < rim.Length; i++)
        {
            if (rim[i] == 0) continue;
            rimVoxels++;
            int x = i % N, y = i / N % N, z = i / (N * N);
            double r = Math.Sqrt(Math.Pow(o + x * Spacing - c.X, 2) + Math.Pow(o + y * Spacing - c.Y, 2) + Math.Pow(o + z * Spacing - c.Z, 2));
            nearest = Math.Min(nearest, r);
        }
        Assert.True(rimVoxels > 100, "no rim");
        Assert.True(nearest > radius * 0.85 - Spacing, $"rim {nearest:0.0} mm from the centre of a {radius:0.0} mm clot");
    }

    [Fact]
    public void The_head_model_is_not_changed_and_maps_the_blood_misses_stay_shared()
    {
        MrHeadModel head = Ball();
        var (painted, _) = MrLesions.WithBleed(head, (0, 0, 0), new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 12.0, 90, 15));

        Assert.Equal(Keys, head.TissueKeys);
        Assert.True(head.Fractions(2) == painted.Fractions(2));        // bone is never written
        Assert.True(head.Fractions(3) == painted.Fractions(3));        // scalp fat is outside the table
        Assert.False(head.Fractions(0) == painted.Fractions(0));       // grey matter was replaced under the blood
        Assert.Equal(255, head.Fractions(0)[(int)head.Index(N / 2 + 35, N / 2, N / 2 + 4)]);
    }

    [Fact]
    public void Kinds_the_painter_does_not_draw_leave_the_model_as_it_is()
    {
        MrHeadModel head = Ball();
        var (same, ml) = MrLesions.WithBleed(head, (0, 0, 0), new IntracranialBleed((BleedKind)99, BleedSide.Left, 12.0));

        Assert.Same(head, same);
        Assert.Equal(0, ml);
    }

    [Fact]
    public void The_clot_takes_silveras_adc_and_its_rim_is_t2_dark_deoxygenated_blood()
    {
        IReadOnlyDictionary<string, TissueOverride> o = MrLesions.HyperacuteClot(1.5);

        Assert.Equal("blood-arterial", o[MrLesions.ClotCore].TissueKey);
        Assert.Equal(0.000695, o[MrLesions.ClotCore].AdcMm2PerS!.Value, 9);
        Assert.Null(o[MrLesions.ClotCore].T2Ms);
        Assert.Equal("blood-venous", o[MrLesions.ClotRim].TissueKey);
        Assert.Equal(62.4, o[MrLesions.ClotRim].T2Ms!.Value, 9);
        Assert.Equal(62.4, o[MrLesions.ClotRim].T2StarMs!.Value, 9);
    }
}
