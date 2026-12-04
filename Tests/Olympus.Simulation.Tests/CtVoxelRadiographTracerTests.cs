using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Radiography;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The radiograph tracer through a CT-number volume (a real patient's CT): each voxel's CT number becomes D218's transport tissues
/// (<c>VoxelTissueMap</c>), and the volume's phantom frame (+y anterior) is turned into the radiograph's LPS frame (+y posterior).
/// </summary>
public class CtVoxelRadiographTracerTests
{
    // 60 mm of 2 mm voxels, air but for a 20 mm block of `hu` whose phantom-frame centre is (0, 20, 0): 20 mm anterior.
    private static CtVoxelVolume Volume(short hu, out int labelVoxel)
    {
        const int n = 30;
        var values = new short[n * n * n];
        Array.Fill(values, CtVoxelVolume.AirHu);
        labelVoxel = -1;
        for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    if (i is >= 10 and < 20 && j is >= 20 and < 30 && k is >= 10 and < 20)
                        values[i + n * (j + n * k)] = hu;
        return new CtVoxelVolume("test", 1, n, n, n, 2, 2, 2, new Vec3(-29, -29, -29), 120, values);
    }

    private static (double Covered, double[] Length, double[] Weighted) Trace(CtVoxelRadiographTracer tracer, Vec3 from, Vec3 to)
    {
        var length = new double[tracer.MaterialKeys.Count];
        var weighted = new double[tracer.MaterialKeys.Count];
        long steps = 0;
        double covered = tracer.Trace(from, to, length, weighted, ref steps);
        return (covered, length, weighted);
    }

    [Fact]
    public void The_materials_are_the_transport_tissues_in_air()
    {
        var tracer = new CtVoxelRadiographTracer(Volume(40, out _));
        Assert.Equal(["icru44-lung", "icru44-adipose", "icru44-soft-tissue", "icru44-blood", "icru44-cortical-bone"], tracer.MaterialKeys);
        Assert.Equal("air-dry", tracer.WorldMaterialKey);
    }

    [Fact]
    public void Soft_tissue_at_its_own_ct_number_weighs_its_chord_and_the_block_lies_anterior()
    {
        var tracer = new CtVoxelRadiographTracer(Volume(40, out _));
        // The block is 20 mm anterior in the phantom frame, so at y = −30 … −10 in LPS: a ray along x at y = −20 crosses 20 mm of it.
        var (covered, length, weighted) = Trace(tracer, new Vec3(-500, -19.5, 0.5), new Vec3(500, -19.5, 0.5));
        Assert.Equal(20, covered, 9);
        Assert.Equal(20, length[2], 9);
        Assert.Equal(20, weighted[2], 6);
        // The same ray on the posterior side misses it.
        Assert.Equal(0, Trace(tracer, new Vec3(-500, 19.5, 0.5), new Vec3(500, 19.5, 0.5)).Covered);
    }

    [Fact]
    public void Cortical_bone_lung_and_fat_follow_the_tissue_map()
    {
        Vec3 a = new(-500, -19.5, 0.5), b = new(500, -19.5, 0.5);
        var bone = Trace(new CtVoxelRadiographTracer(Volume(1500, out _)), a, b);
        Assert.Equal(20, bone.Weighted[4], 6);                                  // cortical bone at 1500 HU, full density
        var lung = Trace(new CtVoxelRadiographTracer(Volume(-700, out _)), a, b);
        Assert.Equal(20 * 300.0 / 1040.0, lung.Weighted[0], 6);                 // lung at (HU + 1000)/1040 of its density
        var fat = Trace(new CtVoxelRadiographTracer(Volume(-100, out _)), a, b);
        Assert.Equal(20, fat.Weighted[1], 6);                                   // adipose at its own CT number
        var mid = Trace(new CtVoxelRadiographTracer(Volume(770, out _)), a, b);
        double f = (770 - 40) / (1500.0 - 40);                                  // soft/bone mixed by volume
        Assert.Equal(20 * (1 - f), mid.Weighted[2], 6);
        Assert.Equal(20 * f, mid.Weighted[4], 6);
    }

    [Fact]
    public void An_organ_label_keeps_an_enhanced_organ_soft()
    {
        CtVoxelVolume v = Volume(300, out _);
        // Labels on the same grid: the block is the liver.
        var ids = new byte[30 * 30 * 30];
        for (int k = 10; k < 20; k++)
            for (int j = 20; j < 30; j++)
                for (int i = 10; i < 20; i++)
                    ids[i + 30 * (j + 30 * k)] = 5;
        var labels = new BodyLabels(30, 30, 30, 2, 2, 2, ids, new Dictionary<int, string> { [5] = "liver" });
        var plain = Trace(new CtVoxelRadiographTracer(v), new Vec3(-500, -19.5, 0.5), new Vec3(500, -19.5, 0.5));
        var labelled = Trace(new CtVoxelRadiographTracer(v, labels), new Vec3(-500, -19.5, 0.5), new Vec3(500, -19.5, 0.5));
        Assert.True(plain.Weighted[4] > 0);                                     // unlabelled: 300 HU reads as a little bone
        Assert.Equal(0, labelled.Weighted[4], 9);                               // the liver stays soft tissue
        Assert.Equal(20 * 1.25 / 1.06, labelled.Weighted[2], 6);           // enhanced soft tissue, capped at 1.25 g/cm³
    }
}
