using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>The patient-derived voxel phantom: its file and its projector against closed forms and the analytic projector.</summary>
public sealed class VoxelProjectorTests
{
    private const double WaterRadiusMm = 80.0, InsertRadiusMm = 25.0;
    private static readonly Vec3 InsertCentre = new(35, 20, 0);   // phantom frame

    /// <summary>A water cylinder (radius 80 mm) with an optional insert of CT number <paramref name="insertHu"/>, 0.5 mm voxels, 3 slices around z = 0.</summary>
    private static CtVoxelVolume Cylinder(double sourceKv, short insertHu = 0)
    {
        const double d = 0.5;
        const int n = 380, nz = 3;
        var hu = new short[n * n * nz];
        var origin = new Vec3(-(n - 1) * d / 2, -(n - 1) * d / 2, -1.0);
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    // Partial volume, as a scanner records it: the CT number is the area-weighted mix over a 4×4 sub-grid of the voxel.
                    double cw = 0, ci = 0;
                    for (int sj = 0; sj < 4; sj++)
                        for (int si = 0; si < 4; si++)
                        {
                            double x = origin.X + (i + (si - 1.5) / 4) * d, y = origin.Y + (j + (sj - 1.5) / 4) * d;
                            if (x * x + y * y <= WaterRadiusMm * WaterRadiusMm) cw += 1.0 / 16;
                            double ix = x - InsertCentre.X, iy = y - InsertCentre.Y;
                            if (insertHu != 0 && ix * ix + iy * iy <= InsertRadiusMm * InsertRadiusMm) ci += 1.0 / 16;
                        }
                    hu[(k * n + j) * n + i] = (short)Math.Round(CtVoxelVolume.AirHu * (1 - cw) + insertHu * ci);
                }
        return new CtVoxelVolume("test-cylinder", 1, n, n, nz, d, d, 1.0, origin, sourceKv, hu);
    }

    [Fact]
    public void An_ovox_file_round_trips_and_a_damaged_one_is_refused()
    {
        CtVoxelVolume v = Cylinder(120, 1200);
        using var ms = new MemoryStream();
        OvoxFormat.Write(ms, v, new OvoxFormat.Provenance("test", "CC0"));
        ms.Position = 0;
        (CtVoxelVolume back, OvoxFormat.Provenance p) = OvoxFormat.Read(ms);
        Assert.Equal(v.KeyAtVersion, back.KeyAtVersion);
        Assert.Equal((v.Nx, v.Ny, v.Nz, v.DxMm, v.DzMm, v.SourceKv), (back.Nx, back.Ny, back.Nz, back.DxMm, back.DzMm, back.SourceKv));
        Assert.Equal(v.OriginMm, back.OriginMm);
        Assert.Equal(v.Hu, back.Hu);
        Assert.Equal("CC0", p.Licence);

        byte[] bytes = ms.ToArray();
        bytes[^10] ^= 0x5A;
        Assert.ThrowsAny<Exception>(() => OvoxFormat.Read(new MemoryStream(bytes)));
    }

    /// <summary>Distance (mm) of a ray to the nearest disc edge: voxelising a circle rounds its edge by a fraction of a voxel, which only grazing rays feel.</summary>
    private static double EdgeDistance(Ray ray, params Disc[] discs) =>
        discs.Min(d => Math.Abs(Math.Abs((d.X - ray.Origin.X) * ray.Direction.Y - (d.Y - ray.Origin.Y) * ray.Direction.X) - d.RadiusMm));

    private const double EdgeMarginMm = 5.0;

    [Fact]
    public void Water_and_bone_voxels_give_their_exact_line_integrals_with_one_energy()
    {
        const double keV = 60.0;
        short boneHu = (short)Math.Round(CtNumberReference.Hu(BuiltInMaterials.CorticalBone, 120.0));
        CtVoxelVolume v = Cylinder(120, boneHu);
        FanBeamGeometry g = UnitGeometry(24);
        var proj = new VoxelProjector(v, PhantomPlacement.Default.ToTransform(), g, ProjectorSpectrum.Monoenergetic(keV, g.Channels),
            PhantomMaterialLibrary.BuiltIn);
        Sinogram s = proj.Project([0.0], TestContext.Current.CancellationToken);
        // Air is the reference (as the scanner's air calibration): every material counts relative to it.
        double muAir = MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve("air-dry"), keV) / 10.0;
        double muW = MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, keV) / 10.0 - muAir;
        double muB = MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.CorticalBone, keV) / 10.0 - muAir;
        // Scanner frame: head-first supine flips y.
        var water = new Disc(0, 0, WaterRadiusMm, 0);
        var insert = new Disc(InsertCentre.X, -InsertCentre.Y, InsertRadiusMm, 0);
        int compared = 0, throughBone = 0;
        double worst = 0, bias = 0;
        string where = "";
        for (int view = 0; view < g.ViewsPerRotation; view++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, _) = g.NominalRay(view, c, 0.0);
                double lw = Chord(ray.Origin, ray.Direction, water), lb = Chord(ray.Origin, ray.Direction, insert);
                if (lw == 0 || EdgeDistance(ray, water, insert) < EdgeMarginMm) continue;
                double expected = muW * (lw - lb) + muB * lb;
                double d = (s[0, view, c] - expected) / expected;
                if (Math.Abs(d) > worst) { worst = Math.Abs(d); where = $"view {view} ch {c} lw {lw:F1} lb {lb:F1}"; }
                bias += d;
                compared++;
                if (lb > 0) throughBone++;
            }
        Assert.True(compared > 5000 && throughBone > 1000, $"{compared} rays, {throughBone} through bone");
        Assert.True(worst < 0.005, $"worst relative error {worst:P2} at {where}");
        Assert.True(Math.Abs(bias / compared) < 0.001, $"mean relative error {bias / compared:P3}");
    }

    [Fact]
    public void At_the_source_kv_a_voxel_water_cylinder_projects_like_the_analytic_one()
    {
        // The voxel path (CT number → basis → table) against the established analytic projector, polyenergetic 120 kV.
        CtVoxelVolume v = Cylinder(120);
        FanBeamGeometry g = UnitGeometry(24);
        ProjectorSpectrum spectrum = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, 120));
        Sinogram voxel = new VoxelProjector(v, PhantomPlacement.Default.ToTransform(), g, spectrum, PhantomMaterialLibrary.BuiltIn)
            .Project([0.0], TestContext.Current.CancellationToken);

        var def = new PhantomDefinition(1, "test-water-cylinder", 1, "Water cylinder", "", [new PhantomModule("m",
            [new PhantomRegion("water", new CylinderSpec(WaterRadiusMm, WaterRadiusMm, 10.0), "water", 1)])]);
        var analytic = new AnalyticProjector(CompiledPhantom.Compile(def, PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, g, spectrum,
            new ProjectorOptions { DetectorSubRays = 1, FocalSpotSubRays = 1 });
        Sinogram reference = analytic.Project([0.0], TestContext.Current.CancellationToken);
        var water = new Disc(0, 0, WaterRadiusMm, 0);
        int compared = 0;
        double worst = 0, bias = 0;
        string where = "";
        for (int view = 0; view < g.ViewsPerRotation; view++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, _) = g.NominalRay(view, c, 0.0);
                if (Chord(ray.Origin, ray.Direction, water) == 0 || EdgeDistance(ray, water) < EdgeMarginMm) continue;
                double d = (voxel[0, view, c] - reference[0, view, c]) / reference[0, view, c];
                if (Math.Abs(d) > worst) { worst = Math.Abs(d); where = $"view {view} ch {c}"; }
                bias += d;
                compared++;
            }
        Assert.True(compared > 5000, $"{compared} rays");
        Assert.True(worst < 0.005, $"worst relative difference {worst:P2} at {where}");
        Assert.True(Math.Abs(bias / compared) < 0.001, $"mean relative difference {bias / compared:P3}");
    }

    private static CtAcquisitionRequest VoxelRequest(CtVoxelVolume v, ScatterModel scatter = ScatterModel.Off) => new()
    {
        Phantom = new PhantomDefinition(1, "voxel-test", 1, "Voxel test", "", [new PhantomModule("patient", [])]),
        VoxelBase = v,
        Unit = Unit,
        Kv = 120,
        MAs = 200,
        Recipe = SimulationRecipe.Preview with { QuantumNoise = false, Scatter = scatter },
        Kernel = FbpKernel.Standard,
        FieldOfViewMm = 250,
    };

    [Fact]
    public void Through_the_pipeline_a_voxel_phantom_reads_back_the_ct_numbers_it_was_made_from()
    {
        // The whole chain (voxel projection, water and bone beam-hardening corrections, FBP, HU calibration) at the source kV, noise off:
        // water should read 0 and the bone insert its own CT number, as the source scanner measured them.
        CancellationToken ct = TestContext.Current.CancellationToken;
        short boneHu = (short)Math.Round(CtNumberReference.Hu(BuiltInMaterials.CorticalBone, 120.0));
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        CtImageVolume img = pipeline.Run(VoxelRequest(Cylinder(120, boneHu)), null, ct).Volume;
        var grid = ReconstructionGrid.ForFieldOfView(img.Columns, img.FieldOfViewMm);
        double water = RoiMean(img.Hu, grid, -40, -30, 10), air = RoiMean(img.Hu, grid, 0, 110, 5);
        double boneUp = RoiMean(img.Hu, grid, InsertCentre.X, InsertCentre.Y, 12), boneDown = RoiMean(img.Hu, grid, InsertCentre.X, -InsertCentre.Y, 12);
        double bone = Math.Max(boneUp, boneDown);
        string report = FormattableString.Invariant($"water {water:F1}, air {air:F0}, bone {bone:F0} (source {boneHu}; other side {Math.Min(boneUp, boneDown):F0})");
        Assert.True(Math.Abs(water) < 10, report);
        Assert.True(Math.Abs(air + 1000) < 30, report);
        Assert.True(Math.Abs(bone - boneHu) < 0.03 * boneHu, report);

        Assert.Throws<NotSupportedException>(() => pipeline.Run(VoxelRequest(Cylinder(120), ScatterModel.MonteCarlo), null, ct));
    }

    [Fact]
    public void A_slice_profile_on_the_basis_images_is_exact_for_one_row_and_for_an_object_that_does_not_change_with_z()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        CtVoxelVolume v = Cylinder(120, 1200);
        FanBeamGeometry g = UnitGeometry(24);
        var proj = new VoxelProjector(v, PhantomPlacement.Default.ToTransform(), g, ProjectorSpectrum.Monoenergetic(60.0, g.Channels), PhantomMaterialLibrary.BuiltIn);
        Sinogram plain = proj.Project([0.0], ct);

        Sinogram oneTap = proj.Project([0.0], ct, new VoxelRowProfile([0.0], [1.0]));
        Sinogram spread = proj.Project([0.0], ct, new VoxelRowProfile([-0.4, 0.0, 0.4], [0.25, 0.5, 0.25])); // within the uniform slices

        Assert.Equal(plain.Values, oneTap.Values);
        for (int i = 0; i < plain.Values.Length; i++) Assert.Equal(plain.Values[i], spread.Values[i], 4);
        Assert.Throws<ArgumentException>(() => proj.Project([0.0], ct, new VoxelRowProfile([0.0, 1.0], [1.0])));
    }
}