using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// WP-23 (Studies list): a row's detail line is the first two parts of the study's recipe line, "phantom · simulated unit". The
/// line is built without the recipe's set-up parts now; these tests pin that it reads the same for every kind of snapshot.
/// </summary>
public class StudyDetailLineTests
{
    private static SimulatedStudy With(string? phantomJson, string? phantomKey, string? unitJson, string? unitKey) => new()
    {
        Name = "Study", PhantomSnapshotJson = phantomJson ?? "{}", BuiltInPhantomKey = phantomKey, UnitSnapshotJson = unitJson ?? "{}",
        BuiltInUnitKey = unitKey, Seed = 1
    };

    private static void AssertDetail(string expected, SimulatedStudy study)
    {
        var recipe = StudyStates.RecipeOf(study);
        Assert.Equal($"{recipe[0].Text} · {recipe[1].Text}", StudyStates.DetailOf(study));
        Assert.Equal(expected, StudyStates.DetailOf(study));
    }

    [Fact]
    public void A_study_names_its_phantom_and_unit_from_their_full_snapshots()
    {
        var phantom = PhantomJson.Write(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"));
        var unit = SimulatedUnitJson.Write(BuiltInDefinitions.Units.Get("generic-ct-64@1"));

        AssertDetail("ACR-style CT phantom (464 geometry) · Generic 64-slice CT", With(phantom, "acr-ct-464@1", unit, "generic-ct-64@1"));
        AssertDetail("ACR-style CT phantom (464 geometry) · Generic 64-slice CT", With(phantom, null, unit, null));
    }

    [Fact]
    public void Snapshots_without_a_name_fall_back_to_the_built_in_keys_then_to_the_generic_words()
    {
        AssertDetail("acr-ct-464@1 · generic-ct-64@1", With("{\"p\":1}", "acr-ct-464@1", "{\"u\":1}", "generic-ct-64@1"));
        AssertDetail("Synthetic phantom · Simulated unit", With("not json", null, "[1]", null));
        AssertDetail("Synthetic phantom · Simulated unit", With("{\"name\":\"\"}", null, "{\"name\":3}", null));
        AssertDetail("Mine · Their unit", With("{\"Name\":\"Mine\",\"x\":[1,2]}", "acr-ct-464@1", "{\"name\":\"Their unit\"}", "generic-ct-64@1"));
        AssertDetail("acr-ct-464@1 · generic-ct-64@1", With("{\"name\":\"Broken\"", "acr-ct-464@1", "", "generic-ct-64@1"));
    }
}
