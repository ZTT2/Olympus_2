using Olympus_2.Models.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>Reading a simulated unit's physics defaults from stored JSON (characterisation; A06-11, a member the JSON lacks reads as false/Off, is listed for the user and not fixed).</summary>
public class SimulatedUnitPhysicsTests
{
    [Fact]
    public void A_complete_json_round_trips()
    {
        var physics = new SimulatedUnitPhysics(ScatterModel.Kernel, ScatterCorrection: false, BoneCorrection: true, Noise: false);
        Assert.Equal(physics, SimulatedUnitPhysics.FromJson(physics.ToJson()));
    }

    [Fact]
    public void Empty_or_unreadable_json_gives_the_defaults()
    {
        Assert.Equal(SimulatedUnitPhysics.Default, SimulatedUnitPhysics.FromJson(null));
        Assert.Equal(SimulatedUnitPhysics.Default, SimulatedUnitPhysics.FromJson("{}"));
        Assert.Equal(SimulatedUnitPhysics.Default, SimulatedUnitPhysics.FromJson("not json"));
    }
}
