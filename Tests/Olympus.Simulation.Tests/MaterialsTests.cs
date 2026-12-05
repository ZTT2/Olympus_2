using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Tests;

/// <summary>Step 2.5: phantom materials and mixing rules, each rule checked against hand calculations.</summary>
public class MaterialsTests
{
    private static readonly CrossSectionTables Tables = CrossSectionTables.Load();

    // Hand calculation from the XCOM 3.1 tables at 60 keV (barns/atom x 0.60221367 / A):
    // H: (1.280e-3 + 0.5444 + 9.455e-6) / 1.00794 -> 0.326033 cm²/g; O: (0.4138 + 4.207 + 0.4465) / 15.9994 -> 0.190732 cm²/g.
    private const double H60 = 0.326033;
    private const double O60 = 0.190732;

    [Fact]
    public void Water_linear_attenuation_at_60_keV_matches_xcom()
    {
        // XCOM, water, 60 keV, total with coherent: 0.2059 cm²/g; at 1.000 g/cm³ that is 0.2059 1/cm.
        double mu = MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, 60.0);
        Assert.Equal(0.2059, mu, 0.01 * 0.2059);
    }

    [Fact]
    public void Mixture_mass_attenuation_is_the_mass_weighted_sum()
    {
        // Pure oxygen.
        Assert.Equal(O60, MaterialMixing.MassAttenuation(new Dictionary<int, double> { [8] = 1.0 }, 60.0, Tables), 2e-6);
        // Water: 0.111898 x 0.326033 + 0.888102 x 0.190732 = 0.205872.
        Assert.Equal(0.205872, MaterialMixing.MassAttenuation(BuiltInMaterials.Water.MassFractions, 60.0, Tables), 2e-6);
        // 50/50 by mass: (0.326033 + 0.190732) / 2 = 0.258383.
        Assert.Equal(0.258383, MaterialMixing.MassAttenuation(new Dictionary<int, double> { [1] = 0.5, [8] = 0.5 }, 60.0, Tables), 2e-6);
        Assert.Equal(0.5 * H60 + 0.5 * O60, 0.258383, 1e-6);
    }

    [Fact]
    public void Linear_attenuation_is_mass_attenuation_times_density()
    {
        Assert.Equal(0.2380, MaterialMixing.LinearAttenuationPerCm(0.2, 1.19), 12);
        double pmma = MaterialMixing.MassAttenuation(BuiltInMaterials.Pmma, 60.0);
        Assert.Equal(pmma * 1.19, MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Pmma, 60.0), 12);
    }

    [Fact]
    public void Electron_density_of_water_and_pmma()
    {
        // Water: 6.02214076e23 x (0.111898 x 1/1.00794 + 0.888102 x 8/15.9994) = 3.3428e23 e/cm³.
        Assert.Equal(3.343e23, MaterialMixing.ElectronDensityPerCm3(BuiltInMaterials.Water, Tables), 0.001 * 3.343e23);
        Assert.Equal(1.0, MaterialMixing.RelativeElectronDensity(BuiltInMaterials.Water, Tables), 12);
        // PMMA: 1.19 x N_A x (0.080541/1.00794 + 0.599846 x 6/12.011 + 0.319613 x 8/15.9994) = 3.8653e23; / 3.3428e23 = 1.15631.
        Assert.Equal(3.8653e23, MaterialMixing.ElectronDensityPerCm3(BuiltInMaterials.Pmma, Tables), 0.0001 * 3.8653e23);
        Assert.Equal(1.15631, MaterialMixing.RelativeElectronDensity(BuiltInMaterials.Pmma, Tables), 1e-5);
    }

    [Fact]
    public void Mr_partial_volume_sums_signals()
    {
        Assert.Equal(170.0, MaterialMixing.PartialVolumeSignal([(0.3, 100.0), (0.7, 200.0)]), 12);
        Assert.Equal(2.0, MaterialMixing.PartialVolumeSignal([(0.5, 1.0), (0.25, 2.0), (0.25, 4.0)]), 12);
        Assert.Throws<ArgumentException>(() => MaterialMixing.PartialVolumeSignal([(0.5, 1.0), (0.4, 2.0)]));
    }

    [Fact]
    public void Mixture_relaxation_averages_rates_not_times()
    {
        // 1 / (0.5/1000 + 0.5/100) = 181.818 ms, not the 550 ms average of the times.
        Assert.Equal(181.818182, MaterialMixing.MixtureRelaxationTimeMs([(0.5, 1000.0), (0.5, 100.0)]), 1e-5);
        // 1 / (0.25/400 + 0.75/1200) = 800 ms.
        Assert.Equal(800.0, MaterialMixing.MixtureRelaxationTimeMs([(0.25, 400.0), (0.75, 1200.0)]), 1e-9);
        Assert.Throws<ArgumentOutOfRangeException>(() => MaterialMixing.MixtureRelaxationTimeMs([(1.0, 0.0)]));
    }

    [Fact]
    public void Speed_of_sound_along_a_path_adds_travel_times()
    {
        // 1 / (0.5/1540 + 0.5/1450) = 1493.6455 m/s.
        Assert.Equal(1493.6455, MaterialMixing.PathSpeedOfSound([(0.5, 1540.0), (0.5, 1450.0)]), 1e-4);
        // 1 / (0.2/4080 + 0.8/1540) = 1759.0146 m/s.
        Assert.Equal(1759.0146, MaterialMixing.PathSpeedOfSound([(0.2, 4080.0), (0.8, 1540.0)]), 1e-4);
    }

    [Fact]
    public void Missing_properties_are_listed_never_guessed()
    {
        var water = BuiltInMaterials.Water;
        Assert.Empty(water.MissingProperties(Modality.XRay));
        Assert.Equal([MaterialProperty.T1, MaterialProperty.T2], water.MissingProperties(Modality.MagneticResonance));
        Assert.Equal([MaterialProperty.SpeedOfSound, MaterialProperty.AcousticAttenuation, MaterialProperty.AcousticDensity],
            water.MissingProperties(Modality.Ultrasound));
        var partial = new PhantomMaterial("test-gel", "Test gel", "", new Dictionary<int, double> { [1] = 0.111898, [8] = 0.888102 },
            SourceId.NistXrayMassCoefTable2, new Sourced<double>(1.0, SourceId.NistXrayMassCoefTable2),
            [new MrRelaxation(1.5, new Sourced<double>(1000.0, SourceId.NistXrayMassCoefTable2), null)]);
        Assert.Equal([MaterialProperty.T2], partial.MissingProperties(Modality.MagneticResonance));
    }

    [Fact]
    public void Built_in_materials_are_complete_and_cited()
    {
        Assert.Equal(14, BuiltInMaterials.All.Count); // + PVC and radiopaque PVC for tubes (D237), copper for leads and snaps (D247)
        Assert.Equal(BuiltInMaterials.All.Count, BuiltInMaterials.All.Select(m => m.Key).Distinct().Count());
        foreach (var m in BuiltInMaterials.All)
        {
            Assert.Equal(1.0, m.MassFractions.Values.Sum(), 1e-6);
            Assert.Equal(m.CompositionSource, m.DensityGPerCm3.Source);
            Assert.True(Sources.Get(m.CompositionSource).Shipped);
            Assert.True(MaterialMixing.MassAttenuation(m, 60.0) > 0.0);
        }
        Assert.Equal(0.94, BuiltInMaterials.Polyethylene.DensityGPerCm3.Value);
        Assert.Equal(SourceId.NistEstarComposition, BuiltInMaterials.Polyethylene.CompositionSource);
        Assert.Same(BuiltInMaterials.Muscle, BuiltInMaterials.Find("icru44-muscle"));
        Assert.True(MaterialMixing.RelativeElectronDensity(BuiltInMaterials.CorticalBone, Tables) > 1.6);
    }

    [Fact]
    public void A_composition_that_does_not_sum_to_one_is_rejected()
    {
        var density = new Sourced<double>(1.0, SourceId.NistXrayMassCoefTable2);
        Assert.Throws<ArgumentException>(() =>
            new PhantomMaterial("bad", "Bad", "", new Dictionary<int, double> { [1] = 0.2, [8] = 0.79 }, SourceId.NistXrayMassCoefTable2, density));
        Assert.Throws<ArgumentException>(() =>
            new PhantomMaterial("Bad Key", "Bad", "", new Dictionary<int, double> { [8] = 1.0 }, SourceId.NistXrayMassCoefTable2, density));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PhantomMaterial("bad", "Bad", "", new Dictionary<int, double> { [8] = 1.0 }, SourceId.NistXrayMassCoefTable2,
                new Sourced<double>(0.0, SourceId.NistXrayMassCoefTable2)));
    }
}
