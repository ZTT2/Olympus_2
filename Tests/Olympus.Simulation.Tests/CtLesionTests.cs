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
