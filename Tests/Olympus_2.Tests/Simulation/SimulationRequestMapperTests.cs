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
        Assert.Equal("Bl60f", applied.Kernel);
        Assert.Equal(1, applied.SliceThicknessMm);
        Assert.Same(chest, ScanPreset.Matching(applied));
        Assert.Null(ScanPreset.Matching(applied with { MAs = 151 }));
        Assert.Equal(7, ScanPreset.All.Count);
    }

    [Fact]
    public void Presets_carry_the_go_Top_kernels_methods_and_strengths_and_reconstruct_SAFIRE_style_at_the_tagged_strength()
    {
        // Siemens-kernels addendum §1 (row §2.8): the user's go.Top protocols, as kernel · method · strength
        string Row(ScanPreset p) => $"{p.Name}: {p.Kernel} {p.SliceThicknessMm} mm {IterativeMethods.Label(p.Method)} S{p.Strength}";
        Assert.Equal(
        [
            "Adult Head 120 kV: Hr40f 5 mm SAFIRE-style S2", "Adult Head 120 kV, 3 mm Hr56: Hr56f 3 mm SAFIRE-style S2",
            "Adult Abdomen 120 kV: Br40f 5 mm SAFIRE-style S3", "Pediatric Head 120 kV: Hr40f 5 mm SAFIRE-style S3",
            "Pediatric Head 120 kV, 3 mm Hr60: Hr60f 3 mm SAFIRE-style S3", "Pediatric Abdomen 120 kV: Br40f 5 mm SAFIRE-style S3",
            "High-Resolution Chest 140 kV: Bl60f 1 mm SAFIRE-style S3",
        ], ScanPreset.All.Select(Row));
        Assert.All(ScanPreset.All, p =>
        {
            Assert.Equal($"SAFIRE-style {p.Strength}", p.MethodText);
            Assert.EndsWith(ScanPreset.AssumedMethodNote, p.Tip);
            // plan step 8.7b: applying a preset sets the default reconstruction's method and strength
            var applied = p.ApplyTo(StudySettings.Defaults(Unit), ["head", "body"]);
            Assert.Equal(Olympus.Simulation.Physics.Ct.ReconstructionMethod.SafireStyle, applied.Method);
            Assert.Equal(p.Strength, applied.IrStrength);
            Assert.Null(IterativeMethods.Problem(applied.Method, applied.Kernel, applied.SliceThicknessMm));
            Assert.IsType<Olympus.Simulation.Physics.Ct.ReconKernels.SiemensStyleKernel>(SimulationRequestMapper.KernelOf(p.Kernel, Unit));
        });
        // a new study's defaults are the Adult Abdomen preset's values
        Assert.Equal("Adult Abdomen 120 kV", ScanPreset.Matching(StudySettings.Defaults(Unit))?.Name);
    }

    [Theory]
    [InlineData("Standard", "Standard", "Standard")]
    [InlineData("Bone", "Bone", "Bone")]
    [InlineData("Br40f", "Br40f-style", "Br40f")]
    [InlineData("Hr56f", "Hr56f-style", "Hr56f")]
    [InlineData("br40", "Br40-style", "Br40")]
    [InlineData("Bl60f-style", "Bl60f-style", "Bl60f")]
    [InlineData("B30f", "Br38f-style", "Br38f")]
    public void A_stored_kernel_name_maps_to_the_library_kernel_and_back(string stored, string requested, string roundTrip)
    {
        var settings = Changed() with { Kernel = stored };
        var request = SimulationRequestMapper.Request(StudyWithSnapshots(), settings);

        Assert.Equal(requested, request.Kernel.Name);
        Assert.Equal(roundTrip, SimulationRequestMapper.FromRequest(request, SimulationQuality.Realistic).Kernel);
        // the round-tripped name gives the same kernel again
        Assert.Equal(request.Kernel, SimulationRequestMapper.KernelOf(roundTrip, request.Unit));
    }

    [Theory]
    [InlineData("Br4", "position 4")]
    [InlineData("Xr40", "position 1")]
    [InlineData("Hp38", "not modelled yet")]
    [InlineData("Tr20f", "topogram")]
    public void A_kernel_the_unit_cannot_use_is_refused_with_the_reason(string stored, string reason)
    {
        var e = Assert.Throws<InvalidOperationException>(() => SimulationRequestMapper.KernelOf(stored, Unit));
        Assert.Contains(reason, e.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(stored, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_kernel_list_refused_by_Olympus_keeps_its_reason_without_the_parameter_name()
    {
        var e = Assert.Throws<InvalidOperationException>(() => SimulationRequestMapper.CatalogueOf(Unit with { Ct = null }));
        Assert.Equal($"Simulated unit '{Unit.KeyAtVersion}' is not a CT unit.", e.Message);
    }

    [Fact]
    public void A_kernel_list_the_framework_cannot_read_gets_a_plain_message()
    {
        var broken = Unit with { Ct = Unit.Ct! with { Kernels = new CtKernelFamilies(null!, ["Br"]) } };
        var e = Assert.Throws<InvalidOperationException>(() => SimulationRequestMapper.CatalogueOf(broken));
        Assert.Equal(SimulationRequestMapper.UnreadableKernelsMessage, e.Message);
    }
}
