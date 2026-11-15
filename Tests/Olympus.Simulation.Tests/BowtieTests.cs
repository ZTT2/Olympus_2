using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>Step 3.1b (fast checks): bowtie profiles of the generic unit and its per-channel spectra.</summary>
public class BowtieTests
{
    private static readonly SimulatedUnitDefinition Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");

    [Theory]
    [InlineData("body", 320.0, 3.5, 14.0)]
    [InlineData("head", 160.0, 2.0, 4.5)]
    public void Profile_compensates_the_water_cylinder_up_to_the_cap(string name, double diameterMm, double centreMm, double capMm)
    {
        var profile = new BowtieProfile(Unit.Ct!.Bowtie(name), Unit.Ct.Geometry.SourceToIsocentreMm);
        Assert.Equal(diameterMm, profile.WaterChordMm(0.0), 9);
        Assert.Equal(centreMm, profile.ThicknessMm(0.0), 12);
        Assert.Same(FilterMaterials.Aluminium, profile.Material);
        // k = mu_water/mu_Al at 60 keV.
        double k = MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, 60) / MaterialMixing.LinearAttenuationPerCm(FilterMaterials.Aluminium, 60);
        Assert.Equal(k, profile.WaterToFilterFactor, 12);
        double constant = profile.ThicknessMm(0.0) + k * profile.WaterChordMm(0.0);
        for (double deg = 0.0; deg <= 26.0; deg += 0.25)
        {
            double g = deg * Math.PI / 180.0;
            double t = profile.ThicknessMm(g);
            Assert.InRange(t, centreMm, capMm);
            Assert.Equal(profile.ThicknessMm(-g), t, 12); // symmetric
            if (t < capMm) Assert.Equal(constant, t + k * profile.WaterChordMm(g), 9); // water + bowtie constant until the cap
        }
        Assert.Equal(capMm, profile.ThicknessMm(26.0 * Math.PI / 180.0), 12); // the fan edge is at the cap
    }

    [Fact]
    public void Channel_spectra_harden_towards_the_fan_edge()
    {
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        Assert.Equal("body", beam.Bowtie.Spec.Name);
        XraySpectrum centre = beam.ChannelSpectrum(Unit.Ct!.Detector.Channels / 2);
        XraySpectrum edge = beam.ChannelSpectrum(0);
        Assert.True(edge.MeanEnergyKeV > centre.MeanEnergyKeV);
        Assert.True(edge.TotalFluence < centre.TotalFluence);
        Assert.Same(edge, beam.ChannelSpectrum(0)); // cached
        // Isocentre beam = before-bowtie beam through the body bowtie's 3.5 mm Al centre.
        Assert.Equal(beam.BeforeBowtie.Filter(FilterMaterials.Aluminium, 3.5).Fluence, beam.AtIsocentre.Fluence);
    }
}
