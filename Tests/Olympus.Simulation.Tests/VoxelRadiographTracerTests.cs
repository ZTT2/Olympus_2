using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

public class VoxelRadiographTracerTests
{
    // A 40 mm cube of 2 mm voxels with a 20 mm water cube (label 1) in the middle and a 4 mm bone slab (label 2) on its top.
    private static VoxelGrid Grid(float[]? density = null)
    {
        var g = new VoxelGridGeometry(new Vec3(-19, -19, -19), new Vec3(2, 2, 2), 20, 20, 20);
        var labels = new ushort[g.VoxelCount];
        for (int k = 0; k < 20; k++)
            for (int j = 0; j < 20; j++)
                for (int i = 0; i < 20; i++)
                {
                    bool inWater = i is >= 5 and < 15 && j is >= 5 and < 15 && k is >= 5 and < 15;
                    bool inBone = i is >= 5 and < 15 && j is >= 5 and < 15 && k is 15 or 16;
                    labels[g.Index(i, j, k)] = (ushort)(inWater ? 1 : inBone ? 2 : 0);
                }
        RasterLabel[] table = [new(0, "world", "air", 1.0, null), new(1, "water", "water", 1.0, null), new(2, "bone", "bone-cortical", 1.0, null)];
        return VoxelGrid.FromLabels(g, table, labels, density);
    }

    private static (double Covered, double[] Length, double[] Weighted) Trace(VoxelRadiographTracer tracer, Vec3 from, Vec3 to)
    {
        var length = new double[tracer.MaterialKeys.Count];
        var weighted = new double[tracer.MaterialKeys.Count];
        long steps = 0;
        double covered = tracer.Trace(from, to, length, weighted, ref steps);
        return (covered, length, weighted);
    }

    [Fact]
    public void A_ray_through_the_middle_crosses_20_mm_of_water()
    {
        var tracer = new VoxelRadiographTracer(Grid());
        Assert.Equal(["water", "bone-cortical"], tracer.MaterialKeys);
        Assert.Equal("air", tracer.WorldMaterialKey);
        var (covered, length, weighted) = Trace(tracer, new Vec3(0.5, -500, 0.5), new Vec3(0.5, 500, 0.5));
        Assert.Equal(20, covered, 9);
        Assert.Equal(20, length[0], 9);
        Assert.Equal(0, length[1], 9);
        Assert.Equal(20, weighted[0], 9);
    }

    [Fact]
    public void A_diagonal_ray_gets_the_exact_chord_and_a_ray_through_the_slab_gets_bone()
    {
        var tracer = new VoxelRadiographTracer(Grid());
        // Along (1,1,0) through the water centre: the chord across a 20 mm square is 20·√2.
        var (covered, length, _) = Trace(tracer, new Vec3(-300, -300, 0.5), new Vec3(300, 300, 0.5));
        Assert.Equal(20 * Math.Sqrt(2), covered, 9);
        Assert.Equal(20 * Math.Sqrt(2), length[0], 9);
        // Vertical ray: 20 mm water then 4 mm bone.
        var (c2, l2, _) = Trace(tracer, new Vec3(0.5, 0.5, -300), new Vec3(0.5, 0.5, 300));
        Assert.Equal(24, c2, 9);
        Assert.Equal(20, l2[0], 9);
        Assert.Equal(4, l2[1], 9);
        // A ray that misses the grid.
        Assert.Equal(0, Trace(tracer, new Vec3(-300, 100, 0), new Vec3(300, 100, 0)).Covered);
    }

    [Fact]
    public void A_density_volume_weights_the_chord_per_voxel()
    {
        var density = Enumerable.Repeat(1.5f, 20 * 20 * 20).ToArray();
        var tracer = new VoxelRadiographTracer(Grid(density));
        var (_, length, weighted) = Trace(tracer, new Vec3(0.5, -500, 0.5), new Vec3(0.5, 500, 0.5));
        Assert.Equal(20, length[0], 9);
        Assert.Equal(30, weighted[0], 9);
    }

    [Fact]
    public void Resampling_and_clearing_labels()
    {
        VoxelGrid grid = Grid();
        VoxelGrid fine = grid.Resampled(new VoxelGridGeometry(new Vec3(-19.5, -19.5, -19.5), new Vec3(1, 1, 1), 40, 40, 40));
        Assert.Equal(20 * 20 * 20 * 1.0, fine.LabelVolumeMm3(1), 6);
        VoxelGrid noBone = grid.WithLabelsCleared(new HashSet<ushort> { 2 });
        Assert.Equal(0, noBone.LabelVolumeMm3(2));
        Assert.Equal(grid.LabelVolumeMm3(1), noBone.LabelVolumeMm3(1));
        Assert.Throws<ArgumentException>(() => VoxelGrid.FromLabels(grid.Geometry, grid.LabelTable, new ushort[10]));
    }
}
