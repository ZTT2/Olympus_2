using Olympus_2.Models.Simulation;
using Olympus_2.Services.SimRad;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>A study of a real-anatomy phantom (D259): its key names the phantom, and a synthetic study has none.</summary>
public sealed class RealPhantomStudyTests
{
    [Fact]
    public void A_real_phantom_key_names_its_phantom_and_a_synthetic_study_has_none()
    {
        foreach (SimRadRealPhantom real in SimRadVoxelPhantoms.RealPhantoms)
        {
            string key = SimulationRequestMapper.RealPhantomKey(real);
            Assert.StartsWith(SimulationRequestMapper.RealPhantomKeyPrefix, key, StringComparison.Ordinal);
            Assert.Same(real, SimulationRequestMapper.RealPhantomOf(new SimulatedStudy { BuiltInPhantomKey = key }));
        }
        Assert.Null(SimulationRequestMapper.RealPhantomOf(new SimulatedStudy { BuiltInPhantomKey = "acr-ct-464@1" }));
        Assert.Equal((null, null), SimulationRequestMapper.RealPhantom(new SimulatedStudy { BuiltInPhantomKey = "acr-ct-464@1" }));
    }

    [Fact]
    public void A_real_phantom_key_of_an_unknown_version_cannot_be_acquired()
    {
        var study = new SimulatedStudy { BuiltInPhantomKey = SimulationRequestMapper.RealPhantomKeyPrefix + "female-whole-60724-cq6@1" };
        var e = Assert.Throws<InvalidOperationException>(() => SimulationRequestMapper.RealPhantom(study));
        Assert.Equal(SimulationRequestMapper.MissingRealPhantomMessage, e.Message);
    }
}
