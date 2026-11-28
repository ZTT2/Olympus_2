using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;

namespace Olympus.Simulation.Tests;

/// <summary>Step 2.6: synthetic phantom model, JSON round trip, schema guard, registries, material library and placement.</summary>
public class PhantomModelTests
{
    [Fact]
    public void Json_round_trip_preserves_every_region_and_value()
    {
        PhantomDefinition original = AcrCt464.Build();
        string json = PhantomJson.Write(original);
        PhantomDefinition back = PhantomJson.Read(json);

        Assert.Equal(original.Key, back.Key);
        Assert.Equal(original.Version, back.Version);
        Assert.Equal(original.Name, back.Name);
        Assert.Equal(original.Description, back.Description);
        Assert.Equal(original.WorldMaterialKey, back.WorldMaterialKey);
        Assert.Equal(original.Modules.Count, back.Modules.Count);
        for (int m = 0; m < original.Modules.Count; m++)
        {
            Assert.Equal(original.Modules[m].Name, back.Modules[m].Name);
            Assert.Equal(original.Modules[m].Regions, back.Modules[m].Regions); // record value equality, field by field
        }
        Assert.Equal(json, PhantomJson.Write(back));
    }

    [Fact]
    public void Json_uses_camel_case_and_an_explicit_solid_discriminator()
    {
        string json = PhantomJson.Write(AcrCt464.Build());
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"type\": \"cylinder\"", json);
        Assert.Contains("\"type\": \"box\"", json);
        Assert.Contains("\"type\": \"sphere\"", json);
        Assert.Contains("\"isGenerated\": true", json);
        Assert.DoesNotContain("\r", json);
    }

    [Fact]
    public void Csg_specs_round_trip_and_build()
    {
        var shell = new DifferenceSpec(new SphereSpec(50), new SphereSpec(30)) { Transform = TransformSpec.At(10, 0, 0) };
        var region = new PhantomRegion("shell", new UnionSpec(shell, new BoxSpec(new Vec3(4, 4, 4))
        {
            Transform = new TransformSpec(new Vec3(0, 0, 100), new Vec3(1, 1, 0), 30.0),
        }), "water", 3) { DensityScale = 1.5, MinFeatureMm = 4 };
        var def = new PhantomDefinition(1, "csg-test", 2, "CSG", "", [new PhantomModule("m", [region])]);
        PhantomDefinition back = PhantomJson.Read(PhantomJson.Write(def));
        Assert.Equal(region, back.Modules[0].Regions[0]);

        ISolid solid = back.Modules[0].Regions[0].Solid.Build();
        Assert.True(solid.Contains(new Vec3(10 + 40, 0, 0)));   // in the shell
        Assert.False(solid.Contains(new Vec3(10, 0, 0)));       // in the hole
        Assert.True(solid.Contains(new Vec3(0, 0, 101.5)));     // in the rotated box
    }

    [Fact]
    public void A_newer_schema_version_is_refused_naming_both_versions()
    {
        string json = PhantomJson.Write(AcrCt464.Build()).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 7");
        var e = Assert.Throws<SchemaVersionException>(() => PhantomJson.Read(json));
        Assert.Contains("schema version 7", e.Message);
        Assert.Contains("schema version 1", e.Message);

        string unit = BuiltInDefinitions.ReadResource(BuiltInDefinitions.UnitResourcePrefix + "generic-ct-64.json")
            .Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2");
        var u = Assert.Throws<SchemaVersionException>(() => SimulatedUnitJson.Read(unit));
        Assert.Contains("schema version 2", u.Message);
        Assert.Contains("schema version 1", u.Message);
    }

    /// <summary>A11-10: a schemaVersion that is not a number (or a file that is not JSON) is invalid data, the exception the callers skip a file on.</summary>
    [Theory]
    [InlineData("{\"schemaVersion\": \"1\", \"key\": \"x\"}")]
    [InlineData("{\"schemaVersion\": null, \"key\": \"x\"}")]
    [InlineData("not json at all")]
    public void A_non_numeric_schema_version_or_non_JSON_text_is_invalid_data_not_another_exception(string json)
    {
        Assert.Throws<InvalidDataException>(() => PhantomJson.Read(json));
        Assert.Throws<InvalidDataException>(() => SimulatedUnitJson.Read(json));
    }

    [Fact]
    public void Malformed_files_give_a_clear_error()
    {
        Assert.Throws<InvalidDataException>(() => PhantomJson.Read("{\"key\": \"x\"}"));
        string unknownSolid = PhantomJson.Write(BuiltInDefinitions.Phantoms.Get("water-200@1")).Replace("\"cylinder\"", "\"torus\"");
        Assert.Throws<InvalidDataException>(() => PhantomJson.Read(unknownSolid));
        string duplicate = PhantomJson.Write(new PhantomDefinition(1, "dup", 1, "Dup", "",
            [new PhantomModule("m", [new PhantomRegion("a", new SphereSpec(1), "water", 0), new PhantomRegion("a", new SphereSpec(2), "water", 0)])]));
        var e = Assert.Throws<InvalidDataException>(() => PhantomJson.Read(duplicate));
        Assert.Contains("'a'", e.Message);
    }

    [Fact]
    public void Registry_loads_the_built_ins_by_key()
    {
        PhantomDefinition water = BuiltInDefinitions.Phantoms.Get("water-200@1");
        PhantomRegion body = Assert.Single(water.AllRegions);
        var cyl = Assert.IsType<CylinderSpec>(body.Solid);
        Assert.Equal((100.0, 100.0, 200.0), (cyl.RadiusXMm, cyl.RadiusYMm, cyl.LengthMm));
        Assert.Equal("water", body.MaterialKey);
        Assert.Equal("air-dry", water.WorldMaterialKey);
        Assert.Same(water, BuiltInDefinitions.Phantoms.Latest("water-200"));

        SimulatedUnitDefinition unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");
        Assert.Equal(SimulatedUnitModality.Ct, unit.Modality);
        CtUnitParameters ct = unit.Ct!;
        Assert.Equal((120.0, 80.0, 140.0, 200.0, 1.0), (ct.Technique.KvDefault, ct.Technique.KvMin, ct.Technique.KvMax, ct.Technique.MAs, ct.Technique.RotationTimeS));
        Assert.Equal((64, 0.625, 896, true), (ct.Detector.Rows, ct.Detector.RowWidthAtIsocentreMm, ct.Detector.Channels, ct.Detector.QuarterDetectorOffset));
        Assert.Equal((570.0, 1040.0, 1000), (ct.Geometry.SourceToIsocentreMm, ct.Geometry.SourceToDetectorMm, ct.Geometry.ViewsPerRotation));
        Assert.Equal((2.5, 0.1, true), (ct.Filtration.AluminiumEquivalentMm, ct.Filtration.CopperMm, ct.AntiScatterGrid));
        Assert.Equal(("W", 7.0, 0.7, 1.37), (ct.Source.Target, ct.Source.AnodeAngleDeg, ct.Source.FocalSpotFwhmMm, ct.Source.TubeOutputFactor));
        Assert.Equal(["body", "head"], ct.Bowties.Select(b => b.Name));
        // Phase 5 retune: a partly compensating body bowtie (3.5 mm centre, 14 mm cap) and a flatter, thinner head bowtie (2 to 4.5 mm)
        Assert.Equal(("filter-aluminium", 3.5, 14.0, 320.0, 60.0), (ct.Bowtie().MaterialKey, ct.Bowtie().CentreThicknessMm, ct.Bowtie().MaxThicknessMm,
            ct.Bowtie().CompensatedWaterDiameterMm, ct.Bowtie().EquivalenceEnergyKeV));
        Assert.Equal((2.0, 4.5, 160.0), (ct.Bowtie("head").CentreThicknessMm, ct.Bowtie("head").MaxThicknessMm, ct.Bowtie("head").CompensatedWaterDiameterMm));
        Assert.Throws<KeyNotFoundException>(() => ct.Bowtie("cardiac"));
        // The ≈ 52° fan covers the 500 mm scan field at 570 mm: 2 · 570 · sin(26°) = 499.7 mm.
        double field = 2.0 * ct.Geometry.SourceToIsocentreMm * Math.Sin(ct.Geometry.FanAngleDeg / 2.0 * TransformSpec.DegToRad);
        Assert.Equal(ct.Geometry.ScanFieldDiameterMm, field, 1.0);
        Assert.Contains("\"modality\": \"CT\"", SimulatedUnitJson.Write(unit));
        Assert.Equal(SimulatedUnitJson.Write(unit), SimulatedUnitJson.Write(SimulatedUnitJson.Read(SimulatedUnitJson.Write(unit))));
    }

    [Fact]
    public void Unknown_registry_keys_name_the_key()
    {
        var e = Assert.Throws<KeyNotFoundException>(() => BuiltInDefinitions.Phantoms.Get("no-such-phantom@1"));
        Assert.Contains("no-such-phantom@1", e.Message);
        Assert.Throws<KeyNotFoundException>(() => BuiltInDefinitions.Phantoms.Get("water-200@99"));
        Assert.Throws<KeyNotFoundException>(() => BuiltInDefinitions.Units.Latest("no-such-unit"));
        Assert.Throws<ArgumentException>(() => BuiltInDefinitions.Phantoms.Get("water-200"));
    }

    [Fact]
    public void Registry_keeps_several_versions_of_a_key()
    {
        PhantomDefinition v1 = BuiltInDefinitions.Phantoms.Get("water-200@1");
        PhantomDefinition v2 = v1 with { Version = 2, Name = "Water cylinder, v2" };
        var registry = new VersionedRegistry<PhantomDefinition>([v2, v1], p => p.Key, p => p.Version, "synthetic phantom");
        Assert.Equal(new[] { 1, 2 }, registry.Versions("water-200"));
        Assert.Same(v1, registry.Get("water-200@1"));
        Assert.Same(v2, registry.Latest("water-200"));
        Assert.Throws<InvalidDataException>(() => new VersionedRegistry<PhantomDefinition>([v1, v1], p => p.Key, p => p.Version, "synthetic phantom"));
    }

    [Fact]
    public void Material_keys_resolve_against_the_library()
    {
        PhantomMaterialLibrary lib = PhantomMaterialLibrary.BuiltIn;
        Assert.Same(BuiltInMaterials.Water, lib.Resolve("water"));
        Assert.Same(CtPhantomMaterials.BoneMimic, lib.Resolve("acr-bone-mimic"));
        var e = Assert.Throws<KeyNotFoundException>(() => lib.Resolve("unobtainium"));
        Assert.Contains("'unobtainium'", e.Message);

        var heavyWater = new PhantomMaterial("water", "Water, override", "", BuiltInMaterials.Water.MassFractions,
            BuiltInMaterials.Water.CompositionSource, new Sourced<double>(1.1, BuiltInMaterials.Water.CompositionSource));
        Assert.Same(heavyWater, new PhantomMaterialLibrary([heavyWater]).Resolve("water"));

        AcrCt464.Build().ValidateMaterials(lib);
        BuiltInDefinitions.Phantoms.Get("water-200@1").ValidateMaterials(lib);
        var bad = new PhantomDefinition(1, "bad", 1, "Bad", "", [new PhantomModule("m", [new PhantomRegion("m/x", new SphereSpec(1), "unobtainium", 0)])]);
        var e2 = Assert.Throws<KeyNotFoundException>(() => bad.ValidateMaterials(lib));
        Assert.Contains("'unobtainium'", e2.Message);
        Assert.Contains("'m/x'", e2.Message);
    }

    [Fact]
    public void Placement_transform_offsets_rotates_and_flips()
    {
        Vec3 p = new(1, 2, 3);
        Assert.Equal(new Vec3(1, -2, 3), PhantomPlacement.Default.ToTransform().TransformPoint(p)); // HFS: phantom +y (anterior) is scanner −y
        Vec3 q = new PhantomPlacement(10, 20, 30, 90, PatientOrientation.HeadFirst).ToTransform().TransformPoint(new Vec3(1, 0, 0));
        Assert.Equal(10.0, q.X, 12);
        Assert.Equal(21.0, q.Y, 12);
        Assert.Equal(30.0, q.Z, 12);
        // FFS: LPS is attached to the patient (the phantom), so the patient-frame coordinates are the same as HFS.
        Vec3 f = new PhantomPlacement(0, 0, 0, 0, PatientOrientation.FeetFirst).ToTransform().TransformPoint(p);
        Assert.Equal(1.0, f.X, 12);
        Assert.Equal(-2.0, f.Y, 12);
        Assert.Equal(3.0, f.Z, 12);
    }

    [Fact]
    public void Head_first_supine_puts_the_upper_inserts_anterior_in_the_scanner_frame()
    {
        // ACR module 1: bone at phantom upper right (+x, +y), polyethylene at upper left (−x, +y). In LPS anterior is −y, so with HFS and
        // no offset the bone lands at scanner (+x, −y) (patient's anterior left = display upper right) and polyethylene at (−x, −y).
        PhantomDefinition acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");
        Transform3 hfs = PhantomPlacement.Default.ToTransform();
        Vec3 Centre(string id) => hfs.TransformPoint(acr.AllRegions.Single(r => r.Id == id).Solid.Transform!.TranslationMm);
        Vec3 bone = Centre("m1/insert-bone"), poly = Centre("m1/insert-polyethylene");
        Assert.True(bone.X > 40 && bone.Y < -40, $"bone at {bone}");
        Assert.True(poly.X < -40 && poly.Y < -40, $"polyethylene at {poly}");
        var raster = Raster.CompiledPhantom.Compile(acr, PhantomPlacement.Default);
        Assert.Equal("acr-bone-mimic", raster.Labels[raster.LabelAt(new Vec3(44.3, -44.3, 0))].MaterialKey);
    }

    [Fact]
    public void Feet_first_supine_gives_the_same_patient_frame_image_as_head_first()
    {
        // LPS is the patient's (phantom's) own frame: FFS changes only the PatientPosition tag, so the bone insert is still at scanner
        // (+x, −y), upper right on display, and module 4 stays towards +z.
        PhantomDefinition acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");
        var ffsPlacement = new PhantomPlacement(0, 0, 0, 0, PatientOrientation.FeetFirst);
        Transform3 ffs = ffsPlacement.ToTransform();
        Vec3 boneFfs = ffs.TransformPoint(acr.AllRegions.Single(r => r.Id == "m1/insert-bone").Solid.Transform!.TranslationMm);
        Assert.True(boneFfs.X > 40 && boneFfs.Y < -40, $"bone (FFS) at {boneFfs}");
        var raster = Raster.CompiledPhantom.Compile(acr, ffsPlacement);
        Assert.Equal("acr-bone-mimic", raster.Labels[raster.LabelAt(new Vec3(44.3, -44.3, 0))].MaterialKey);
        Assert.Equal(new Vec3(0, 0, 120), ffs.TransformPoint(new Vec3(0, 0, 120)));
    }
}
