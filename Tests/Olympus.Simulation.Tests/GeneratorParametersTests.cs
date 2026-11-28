using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Generators;

namespace Olympus.Simulation.Tests;

/// <summary>Step 6.8: the generator parameters of the built-in synthetic phantoms (defaults rebuild the built-in; changed values; checks).</summary>
public class GeneratorParametersTests
{
    private static readonly PhantomMaterialLibrary Materials = PhantomMaterialLibrary.BuiltIn;

    [Fact]
    public void Every_built_in_phantom_has_parameters_and_their_defaults_rebuild_its_regions()
    {
        var keys = BuiltInDefinitions.Phantoms.KeysAtVersion.Select(k => k.Split('@')[0]).Distinct().ToList();
        Assert.Equal(keys.Order(), ParametricPhantoms.All.Select(p => p.BuiltIn.Key).Order());
        foreach (ParametricPhantom model in ParametricPhantoms.All)
        {
            PhantomDefinition copy = model.Build(model.Defaults, "Copy", Materials);
            Assert.Equal(model.BuiltIn.Modules.Count, copy.Modules.Count);
            for (int m = 0; m < copy.Modules.Count; m++) Assert.Equal(model.BuiltIn.Modules[m].Regions, copy.Modules[m].Regions);
            Assert.Equal(model.BuiltIn.WorldMaterialKey, copy.WorldMaterialKey);
            Assert.Equal(model.BuiltIn.Key + ParametricPhantom.CopyKeySuffix, copy.Key);
            Assert.Contains("No generator parameter changed", copy.Description);
            Assert.Empty(model.Problems(model.Defaults, Materials));
        }
    }

    [Fact]
    public void Changed_ACR_parameters_change_the_regions_and_the_copy_keeps_its_recipe_through_JSON()
    {
        var model = ParametricPhantoms.For("acr-ct-464@1")!;
        var values = new Dictionary<string, string>(model.Defaults)
        {
            ["insertDiameterMm"] = "30",
            ["boneInsert"] = BuiltInMaterials.CorticalBone.Key,
            ["rodDensityScale"] = "1.02",
            ["barFrequencies"] = "13, 11, 9, 8, 7, 6, 5, 4",
        };
        PhantomDefinition copy = model.Build(values, "ACR wide inserts", Materials);

        var bone = copy.AllRegions.Single(r => r.Id == "m1/insert-bone");
        Assert.Equal(BuiltInMaterials.CorticalBone.Key, bone.MaterialKey);
        Assert.Equal(30.0, bone.MinFeatureMm);
        Assert.All(copy.AllRegions.Where(r => r.Id.StartsWith("m2/rod-", StringComparison.Ordinal)), r => Assert.Equal(1.02, r.DensityScale));
        Assert.Contains(copy.AllRegions, r => r.Id == "m4/bars-13lpcm");
        Assert.DoesNotContain(copy.AllRegions, r => r.Id == "m4/bars-12lpcm");
        Assert.Contains("Insert diameter 30 mm", copy.Description);

        PhantomDefinition back = PhantomJson.Read(PhantomJson.Write(copy));
        Assert.Equal("acr-ct-464@1", back.Generator!.BasedOn);
        Assert.Equal("30", back.Generator.Values["insertDiameterMm"]);
        Assert.Same(model, ParametricPhantoms.For(back));
    }

    [Theory]
    [InlineData("insertDiameterMm", "abc", "Insert diameter must be a number from 5 to 40 mm.")]
    [InlineData("insertDiameterMm", "41", "Insert diameter must be a number from 5 to 40 mm.")]
    [InlineData("rodDiametersMm", "2, 3, 4", "Rod diameters: enter 5 numbers separated by commas, each from 1 to 6 mm.")]
    [InlineData("rodDiametersMm", "2, 2, 4, 5, 6", "Rod diameters: the values must all be different.")]
    [InlineData("barFrequencies", "12, 10, 9, 8, 7, 6, 5, 40", "Bar frequencies: each value must be from 2 to 20 lp/cm.")]
    [InlineData("airInsert", "no-such-material", "Choose a phantom material for Insert at 4:30 (air).")]
    public void A_bad_value_is_refused_with_a_sentence_that_names_the_field_and_its_range(string id, string value, string message)
    {
        var model = ParametricPhantoms.For("acr-ct-464")!;
        var values = new Dictionary<string, string>(model.Defaults) { [id] = value };
        Assert.Equal([message], model.Problems(values, Materials));
        var e = Assert.Throws<ArgumentException>(() => model.Build(values, "Bad", Materials));
        Assert.StartsWith(message, e.Message);
    }

    /// <summary>A11-08: two frequencies that print as the same region id ("0.###") must be refused by the form, not throw from Build.</summary>
    [Fact]
    public void Values_that_would_make_the_same_region_id_are_refused_by_the_form()
    {
        var model = ParametricPhantoms.For("acr-ct-464")!;
        var values = new Dictionary<string, string>(model.Defaults) { ["barFrequencies"] = "12, 10, 10.0001, 8, 7, 6, 5, 4" };
        Assert.Equal(["Bar frequencies: the values must all be different."], model.Problems(values, Materials));
    }

    /// <summary>A11-09: a hole as wide as twice the 10 mm wall depth has its edge on the phantom surface (no PMMA left around it).</summary>
    [Fact]
    public void The_cylinder_hole_diameter_range_keeps_PMMA_around_the_peripheral_holes()
    {
        var model = ParametricPhantoms.For("ctdi-16")!;
        var values = new Dictionary<string, string>(model.Defaults) { ["holeDiameterMm"] = "20" };
        Assert.NotEmpty(model.Problems(values, Materials));
    }

    [Fact]
    public void A_built_in_phantom_JSON_does_not_change_because_of_the_recipe_property()
    {
        foreach (var key in BuiltInDefinitions.Phantoms.KeysAtVersion)
        {
            PhantomDefinition p = BuiltInDefinitions.Phantoms.Get(key);
            Assert.Null(p.Generator);
            Assert.DoesNotContain("\"generator\"", PhantomJson.Write(p));
        }
    }

    [Fact]
    public void The_water_cylinder_takes_its_diameter_length_and_material()
    {
        var model = ParametricPhantoms.For(ParametricPhantoms.WaterKey)!;
        var values = new Dictionary<string, string>(model.Defaults) { ["diameterMm"] = "320", ["lengthMm"] = "150", ["material"] = BuiltInMaterials.Pmma.Key };
        PhantomDefinition copy = model.Build(values, "PMMA 320", Materials);
        var body = (CylinderSpec)copy.AllRegions.Single().Solid;
        Assert.Equal(160.0, body.RadiusXMm);
        Assert.Equal(150.0, body.LengthMm);
        Assert.Equal(BuiltInMaterials.Pmma.Key, copy.AllRegions.Single().MaterialKey);
    }
}
