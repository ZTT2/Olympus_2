using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Scatter and organ dose on voxel phantoms (D218): the CT-number tissue map, the voxel transport grid (mass, shift, object length),
/// the same Monte Carlo scatter as the analytic phantom it was voxelised from, the pipeline wiring and the organ-dose run.
/// </summary>
public class VoxelScatterTests
{
    /// <summary>A soft-tissue cylinder (40 HU) of <paramref name="radiusMm"/> and <paramref name="lengthMm"/> on 1 mm voxels, centred.</summary>
    private static CtVoxelVolume Cylinder(double radiusMm, double lengthMm, short hu = 40, Func<double, double, double, short>? insert = null)
    {
        int n = (int)Math.Ceiling(2 * radiusMm) + 4, nz = (int)Math.Round(lengthMm);
        var values = new short[n * n * nz];
        double o = -(n - 1) / 2.0, oz = -(nz - 1) / 2.0;
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = o + i, y = o + j, z = oz + k;
                    values[(k * n + j) * n + i] = x * x + y * y <= radiusMm * radiusMm ? insert?.Invoke(x, y, z) ?? hu : CtVoxelVolume.AirHu;
                }
        return new CtVoxelVolume("voxel-scatter-test", 1, n, n, nz, 1, 1, 1, new Vec3(o, o, oz), 120, values);
    }

    [Theory]
    [InlineData(-1000, 0.0)]          // air: vacuum
    [InlineData(-800, 0.2019)]        // lung 1.05·200/1040
    [InlineData(-100, 0.95)]          // adipose
    [InlineData(40, 1.06)]            // soft tissue
    public void The_tissue_map_follows_the_ct_number_segments(double hu, double density)
    {
        var d = new double[VoxelTissueMap.Count];
        VoxelTissueMap.Add(hu, VoxelTissueMap.LabelKind.None, 0, 25, d);
        Assert.Equal(density, d.Sum(), 3);
    }

    [Fact]
    public void Above_100_HU_an_unlabelled_voxel_holds_bone_and_a_labelled_organ_stays_soft_tissue()
    {
        var bone = new double[VoxelTissueMap.Count];
        VoxelTissueMap.Add(400, VoxelTissueMap.LabelKind.None, 0, 25, bone);
        Assert.True(bone[VoxelTissueMap.Bone] > 0.4 && bone[VoxelTissueMap.Soft] > 0.7, string.Join(",", bone));

        var liver = new double[VoxelTissueMap.Count];
        VoxelTissueMap.Add(400, VoxelTissueMap.LabelKind.Organ, 0, 25, liver);
        Assert.Equal(0.0, liver[VoxelTissueMap.Bone]);
        Assert.Equal(VoxelTissueMap.MaxSoftDensity, liver[VoxelTissueMap.Soft], 6);

        var aorta = new double[VoxelTissueMap.Count];
        VoxelTissueMap.Add(250, VoxelTissueMap.LabelKind.Blood, 0, 25, aorta);
        Assert.True(aorta[VoxelTissueMap.Blood] > 1.06 && aorta[VoxelTissueMap.Soft] == 0);

        // the iodine hook: 10 mg/mL takes 250 HU off and adds 0.01 g/cm³ of iodine
        var iodine = new double[VoxelTissueMap.Count];
        VoxelTissueMap.Add(290, VoxelTissueMap.LabelKind.Blood, 10, 25, iodine);
        Assert.Equal(0.01, iodine[VoxelTissueMap.Iodine], 9);
        Assert.Equal(1.06, iodine[VoxelTissueMap.Blood], 3);
        Assert.Equal(VoxelTissueMap.LabelKind.Bone, VoxelTissueMap.KindOf("vertebrae_L3"));
        Assert.Equal(VoxelTissueMap.LabelKind.Blood, VoxelTissueMap.KindOf("aorta"));
        Assert.Equal(VoxelTissueMap.LabelKind.Lung, VoxelTissueMap.KindOf("lung_lower_lobe_left"));
        Assert.Equal(VoxelTissueMap.LabelKind.Organ, VoxelTissueMap.KindOf("liver"));
    }

    [Fact]
    public void The_voxel_grid_keeps_the_mass_and_moves_along_z_without_rebuilding()
    {
        CtVoxelVolume v = Cylinder(60, 40);
        TransportGrid g = TransportGrid.FromCtVoxels(v, PhantomPlacement.Default.ToTransform(), 2.0, cancellationToken: TestContext.Current.CancellationToken);
        double expected = Math.PI * 6 * 6 * 4 * 1.06; // g
        double mass = Enumerable.Range(0, g.Materials.Count).Sum(g.MaterialMassG);
        Assert.True(Math.Abs(mass / expected - 1) < 0.02, FormattableString.Invariant($"{mass:F1} g against {expected:F1} g"));
        Assert.Equal(20, g.Nz);

        TransportGrid shifted = g.ShiftedZ(-30);
        Assert.Equal(g.MinCornerMm.Z - 30, shifted.MinCornerMm.Z, 9);
        Assert.Equal(g.VoxelDensity(g.VoxelAt(new Vec3(0, 0, 5))), shifted.VoxelDensity(shifted.VoxelAt(new Vec3(0, 0, -25))), 9);
        // 40 mm of soft tissue: about 21 mm water-equivalent either side, one 20 mm bin
        Assert.Equal((20.0, 20.0), KernelScatter.ObjectExtent(g));
    }

    [Fact]
    public void A_contrast_phase_s_iodine_is_transported_as_iodine_and_taken_off_the_tissue()
    {
        // the cylinder enhanced by 5 mg/mL (+137.5 HU at 27.5 HU per mg/mL): with the map its tissue stays 40 HU soft tissue plus iodine
        CtVoxelVolume v = Cylinder(60, 40, hu: 40 + 138);
        var steps = new ushort[v.Hu.Length];
        for (int n = 0; n < steps.Length; n++) steps[n] = v.Hu[n] > -900 ? (ushort)5000 : (ushort)0;
        var iodine = new IodineMap(v.Nx, v.Ny, v.Nz, 27.5, steps);
        var options = new VoxelTissueOptions { Iodine = iodine };
        TransportGrid g = TransportGrid.FromCtVoxels(v, PhantomPlacement.Default.ToTransform(), 2.0, options, cancellationToken: TestContext.Current.CancellationToken);
        double cm3 = Math.PI * 6 * 6 * 4;
        Assert.True(Math.Abs(g.MaterialMassG(VoxelTissueMap.Iodine) / (cm3 * 0.005) - 1) < 0.03, FormattableString.Invariant($"{g.MaterialMassG(VoxelTissueMap.Iodine):F2} g of iodine"));
        Assert.Equal(0.0, g.MaterialMassG(VoxelTissueMap.Bone));
        Assert.NotEqual(new VoxelTissueOptions().KeyText, options.KeyText);
    }

    [Fact]
    public void Monte_carlo_scatter_of_a_voxelised_cylinder_matches_the_analytic_cylinder()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        const double radius = 80, length = 60;
        // the analytic cylinder of ICRU-44 soft tissue at 1.06 g/cm³ and its voxel copy at 40 HU (which the map reads as the same)
        var analytic = new PhantomDefinition(1, "soft-cylinder", 1, "Soft-tissue cylinder", "",
            [new PhantomModule("body", [new PhantomRegion("body", new CylinderSpec(radius, radius, length), BuiltInMaterials.SoftTissue.Key, 1)])]);
        TransportGrid fromPhantom = TransportGrid.FromPhantom(CompiledPhantom.Compile(analytic, PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, 2.0,
            0, ct);
        TransportGrid fromVoxels = TransportGrid.FromCtVoxels(Cylinder(radius, length), PhantomPlacement.Default.ToTransform(), 2.0, cancellationToken: ct);
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        FanBeamGeometry g = UnitGeometry(36);
        var o = new CtScatterOptions { SparseViews = 2, MinHistoriesPerView = 100_000, MaxHistoriesPerView = 100_000, FixedSigmaBins = 1.0, BatchesPerRound = 4 };
        o = o with { Transport = o.Transport with { HistoriesPerBatch = 25_000 } };
        double Total(TransportGrid grid) => CtScatterSimulation.Run(grid, g, 64, 0.6, beam.AtFanAngle, e => e, 11, o, null, null, ct)
            .ScatterToBlank.Sum(m => m.Sum());
        double a = Total(fromPhantom), b = Total(fromVoxels);
        Assert.True(Math.Abs(b / a - 1) < 0.05, FormattableString.Invariant($"voxel {b:G4} against analytic {a:G4}"));
    }

    private static CtAcquisitionRequest VoxelRequest(CtVoxelVolume v, ScatterModel scatter, BodyLabels? labels = null) => new()
    {
        Phantom = new PhantomDefinition(1, "voxel-test", 1, "Voxel test", "", [new PhantomModule("patient", [])]),
        VoxelBase = v,
        VoxelLabels = labels,
        Unit = Unit,
        Kv = 120,
        MAs = 100,
        Recipe = new SimulationRecipe("Test", 64, 60, false, 1, 1, false, false, scatter, false) { ScatterOptions = new CtScatterOptions { SparseViews = 4 } },
        SliceZMm = [-20.0, 20.0],
        SliceThicknessMm = 5,
        Seed = 7,
    };

    private sealed class RecordingTransport : CpuOperator, IPhotonTransport
    {
        public readonly List<ScatterRequest> Requests = [];
        public readonly List<ScatterKernelSpec> Specs = [];
        public override string Name => "recording-scatter";
        public override string Version => "test";

        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken ct)
        {
            Requests.Add(request);
            return PipelineScatterTests.FakeEstimate(request, 0.05);
        }

        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken ct)
        {
            Specs.Add(spec);
            return PipelineScatterTests.ZeroKernels(spec);
        }
    }

    [Fact]
    public void A_voxel_run_with_scatter_transports_its_own_grid_per_rotation_and_keys_its_labels()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var transport = new RecordingTransport();
        OperatorSet real = ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0));
        var pipeline = new CtAcquisitionPipeline(real with { PhotonTransport = transport }, new InMemoryStageCache());
        CtVoxelVolume v = Cylinder(60, 100);

        CtAcquisitionResult result = pipeline.Run(VoxelRequest(v, ScatterModel.MonteCarlo), null, ct);

        Assert.True(transport.Requests.Count == 2, $"{transport.Requests.Count} rotations");
        Assert.All(transport.Requests, r => Assert.NotNull(r.Grid));
        Assert.Equal(40.0, transport.Requests[0].Grid!.MinCornerMm.Z - transport.Requests[1].Grid!.MinCornerMm.Z, 6);
        Assert.Contains("scatter", result.StageProjections!.Keys);
        // the kernel tables follow the voxel grid's object length: at ±20 mm in a 100 mm cylinder, 30 and 70 mm of tissue
        Assert.Contains(transport.Specs, s => s.ObjectBelowMm == 40 && s.ObjectAboveMm == 80);

        var labels = new BodyLabels(1, 1, 1, 200, 200, 200, [5], new Dictionary<int, string> { [5] = "liver" });
        string Key(CtAcquisitionRequest r) => pipeline.Run(r, null, ct).Fingerprint.Stages.Single(s => s.Stage == "scatter").CacheKey;
        Assert.NotEqual(Key(VoxelRequest(v, ScatterModel.MonteCarlo)), Key(VoxelRequest(v, ScatterModel.MonteCarlo, labels)));
        // with scatter off the labels change nothing
        Assert.Equal(Key(VoxelRequest(v, ScatterModel.Off)), Key(VoxelRequest(v, ScatterModel.Off, labels)));
    }

    [Fact]
    public void Organ_doses_of_a_labelled_cylinder_fall_off_outside_the_scan_and_add_up_to_the_effective_dose()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        // a 160 mm soft-tissue cylinder, 200 mm long: "liver" in the upper half (scanned), "colon" in the lower half (not)
        CtVoxelVolume v = Cylinder(80, 200);
        int nx = 20, ny = 20, nz = 20;
        var ids = new byte[nx * ny * nz];
        for (int c = 0; c < nz; c++)
            for (int b = 0; b < ny; b++)
                for (int a = 0; a < nx; a++)
                    ids[(c * ny + b) * nx + a] = (byte)(c >= nz / 2 ? 5 : 20);
        var labels = new BodyLabels(nx, ny, nz, v.Nx / (double)nx, v.Ny / (double)ny, v.Nz / (double)nz, ids,
            new Dictionary<int, string> { [5] = "liver", [20] = "colon" });
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        var options = new VoxelDoseOptions { VoxelMm = 4, BatchesPerRotation = 4, Transport = new DoseSimulationOptions { HistoriesPerBatch = 4096 } };

        VoxelDoseReport r = VoxelOrganDose.Run(v, labels, PhantomPlacement.Default.ToTransform(), beam, 38.4, 100, 10, 90, 0.08, options, null, ct);

        Assert.Equal(3, r.Rotations);
        Assert.Equal(115.2, r.ScanLengthMm, 6);
        Assert.Equal(8.0, r.CtdiVolMGy, 9);
        Assert.Equal(8.0 * 11.52, r.DlpMGyCm, 6);
        double liver = r["Liver"].DoseMGy, colon = r["Colon"].DoseMGy;
        Assert.True(liver > 3 && liver < 30, FormattableString.Invariant($"liver {liver:F2} mGy"));
        Assert.True(colon < 0.25 * liver, FormattableString.Invariant($"colon {colon:F2} mGy against liver {liver:F2}"));
        Assert.True(r["Liver"].StandardErrorMGy < 0.05 * liver);
        Assert.Equal(r.Tissues.Sum(t => t.WeightingFactor * t.DoseMGy), r.EffectiveDoseMSv, 9);
        Assert.Equal(1.0, r.Tissues.Sum(t => t.WeightingFactor), 9);
    }
}
