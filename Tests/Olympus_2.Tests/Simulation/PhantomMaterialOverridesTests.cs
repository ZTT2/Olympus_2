using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>phantom-materials.json (D19): cited built-in values only, marked user-entered; a bad file keeps the built-ins.</summary>
public sealed class PhantomMaterialOverridesTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "materials-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private PhantomMaterialOverrideResult LoadWith(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(PhantomMaterialOverrides.FilePath(_folder), json);
        return PhantomMaterialOverrides.Load(_folder);
    }

    [Fact]
    public void A_missing_file_gets_a_commented_template_that_reads_back_as_no_overrides()
    {
        var result = PhantomMaterialOverrides.Load(_folder);
        var text = File.ReadAllText(PhantomMaterialOverrides.FilePath(_folder));
        Assert.StartsWith("// phantom-materials.json", text);
        Assert.Contains("water", text);
        Assert.Empty(result.Overrides);
        Assert.Empty(result.Problems);
        Assert.Same(PhantomMaterialLibrary.BuiltIn, result.Library);

        var again = PhantomMaterialOverrides.Load(_folder);   // the template itself is a valid file
        Assert.Empty(again.Problems);
    }

    [Fact]
    public void A_cited_density_is_replaced_and_marked_user_entered()
    {
        var result = LoadWith("""
                              // a comment is allowed
                              { "Materials": [ { "Key": "water", "DensityGPerCm3": 0.998, "Source": "Measured at 22 C" } ] }
                              """);
        Assert.Empty(result.Problems);
        var water = result.Library.Resolve("water");
        Assert.Equal(0.998, water.DensityGPerCm3.Value);
        Assert.Equal(SourceId.UserEntered, water.DensityGPerCm3.Source);
        Assert.Equal(BuiltInMaterials.Water.CompositionSource, water.CompositionSource);   // not overridden: still cited
        Assert.Contains(PhantomMaterialOverrides.UserEnteredMark, water.VariantName);
        Assert.True(result.IsUserEntered("water"));
        Assert.Equal("Measured at 22 C", result.SourceNotes["water"]);
        Assert.Equal(1.000, PhantomMaterialLibrary.BuiltIn.Resolve("water").DensityGPerCm3.Value);   // built-ins untouched
        Assert.False(string.IsNullOrWhiteSpace(Sources.Get(SourceId.UserEntered).Citation));
    }

    [Fact]
    public void A_composition_is_replaced_when_it_sums_to_one_and_refused_when_it_does_not()
    {
        var good = LoadWith("""{ "Materials": [ { "Key": "pmma", "MassFractions": { "1": 0.08, "6": 0.6, "8": 0.32 } } ] }""");
        Assert.Empty(good.Problems);
        Assert.Equal(SourceId.UserEntered, good.Library.Resolve("pmma").CompositionSource);

        var bad = LoadWith("""{ "Materials": [ { "Key": "pmma", "MassFractions": { "1": 0.5, "6": 0.6 } } ] }""");
        Assert.Contains(bad.Problems, p => p.Contains("pmma") && p.Contains("sum to"));
        Assert.Equal(BuiltInMaterials.Pmma.CompositionSource, bad.Library.Resolve("pmma").CompositionSource);
    }

    [Fact]
    public void Unknown_keys_new_properties_and_assumed_or_fitted_values_are_refused_and_the_rest_applies()
    {
        var result = LoadWith("""
                              { "Materials": [
                                { "Key": "unobtainium", "DensityGPerCm3": 2.0 },
                                { "Key": "water", "SpeedOfSoundMPerS": 1480 },
                                { "Key": "water", "DensityGPerCm3": 1.1 },
                                { "Key": "steel-bb", "DensityGPerCm3": 7.85 },
                                { "Key": "solid-water-ct", "DensityGPerCm3": 1.02 },
                                { "Key": "icru44-muscle", "DensityGPerCm3": -1 },
                                { "Key": "icru44-adipose" },
                                { "Key": "pmma", "DensityGPerCm3": 1.18 }
                              ] }
                              """);
        Assert.Contains(result.Problems, p => p.Contains("no built-in phantom material 'unobtainium'"));
        Assert.Contains(result.Problems, p => p.Contains("SpeedOfSoundMPerS") && p.Contains("can't add one"));
        Assert.Contains(result.Problems, p => p.Contains("listed more than once"));
        Assert.Contains(result.Problems, p => p.Contains("(steel-bb)") && p.Contains("not a cited value"));
        Assert.Contains(result.Problems, p => p.Contains("(solid-water-ct)") && p.Contains("not a cited value"));
        Assert.Contains(result.Problems, p => p.Contains("positive number"));
        Assert.Contains(result.Problems, p => p.Contains("(icru44-adipose) changes nothing"));
        Assert.Equal(new[] { "pmma" }, result.Overrides.Select(m => m.Key));
        Assert.Equal(1.000, result.Library.Resolve("water").DensityGPerCm3.Value);   // the skipped water entry changed nothing
        Assert.Equal(1.18, result.Library.Resolve("pmma").DensityGPerCm3.Value);
    }

    [Theory]
    [InlineData("""{ "Materials": null }""")]
    [InlineData("""{ "Materials": [ { "Key": "water", "MrRelaxation": [ null ] } ] }""")]
    public void A_file_with_JSON_nulls_is_reported_not_thrown(string json)
    {
        var result = LoadWith(json);
        Assert.NotEmpty(result.Problems);
        Assert.Same(PhantomMaterialLibrary.BuiltIn, result.Library);
        Assert.Empty(result.Overrides);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "Materials": [ { "Key": "water", "Densty": 0.9 } ] }""")]   // a misspelt property
    public void A_file_that_cannot_be_read_is_reported_and_the_built_ins_are_used(string json)
    {
        var result = LoadWith(json);
        Assert.Contains(result.Problems, p => p.Contains(PhantomMaterialOverrides.FileName) && p.Contains("built-in phantom materials only"));
        Assert.Same(PhantomMaterialLibrary.BuiltIn, result.Library);
        Assert.Empty(result.Overrides);
    }

    [Fact]
    public void MR_values_can_only_replace_ones_the_built_in_has()
    {
        var result = PhantomMaterialOverrides.Apply(new PhantomMaterialsFile
        {
            Materials = [new PhantomMaterialOverride { Key = "water", MrRelaxation = [new MrRelaxationOverride { FieldStrengthTesla = 1.5, T1Ms = 3000 }] }]
        });
        Assert.Contains(result.Problems, p => p.Contains("no values at 1.5 T"));
        Assert.Empty(result.Overrides);
    }
}
