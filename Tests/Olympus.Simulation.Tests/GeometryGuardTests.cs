using Olympus.Simulation.Geometry;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>WP-50 A10-06 / A10-07: geometry helpers refuse input they cannot honour instead of returning a wrong transform or grid.</summary>
public class GeometryGuardTests
{
    [Fact]
    public void FromAxisAngle_with_a_zero_axis_throws_instead_of_returning_a_scaled_identity()
    {
        Assert.Throws<ArgumentException>(() => Transform3.FromAxisAngle(Vec3.Zero, 0.9));
    }

    [Fact]
    public void FromAxisAngle_with_a_real_axis_is_still_a_rotation()
    {
        Vec3 p = Transform3.FromAxisAngle(new Vec3(0, 0, 1), Math.PI / 2).TransformPoint(new Vec3(1, 0, 0));
        Assert.Equal(0.0, p.X, 12);
        Assert.Equal(1.0, p.Y, 12);
    }

    [Fact]
    public void Covering_an_empty_box_throws()
    {
        Assert.Throws<ArgumentException>(() => VoxelGridGeometry.Covering(Box3.Empty, 1.0));
    }

    [Fact]
    public void Covering_a_non_finite_box_throws()
    {
        var box = new Box3(new Vec3(0, 0, 0), new Vec3(double.PositiveInfinity, 1, 1));
        Assert.Throws<ArgumentException>(() => VoxelGridGeometry.Covering(box, 1.0));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void Covering_with_a_spacing_that_is_not_positive_throws(double spacing)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => VoxelGridGeometry.Covering(new Box3(new Vec3(0, 0, 0), new Vec3(1, 1, 1)), spacing));
    }

    [Fact]
    public void Covering_a_box_that_needs_more_voxels_than_an_int_holds_throws_instead_of_one_voxel()
    {
        var box = new Box3(new Vec3(0, 0, 0), new Vec3(1e12, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => VoxelGridGeometry.Covering(box, 0.001));
    }

    [Fact]
    public void Covering_a_flat_box_still_gives_one_voxel_on_that_side()
    {
        VoxelGridGeometry g = VoxelGridGeometry.Covering(new Box3(new Vec3(0, 0, 5), new Vec3(10, 10, 5)), 1.0);
        Assert.Equal((10, 10, 1), (g.Nx, g.Ny, g.Nz));
    }
}
