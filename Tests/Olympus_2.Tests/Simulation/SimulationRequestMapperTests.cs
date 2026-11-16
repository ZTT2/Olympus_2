using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using LibraryScatterModel = Olympus.Simulation.Compute.ScatterModel;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 6.5a: the one mapping between a study's stored set-up (snapshots, ParametersJson, PhysicsJson, PlacementJson, Quality) and the
/// library's acquisition request, round trip by round trip.
/// </summary>
public class SimulationRequestMapperTests
{
    private static readonly SimulatedUnitDefinition Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");

    private static SimulatedStudy StudyWithSnapshots() => new()
    {
        Id = 7, Uid = "study-uid", Name = "Mapper", BuiltInPhantomKey = "acr-ct-464@1", BuiltInUnitKey = "generic-ct-64@1",
        PhantomSnapshotJson = PhantomJson.Write(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1")), UnitSnapshotJson = SimulatedUnitJson.Write(Unit),
        Seed = 1234,
    };

    /// <summary>A set-up with every value away from its default.</summary>
    private static StudySettings Changed() => StudySettings.Defaults(Unit) with
    {
        Kv = 100, MAs = 150, RotationTimeS = 0.5, Bowtie = "head", Rows = 32, RowWidthMm = 1.25, SliceThicknessMm = 2.5, SliceCount = 3,
        SliceSpacingMm = 5, SliceCentreZMm = 10, FieldOfViewMm = 220, Kernel = "Bone", ElectronicNoiseCounts = 1.5,
        Physics = new StudyPhysics(ScatterModel.Kernel, ScatterCorrection: false, BoneCorrection: false, Noise: true, AntiScatterGrid: false),
        Quality = SimulationQuality.Realistic, Placement = new PhantomPlacement(5, -3, 12, 30, PatientOrientation.FeetFirst),
    };

    [Fact]
    public void A_new_study_starts_from_its_unit_and_the_unit_physics_defaults()
    {
        var physics = new SimulatedUnitPhysics(ScatterModel.Off, ScatterCorrection: false, BoneCorrection: true, Noise: false);
        var settings = SimulationRequestMapper.Settings(StudyWithSnapshots(), physics);

        Assert.Equal(120, settings.Kv);
        Assert.Equal(200, settings.MAs);
        Assert.Equal(1.0, settings.RotationTimeS);
        Assert.Equal("body", settings.Bowtie);
        Assert.Equal(64, settings.Rows);
        Assert.Equal(0.625, settings.RowWidthMm);
        Assert.Equal(StudySettings.DefaultSliceThicknessMm, settings.SliceThicknessMm);
        // One slice per module centre of the study's phantom (the ACR CT phantom: z 0, 40, 80, 120 mm), so every ACR metric is measured.
        Assert.Equal([0.0, 40.0, 80.0, 120.0], settings.SliceCentresMm());
        Assert.Equal([0.0], StudySettings.Defaults(Unit).SliceCentresMm());   // without a phantom: one slice at z 0
        Assert.Equal(new StudyPhysics(ScatterModel.Off, false, true, false, AntiScatterGrid: true), settings.Physics);
        Assert.Equal(PhantomPlacement.Default, settings.Placement);
    }

    [Fact]
    public void The_set_up_round_trips_through_the_three_JSON_columns()
    {
        var study = StudyWithSnapshots();
        var settings = Changed();
        SimulationRequestMapper.Apply(settings, study);

        Assert.Equal(settings, SimulationRequestMapper.Settings(study));
        Assert.Contains("\"scatter\":\"kernel\"", study.PhysicsJson);
        Assert.Contains("\"orientation\":\"feetFirst\"", study.PlacementJson);
    }

    [Fact]
    public void Values_missing_from_the_JSON_come_from_the_defaults()
    {
        var study = StudyWithSnapshots();
        study.ParametersJson = "{\"kv\":80}";
        study.PhysicsJson = "not json";
        var settings = SimulationRequestMapper.Settings(study);

        Assert.Equal(StudySettings.Defaults(Unit, phantom: SimulationRequestMapper.Phantom(study)) with { Kv = 80 }, settings);
    }

    [Fact]
    public void A_scan_preset_keeps_one_slice_per_module_centre()
    {
        var study = StudyWithSnapshots();
        var phantom = SimulationRequestMapper.Phantom(study);
        var applied = ScanPreset.All[^1].ApplyTo(SimulationRequestMapper.Settings(study), ["body", "head"], phantom);
        Assert.Equal(1.0, applied.SliceThicknessMm);                    // the preset's thickness
        Assert.Equal([0.0, 40.0, 80.0, 120.0], applied.SliceCentresMm());  // still one slice per module centre
        Assert.Equal(applied.SliceThicknessMm, ScanPreset.All[^1].ApplyTo(SimulationRequestMapper.Settings(study), ["body"]).SliceSpacingMm); // no phantom: contiguous
    }

    [Fact]
    public void The_request_carries_the_set_up_and_maps_back_to_it()
    {
        var study = StudyWithSnapshots();
        var settings = Changed();
        var request = SimulationRequestMapper.Request(study, settings);

        Assert.Equal("acr-ct-464", request.Phantom.Key);
        Assert.Equal(100, request.Kv);
        Assert.Equal(150, request.MAs);
        Assert.Equal("head", request.Bowtie);
        Assert.Equal([5.0, 10.0, 15.0], request.SliceZMm);
        Assert.Equal(2.5, request.SliceThicknessMm);
        Assert.Equal("Bone", request.Kernel.Name);
        Assert.Equal(220, request.FieldOfViewMm);
        Assert.Equal(1234UL, request.Seed);
        Assert.Equal(1.5, request.Detector.ElectronicNoiseSigmaCounts);
        Assert.Equal(32, request.Unit.Ct!.Detector.Rows);
        Assert.Equal(1.25, request.Unit.Ct.Detector.RowWidthAtIsocentreMm);
        Assert.Equal(0.5, request.Unit.Ct.Technique.RotationTimeS);
        Assert.False(request.Unit.Ct.AntiScatterGrid);
        Assert.Equal("Realistic", request.Recipe.Name);
        Assert.Equal(LibraryScatterModel.Kernel, request.Recipe.Scatter);
        Assert.False(request.Recipe.ScatterCorrection.Enabled);
        Assert.False(request.Recipe.BoneBeamHardeningCorrection);
        Assert.True(request.Recipe.QuantumNoise);
        Assert.Equal(settings.Placement, request.Placement);

        Assert.Equal(settings, SimulationRequestMapper.FromRequest(request, SimulationQuality.Realistic));
    }

    [Fact]
    public void Preview_Image_runs_the_Preview_recipe_whatever_the_quality()
    {
        var request = SimulationRequestMapper.Request(StudyWithSnapshots(), Changed(), preview: true);

        Assert.Equal("Preview", request.Recipe.Name);
        Assert.Equal(LibraryScatterModel.Off, request.Recipe.Scatter);
        Assert.Equal([10.0], request.ReconstructedSlicesZMm);
        Assert.False(request.Recipe.BoneBeamHardeningCorrection);
    }

    [Fact]
    public void A_snapshot_that_cannot_be_read_falls_back_to_the_built_in_it_names_and_otherwise_says_so()
    {
        var study = StudyWithSnapshots();
        study.UnitSnapshotJson = "{\"u\":1}";
        Assert.Equal("generic-ct-64", SimulationRequestMapper.Unit(study).Key);

        study.BuiltInUnitKey = null;
        var e = Assert.Throws<InvalidOperationException>(() => SimulationRequestMapper.Unit(study));
        Assert.Equal(SimulationRequestMapper.UnreadableUnitMessage, e.Message);
    }

    [Fact]
    public void A_set_up_that_is_not_physical_is_refused_with_the_library_reason()
    {
        var e = Assert.Throws<InvalidOperationException>(() =>
            SimulationRequestMapper.Request(StudyWithSnapshots(), Changed() with { Rows = 0 }));
        Assert.Contains("detector sizes must be positive", e.Message);
        Assert.Throws<InvalidOperationException>(() => SimulationRequestMapper.Request(StudyWithSnapshots(), Changed() with { Kernel = "Fuzzy" }));
    }

    [Fact]
    public void Scan_presets_set_the_technique_and_are_recognised_from_the_values()
    {
        var bowties = new[] { "body", "head" };
        var chest = ScanPreset.All.Single(p => p.Name == "High-Resolution Chest 140 kV");
        var applied = chest.ApplyTo(StudySettings.Defaults(Unit), bowties);

        Assert.Equal(140, applied.Kv);
        Assert.Equal("Bone", applied.Kernel);
        Assert.Equal(1, applied.SliceThicknessMm);
        Assert.Same(chest, ScanPreset.Matching(applied));
        Assert.Null(ScanPreset.Matching(applied with { MAs = 151 }));
        Assert.Equal(5, ScanPreset.All.Count);
    }
}
