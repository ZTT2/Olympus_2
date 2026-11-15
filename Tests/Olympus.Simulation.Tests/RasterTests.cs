using System.Diagnostics;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>Step 2.9: rasterising a synthetic phantom to a voxel grid with boundary fractions.</summary>
public class RasterTests
{
    private static PhantomDefinition Single(SolidSpec solid, double? densityScale = null) =>
        new(1, "raster-test", 1, "Raster test", "", [new PhantomModule("m", [new PhantomRegion("m/object", solid, "water", 0) { DensityScale = densityScale }])]);

    private static VoxelGrid Rasterise(PhantomDefinition phantom, PhantomPlacement placement, double spacingMm, double halfWidthMm,
        int threads = 0, RasterOptions? options = null)
    {
        var grid = VoxelGridGeometry.Covering(new Box3(new Vec3(-halfWidthMm, -halfWidthMm, -halfWidthMm), new Vec3(halfWidthMm, halfWidthMm, halfWidthMm)), spacingMm);
        return new PhantomRasterizer(CompiledPhantom.Compile(phantom, placement), grid, options).Build(threads, TestContext.Current.CancellationToken);
    }

    private static readonly PhantomPlacement Offset = new(0.31, -0.17, 0.123, 17.0, PatientOrientation.HeadFirst);

    [Theory]
    [InlineData(2.0)]
    [InlineData(1.0)]
    [InlineData(0.5)]
    public void Sphere_volume_is_within_half_a_percent(double spacingMm)
    {
        const double r = 20.0;
        VoxelGrid g = Rasterise(Single(new SphereSpec(r)), Offset, spacingMm, 24.0);
        double exact = 4.0 / 3.0 * Math.PI * r * r * r;
        Assert.InRange(g.LabelVolumeMm3(1) / exact, 0.995, 1.005);
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(1.0)]
    [InlineData(0.5)]
    public void Rotated_ellipsoid_volume_is_within_half_a_percent(double spacingMm)
    {
        var solid = new EllipsoidSpec(new Vec3(25, 15, 10)) { Transform = new TransformSpec(new Vec3(1.1, -0.7, 0.4), new Vec3(1, 1, 0.3), 33.0) };
        VoxelGrid g = Rasterise(Single(solid), Offset, spacingMm, 30.0);
        double exact = 4.0 / 3.0 * Math.PI * 25 * 15 * 10;
        Assert.InRange(g.LabelVolumeMm3(1) / exact, 0.995, 1.005);
        // The world label takes the rest of the grid.
        double total = g.Geometry.VoxelCount * g.Geometry.VoxelVolumeMm3;
        Assert.Equal(total, g.LabelVolumeMm3(0) + g.LabelVolumeMm3(1), total * 1e-6);
    }

    [Fact]
    public void Mixed_voxels_keep_at_most_four_pairs_that_sum_to_one()
    {
        // Seven 0.25 mm slabs inside one 2 mm voxel column: up to 8 labels meet in a voxel; only 4 are kept.
        var regions = Enumerable.Range(0, 7).Select(n => new PhantomRegion($"m/slab-{n}",
            new BoxSpec(new Vec3(0.25, 10, 10)) { Transform = TransformSpec.At(-0.75 + n * 0.25, 0, 0) }, "water", 0) { MinFeatureMm = 0.25 }).ToList();
        var phantom = new PhantomDefinition(1, "slabs", 1, "Slabs", "", [new PhantomModule("m", regions)]);
        VoxelGrid g = Rasterise(phantom, PhantomPlacement.Default, 2.0, 8.0);
        Assert.True(g.MixedVoxels.Length > 0);
        bool sawFour = false;
        foreach (MixedVoxel m in g.MixedVoxels)
        {
            Assert.InRange(m.Count, 2, MixedVoxel.MaxLabels);
            double sum = 0;
            for (int i = 0; i < m.Count; i++) sum += m.Fraction(i);
            Assert.Equal(1.0, sum, 1e-6);
            sawFour |= m.Count == MixedVoxel.MaxLabels;
        }
        Assert.True(sawFour);
        for (int n = 1; n < g.MixedVoxelIndices.Length; n++) Assert.True(g.MixedVoxelIndices[n] > g.MixedVoxelIndices[n - 1]);
    }

    [Fact]
    public void Output_is_identical_across_runs_and_thread_counts()
    {
        PhantomDefinition acr = Phantoms.BuiltIns.AcrCt464.Build();
        var grid = new VoxelGridGeometry(new Vec3(-105, -105, -3), new Vec3(2, 2, 2), 106, 106, 12); // module 1 around z = 0
        var options = new RasterOptions { SlabDepth = 2, IncludeDensityScale = true };
        CompiledPhantom compiled = CompiledPhantom.Compile(acr, Offset);
        byte[] a = new PhantomRasterizer(compiled, grid, options).Build(1, TestContext.Current.CancellationToken).ToBytes();
        byte[] b = new PhantomRasterizer(compiled, grid, options).Build(4, TestContext.Current.CancellationToken).ToBytes();
        byte[] c = new PhantomRasterizer(CompiledPhantom.Compile(acr, Offset), grid, options).Build(0, TestContext.Current.CancellationToken).ToBytes();
        Assert.Equal(a, b);
        Assert.Equal(a, c);

        // A lazily built single slab matches the joined grid.
        var lazy = new PhantomRasterizer(compiled, grid, options);
        VoxelSlab slab = lazy.GetSlab(3, TestContext.Current.CancellationToken);
        VoxelGrid full = new PhantomRasterizer(compiled, grid, options).Build(0, TestContext.Current.CancellationToken);
        int plane = grid.Nx * grid.Ny;
        Assert.True(slab.Labels.SequenceEqual(full.Labels.Slice(slab.K0 * plane, slab.Depth * plane)));
        Assert.Same(slab, lazy.GetSlab(3, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Higher_priority_wins_and_ties_go_to_the_later_region()
    {
        var low = new PhantomRegion("m/low", new SphereSpec(10), "water", 0);
        var high = new PhantomRegion("m/high", new SphereSpec(5), "pmma", 5);
        var tie = new PhantomRegion("m/tie", new SphereSpec(10), "air-dry", 0);
        var p = CompiledPhantom.Compile(new PhantomDefinition(1, "prio", 1, "Prio", "", [new PhantomModule("m", [high, low, tie])]), PhantomPlacement.Default);
        Assert.Equal("m/high", p.Labels[p.LabelAt(Vec3.Zero)].RegionId);
        Assert.Equal("m/tie", p.Labels[p.LabelAt(new Vec3(7, 0, 0))].RegionId);
        Assert.Equal(0, p.LabelAt(new Vec3(11, 0, 0)));
    }

    [Fact]
    public void Density_scale_volume_follows_the_regions()
    {
        VoxelGrid g = Rasterise(Single(new SphereSpec(10), 2.0), PhantomPlacement.Default, 1.0, 12.0, options: new RasterOptions { IncludeDensityScale = true });
        Assert.True(g.HasDensityScale);
        int centre = g.Geometry.Index(g.Geometry.Nx / 2, g.Geometry.Ny / 2, g.Geometry.Nz / 2);
        Assert.Equal(2.0f, g.DensityScale[centre]);
        Assert.Equal(1.0f, g.DensityScale[0]);
        double expected = 0; // Σ density = Σ (1 + f_object) per voxel
        for (int v = 0; v < g.Labels.Length; v++) expected += 1.0 + g.Fraction(v, 1);
        double actual = 0;
        foreach (float d in g.DensityScale) actual += d;
        Assert.Equal(expected, actual, expected * 1e-6);
    }

    [Fact]
    public void Cancellation_stops_promptly()
    {
        PhantomDefinition sphere = Single(new SphereSpec(70));
        var grid = VoxelGridGeometry.Covering(new Box3(new Vec3(-75, -75, -75), new Vec3(75, 75, 75)), 0.5);
        var rasterizer = new PhantomRasterizer(CompiledPhantom.Compile(sphere, PhantomPlacement.Default), grid);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => rasterizer.Build(0, cancelled.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => rasterizer.GetSlab(0, cancelled.Token));

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var watch = Stopwatch.StartNew();
        Assert.ThrowsAny<OperationCanceledException>(() => rasterizer.Build(2, cts.Token));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"Cancellation took {watch.Elapsed.TotalSeconds:0.0} s.");
    }
}
