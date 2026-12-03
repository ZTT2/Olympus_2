using Olympus.Simulation.Geometry;
using Olympus.Simulation.Io;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

public class AnatomyVoxeliserTests
{
    [Fact]
    public void Sphere_volume_is_kept_by_the_partial_volume_fractions()
    {
        var phantom = new PhantomDefinition(1, "sphere", 1, "Sphere", "", [new PhantomModule("m", [new PhantomRegion("m/s", new SphereSpec(20), "water", 0)])]);
        CompiledPhantom compiled = CompiledPhantom.Compile(phantom, PhantomPlacement.Default);
        var g = VoxelGridGeometry.Covering(new Box3(new Vec3(-25, -25, -25), new Vec3(25, 25, 25)), 2.0);
        VoxelGrid grid = new AnatomyVoxeliser(compiled, g, subColumnsPerAxis: 4).Build(cancellationToken: TestContext.Current.CancellationToken);
        double exact = 4.0 / 3.0 * Math.PI * 20 * 20 * 20;
        Assert.Equal(exact, grid.LabelVolumeMm3(1), exact * 0.005);
        Assert.Equal(1, grid.Labels[g.Index(g.Nx / 2, g.Ny / 2, g.Nz / 2)]);
        Assert.Equal(0, grid.Labels[0]);
    }

    [Fact]
    public void Matches_the_point_rasteriser_on_overlapping_csg_regions()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CompiledPhantom compiled = CompiledPhantom.Compile(AnalyticProjectorGpuTests.CsgPhantom(), PhantomPlacement.Default);
        var g = VoxelGridGeometry.Covering(new Box3(new Vec3(-105, -105, -55), new Vec3(105, 105, 55)), 2.0);
        VoxelGrid scan = new AnatomyVoxeliser(compiled, g, subColumnsPerAxis: 4).Build(cancellationToken: ct);
        VoxelGrid points = new PhantomRasterizer(compiled, g).Build(0, ct);

        // Voxels that both methods call pure (one label) must carry the same label; boundary voxels may differ in their dominant label.
        var mixedScan = new HashSet<int>(scan.MixedVoxelIndices.ToArray());
        var mixedPoints = new HashSet<int>(points.MixedVoxelIndices.ToArray());
        int pure = 0, differ = 0;
        for (int v = 0; v < scan.Labels.Length; v++)
        {
            if (mixedScan.Contains(v) || mixedPoints.Contains(v)) continue;
            pure++;
            if (scan.Labels[v] != points.Labels[v]) differ++;
        }
        Assert.True(differ <= pure / 10000, $"pure voxels with different labels: {differ} of {pure}");
        for (ushort label = 1; label < compiled.Labels.Count; label++)
        {
            double a = scan.LabelVolumeMm3(label), b = points.LabelVolumeMm3(label);
            Assert.True(Math.Abs(a - b) <= 0.02 * b + 16, $"{compiled.Labels[label].RegionId}: scanline {a:F0} mm3, point rasteriser {b:F0} mm3");
        }
    }

    [Fact]
    public void A_voxel_grid_survives_the_stage_file_round_trip()
    {
        CompiledPhantom compiled = CompiledPhantom.Compile(AnalyticProjectorGpuTests.CsgPhantom(), PhantomPlacement.Default);
        var g = VoxelGridGeometry.Covering(new Box3(new Vec3(-105, -105, -55), new Vec3(105, 105, 55)), 3.0);
        VoxelGrid grid = new AnatomyVoxeliser(compiled, g).Build(cancellationToken: TestContext.Current.CancellationToken);
        using var ms = new MemoryStream();
        StageResultFormat.Write(ms, grid);
        Assert.True(ms.Length < grid.ToBytes().Length, $"stage file {ms.Length} bytes, raw grid {grid.ToBytes().Length} bytes");
        ms.Position = 0;
        VoxelGrid back = Assert.IsType<VoxelGrid>(StageResultFormat.Read(ms));
        Assert.Equal(grid.ToBytes(), back.ToBytes());
        Assert.True(StageResultFormat.Supports(grid));
    }
}
