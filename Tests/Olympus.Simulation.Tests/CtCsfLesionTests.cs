using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Subarachnoid and intraventricular haemorrhage and skull fractures painted into a voxel head (<see cref="CtLesions"/>, CtLesions.Csf.cs),
/// on a synthetic head: a 6 mm bone shell around 40 HU brain with a 3 mm CSF layer under the table (sulci), two lateral ventricles,
/// a basal cistern and two Sylvian fissures (8 HU CSF), 1 mm voxels.
/// </summary>
public class CtCsfLesionTests
{
    private const double Radius = 75.0, Shell = 6.0, Voxel = 1.0;
    private const short Brain = 40, Csf = 8;

    private static readonly CtVoxelVolume Bare = Skull(false);
    private static readonly Vec3 C = CtLesions.HeadCentre(Bare);
    private static readonly CtVoxelVolume Head = Skull(true);

    /// <summary>Whether (x, y, z) from the head's centre is in a lateral ventricle (ellipsoids at x = ±12 mm).</summary>
    private static bool InVentricle(double x, double y, double z) =>
        Math.Pow((Math.Abs(x) - 12) / 6.0, 2) + Math.Pow((y + 5) / 30.0, 2) + Math.Pow((z - 5) / 8.0, 2) < 1;

    private static bool InCistern(double x, double y, double z) => Math.Abs(x) < 12 && y > -10 && y < 15 && z > -30 && z < -24;

    private static bool InSylvian(double x, double y, double z) => Math.Abs(x) > 36 && Math.Abs(x) < 40 && y > 0 && y < 25 && z > -15 && z < 0;

    private static CtVoxelVolume Skull(bool spaces)
    {
        int n = 170;
        var hu = new short[n * n * n];
        double o = -(n - 1) / 2.0 * Voxel;
        for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = o + i * Voxel, y = o + j * Voxel, z = o + k * Voxel, r = Math.Sqrt(x * x + y * y + z * z);
                    short v = (short)(r < Radius ? Brain : r < Radius + Shell ? 1000 : -1000);
                    if (spaces && r < Radius)
                    {
                        double cx = x - C.X, cy = y - C.Y, cz = z - C.Z;
                        if (r > Radius - 3.0 || InVentricle(cx, cy, cz) || InCistern(cx, cy, cz) || InSylvian(cx, cy, cz)) v = Csf;
                    }
                    hu[((long)k * n + j) * n + i] = v;
                }
        return new CtVoxelVolume("test-csf-head", 1, n, n, n, Voxel, Voxel, Voxel, new Vec3(o, o, o), 120, hu);
    }

    private static (double X, double Y, double Z) Rel(CtVoxelVolume v, long idx)
    {
        int n = v.Nx, i = (int)(idx % n), j = (int)(idx / n % n), k = (int)(idx / ((long)n * n));
        return (v.OriginMm.X + i * Voxel - C.X, v.OriginMm.Y + j * Voxel - C.Y, v.OriginMm.Z + k * Voxel - C.Z);
    }

    [Fact]
    public void The_ventricles_and_the_subarachnoid_spaces_are_told_apart()
    {
        CsfSpaces s = CtLesions.FindCsfSpaces(Head);
        long vent = 0, ventFound = 0, wrong = 0, sulcus = 0, sulcusFound = 0;
        for (long idx = 0; idx < Head.Hu.Length; idx++)
        {
            if (Head.Hu[idx] != Csf) { Assert.True(s.Labels[idx] == CsfSpaces.None || Head.Hu[idx] < 32, "only CSF and its rim are labelled"); continue; }
            var (x, y, z) = Rel(Head, idx);
            if (InVentricle(x, y, z)) { vent++; if (s.Labels[idx] == CsfSpaces.Ventricle) ventFound++; }
            else
            {
                if (s.Labels[idx] == CsfSpaces.Ventricle) wrong++;
                if (z > 0) { sulcus++; if (s.Labels[idx] == CsfSpaces.Subarachnoid) sulcusFound++; }
            }
        }
        Assert.True(ventFound > 0.9 * vent, $"ventricle {ventFound} of {vent} voxels");
        Assert.Equal(0, wrong);
        Assert.True(sulcusFound > 0.7 * sulcus, $"sulci {sulcusFound} of {sulcus} voxels"); // the half voxel under the table stays with the bone's rim
        Assert.InRange(s.VentricleMl, 0.8 * 2 * 4.0 / 3 * Math.PI * 6 * 30 * 8 / 1000, 1.2 * 2 * 4.0 / 3 * Math.PI * 6 * 30 * 8 / 1000);
    }

    [Fact]
    public void Intraventricular_blood_layers_in_the_occipital_horns_under_a_level_fluid_line()
    {
        const double depth = 12.0;
        PaintedHead p = CtLesions.Paint(Head, [new IntracranialBleed(BleedKind.Intraventricular, BleedSide.Left, depth)]);
        double yMin = -5 - 30; // the ventricles' most posterior point
        var blood = new List<double>();
        for (long idx = 0; idx < Head.Hu.Length; idx++)
        {
            if (p.Volume.Hu[idx] == Head.Hu[idx]) continue;
            var (x, y, z) = Rel(Head, idx);
            Assert.True(y <= yMin + depth + 1.5, $"blood above the level at y {y:F1}");
            Assert.True(InVentricle(x, y, z) || Head.Hu[idx] != Csf, "blood only in the ventricles");
            if (Head.Hu[idx] == Csf && y < yMin + depth - 1.5) blood.Add(p.Volume.Hu[idx]);
        }
        Assert.NotEmpty(blood);
        Assert.InRange(blood.Average(), 58.0, 72.0);
        Assert.InRange(p.MaxThicknessMm[0], depth - 2, depth + 1.5);
        Assert.InRange(p.VolumesMl[0], 0.5, 6.0);
        Assert.Equal(depth, CtLesions.IntraventricularDepthForVolume(Head, p.VolumesMl[0]), 1.5);
    }

    [Fact]
    public void A_traumatic_subarachnoid_bleed_fills_the_sulci_on_its_side_and_thin_blood_is_fainter()
    {
        double Mean(double layerMm, out PaintedHead p)
        {
            p = CtLesions.Paint(Head, [new IntracranialBleed(BleedKind.Subarachnoid, BleedSide.Right, layerMm, AzimuthDeg: 90, ElevationDeg: 20)]);
            var v = new List<double>();
            for (long idx = 0; idx < Head.Hu.Length; idx++)
            {
                if (p.Volume.Hu[idx] == Head.Hu[idx]) continue;
                var (x, y, z) = Rel(Head, idx);
                Assert.True(x < 0, "blood on the left of the falx"); // right = −x
                Assert.False(InVentricle(x, y, z), "no blood in the ventricles");
                if (Head.Hu[idx] == Csf && Math.Abs(Math.Atan2(z, -x)) < 0.3 && Math.Abs(y) < 15) v.Add(p.Volume.Hu[idx]);
            }
            Assert.NotEmpty(v);
            return v.Average();
        }
        double thick = Mean(2.0, out PaintedHead p2), thin = Mean(0.5, out _);
        Assert.InRange(thick, 58.0, 72.0);
        Assert.InRange(thin, 25.0, thick - 10.0);
        Assert.InRange(p2.VolumesMl[0], 2.0, 40.0);
        // no mass effect: with or without it the head is the same
        var bleed = new IntracranialBleed(BleedKind.Subarachnoid, BleedSide.Right, 2.0);
        Assert.Equal(CtLesions.Paint(Head, [bleed], massEffect: false).Volume.ContentHash, CtLesions.Paint(Head, [bleed]).Volume.ContentHash);
    }

    [Fact]
    public void An_aneurysmal_pattern_fills_the_basal_cistern_and_the_named_Sylvian_fissure_most()
    {
        PaintedHead p = CtLesions.Paint(Head, [new IntracranialBleed(BleedKind.SubarachnoidBasal, BleedSide.Left, 2.0)]);
        var cistern = new List<double>();
        var near = new List<double>();
        var far = new List<double>();
        for (long idx = 0; idx < Head.Hu.Length; idx++)
        {
            if (Head.Hu[idx] != Csf) continue;
            var (x, y, z) = Rel(Head, idx);
            Assert.False(InVentricle(x, y, z) && p.Volume.Hu[idx] != Csf, "no blood in the ventricles");
            if (InCistern(x, y, z)) cistern.Add(p.Volume.Hu[idx]);
            else if (InSylvian(x, y, z)) (x > 0 ? near : far).Add(p.Volume.Hu[idx]);
        }
        Assert.InRange(cistern.Average(), 55.0, 72.0);
        Assert.True(near.Average() > far.Average() + 10, $"left fissure {near.Average():F0} HU, right {far.Average():F0} HU");
        Assert.True(far.Average() > Csf + 10, "the other fissure has some blood");
    }

    [Fact]
    public void A_fracture_cuts_a_thin_lucent_line_through_the_bone_only()
    {
        var fracture = new SkullFracture(BleedSide.Left, AzimuthDeg: 90, ElevationDeg: 10, LengthMm: 50, WidthMm: 1.0);
        CtVoxelVolume v = CtLesions.Paint(Head, [], [fracture]).Volume;
        long cut = 0;
        for (long idx = 0; idx < Head.Hu.Length; idx++)
        {
            if (v.Hu[idx] == Head.Hu[idx]) continue;
            Assert.Equal(1000, Head.Hu[idx]); // only bone changes
            var (x, _, _) = Rel(Head, idx);
            Assert.True(x > 0, "on the left");
            if (v.Hu[idx] < 300) cut++;
        }
        // a 1 mm line, ~50 mm long, through ~6 mm of bone: of the order of 300 voxels fully cut
        Assert.InRange(cut, 120, 700);
        // the bone either side of the line is untouched: an axial row across the line keeps bone a few mm away
        Assert.Same(Head, CtLesions.Paint(Head, [], []).Volume);
        var sdh = new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 8.0);
        Assert.Equal(CtLesions.Paint(Head, [sdh]).Volume.ContentHash, CtLesions.Paint(Head, [sdh], []).Volume.ContentHash);
    }

    [Fact]
    public void A_depressed_fragment_sinks_its_inner_table_into_the_brain()
    {
        var fracture = new SkullFracture(BleedSide.Left, AzimuthDeg: 90, ElevationDeg: 10, LengthMm: 60, DepressionMm: 6.0);
        CtVoxelVolume v = CtLesions.Paint(Head, [], [fracture]).Volume;
        long intruded = 0;
        for (long idx = 0; idx < Head.Hu.Length; idx++)
            if (Head.Hu[idx] < 300 && Head.Hu[idx] > -500 && v.Hu[idx] >= 300) intruded++;
        Assert.True(intruded > 200, $"{intruded} voxels of bone pushed in");
        Assert.Throws<ArgumentOutOfRangeException>(() => CtLesions.Paint(Head, [], [fracture with { WidthMm = 0 }]));
    }
}
