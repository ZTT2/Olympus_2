using Olympus_2.Models.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>Reading a simulated unit's physics defaults from stored JSON; a member the JSON lacks takes the default (WP-70, A06-11).</summary>
public class SimulatedUnitPhysicsTests
{
    [Fact]
    public void A_complete_json_round_trips()
    {
        var physics = new SimulatedUnitPhysics(ScatterModel.Kernel, ScatterCorrection: false, BoneCorrection: true, Noise: false);
        Assert.Equal(physics, SimulatedUnitPhysics.FromJson(physics.ToJson()));
    }

    [Theory]
    [InlineData("""{"scatter":"kernel"}""", ScatterModel.Kernel, true, true, true)]
    [InlineData("""{"scatterCorrection":false,"boneCorrection":false,"noise":false}""", ScatterModel.MonteCarlo, false, false, false)]
    [InlineData("""{"scatter":"off","noise":false}""", ScatterModel.Off, true, true, false)]
    public void A_member_missing_from_the_json_takes_the_default(string json, ScatterModel scatter, bool scatterCorrection, bool bone, bool noise)
    {
        Assert.Equal(new SimulatedUnitPhysics(scatter, scatterCorrection, bone, noise), SimulatedUnitPhysics.FromJson(json));
    }

    [Fact]
    public void A_complete_row_with_everything_off_reads_as_stored()
    {
        const string json = """{"scatter":"off","scatterCorrection":false,"boneCorrection":false,"noise":false}""";
        var physics = new SimulatedUnitPhysics(ScatterModel.Off, ScatterCorrection: false, BoneCorrection: false, Noise: false);

        Assert.Equal(json, physics.ToJson());   // the stored text, which the cache keys come from, is unchanged
        Assert.Equal(physics, SimulatedUnitPhysics.FromJson(json));
        Assert.Equal(SimulatedUnitPhysics.Default, SimulatedUnitPhysics.FromJson(SimulatedUnitPhysics.Default.ToJson()));
    }

    [Fact]
    public void Empty_or_unreadable_json_gives_the_defaults()
    {
        Assert.Equal(SimulatedUnitPhysics.Default, SimulatedUnitPhysics.FromJson(null));
        Assert.Equal(SimulatedUnitPhysics.Default, SimulatedUnitPhysics.FromJson("{}"));
        Assert.Equal(SimulatedUnitPhysics.Default, SimulatedUnitPhysics.FromJson("not json"));
    }
}
