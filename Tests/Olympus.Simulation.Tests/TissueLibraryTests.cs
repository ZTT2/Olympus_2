using Olympus.Simulation.Materials;
using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Tests;

/// <summary>The tissue and tracer libraries: every value cited, compositions sound, and the physics they imply plausible.</summary>
public class TissueLibraryTests
{
    private static readonly TissueLibrary Tissues = TissueLibrary.BuiltIn;
    private static readonly CrossSectionTables Tables = CrossSectionTables.Load();

    [Fact]
    public void Library_loads_and_has_no_problems()
    {
        Assert.Equal("tissue-library@1", Tissues.KeyAtVersion);
        Assert.True(Tissues.Tissues.Count >= 55, $"Only {Tissues.Tissues.Count} tissue classes.");
        Assert.Empty(Tissues.Problems());
    }

    [Theory]
    [InlineData("air")]
    [InlineData("adipose")]
    [InlineData("muscle-skeletal")]
    [InlineData("liver")]
    [InlineData("lung")]
    [InlineData("bone-cortical")]
    [InlineData("brain-grey")]
    [InlineData("brain-white")]
    [InlineData("blood-arterial")]
    [InlineData("kidney-cortex")]
    public void Core_tissue_classes_exist(string key) => Assert.True(Tissues.Contains(key), key);

    [Fact]
    public void Every_proxy_names_another_tissue_class()
    {
        foreach (TissueClass t in Tissues.Tissues)
            foreach (var (name, v) in TissueLibrary.Values(t))
                if (v.Basis == TissueValueBasis.Proxy)
                {
                    Assert.False(string.IsNullOrEmpty(v.ProxyOf), $"{t.Key}.{name} is a proxy of nothing.");
                    Assert.NotEqual(t.Key, v.ProxyOf);
                }
    }

    [Theory]
    // Relative electron densities of the ICRU/ICRP compositions: soft tissue ~1.03-1.07, lung scales with its 0.38 g/cm³,
    // cortical bone ~1.7-1.8 (Schneider et al. 2000 range for ICRU 44/46 tissues).
    [InlineData("adipose", 0.92, 0.98)]
    [InlineData("muscle-skeletal", 1.02, 1.06)]
    [InlineData("liver", 1.03, 1.07)]
    [InlineData("lung", 0.30, 0.45)]
    [InlineData("bone-cortical", 1.65, 1.85)]
    public void Relative_electron_density_is_in_the_expected_range(string key, double lo, double hi)
    {
        double red = Tissues.Get(key).RelativeElectronDensity(Tables);
        Assert.InRange(red, lo, hi);
    }

    [Theory]
    // CT numbers at 70 keV (a typical 120 kVp effective energy) from composition and density alone: textbook ranges.
    [InlineData("adipose", -130, -70)]
    [InlineData("muscle-skeletal", 20, 70)]
    [InlineData("liver", 30, 80)]
    [InlineData("blood-arterial", 25, 70)]
    [InlineData("lung", -720, -540)]
    [InlineData("bone-cortical", 1000, 2200)]
    [InlineData("air", -1001, -990)]
    public void Ct_number_at_70_keV_is_in_the_textbook_range(string key, double lo, double hi)
    {
        PhantomMaterial m = Tissues.Get(key).ToPhantomMaterial(Tissues.Version);
        double mu = MaterialMixing.LinearAttenuationPerCm(m, 70.0);
        double water = MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, 70.0);
        double hu = 1000.0 * (mu - water) / water;
        Assert.InRange(hu, lo, hi);
    }

    [Fact]
    public void Microvascular_blood_volume_stays_below_a_physiological_ceiling()
    {
        // BloodVolumeFraction is capillary and small-vessel blood only (large vessels are their own structures). The most vascular
        // normal tissue, renal cortex, measures about 0.42 ml/ml on CT perfusion (Cai 2015, wide spread); everything else is lower.
        // The ICRP 89 regional values (up to 0.56, large vessels included) belong in RegionalBloodVolumeMl; this keeps them out.
        foreach (TissueClass t in Tissues.Tissues.Where(t => !t.Key.StartsWith("blood-", StringComparison.Ordinal)))
            if (t.Perfusion?.BloodVolumeFraction is { } bv)
                Assert.True(bv.Value is >= 0.0 and <= 0.45, $"{t.Key}: microvascular blood volume {bv.Value} ml/ml.");
    }

    [Fact]
    public void Tissue_classes_become_phantom_materials_with_unique_keys()
    {
        IReadOnlyList<PhantomMaterial> materials = Tissues.AsPhantomMaterials();
        Assert.Equal(materials.Count, materials.Select(m => m.Key).Distinct().Count());
        var library = new PhantomMaterialLibrary(materials);
        Assert.Equal(SourceId.TissueLibrary, library.Resolve("tissue-liver").CompositionSource);
        Assert.NotNull(Sources.Get(SourceId.TissueLibrary));
    }

    [Fact]
    public void Acoustic_impedance_is_density_times_speed()
    {
        var a = new TissueAcoustic(V(1570), V(1.06), V(0.5), V(1.1), null, null, null);
        Assert.Equal(1.6642, a.ImpedanceMRayl!.Value, 4);
        Assert.Equal(0.5 * Math.Pow(5, 1.1), a.AttenuationDbPerCm(5)!.Value, 9);
    }

    [Fact]
    public void Tracer_library_loads_and_its_regions_name_tissue_classes()
    {
        TracerLibrary tracers = TracerLibrary.BuiltIn;
        Assert.True(tracers.Tracers.Count >= 12, $"Only {tracers.Tracers.Count} tracers.");
        Assert.Empty(tracers.Problems(Tissues));
        Assert.NotEmpty(tracers.Get("f18-fdg").Regions);
    }

    [Fact]
    public void Region_activity_follows_uptake_retention_and_decay()
    {
        // F = 0.5, instant uptake, half retained forever and half with T = 2 h, physical half-life 6 h.
        var region = new TracerRegion("test", ["liver"], V(0.5), null, [new RetentionTerm(0.5, null, true), new RetentionTerm(0.5, 2.0)]);
        Assert.Equal(0.5, region.ActivityFraction(0, 6.0), 12);
        // t = 6 h: retained = 0.5 + 0.5 * 2^-3 = 0.5625; decay = 0.5 -> 0.5 * 0.5625 * 0.5 = 0.140625.
        Assert.Equal(0.140625, region.ActivityFraction(6.0, 6.0), 12);
        // With a 1 h uptake half-time, half the uptake has happened at 1 h.
        var slow = region with { UptakeHalfTimeH = 1.0, Retention = [] };
        Assert.Equal(0.5 * 0.5 * Math.Pow(0.5, 1.0 / 6.0), slow.ActivityFraction(1.0, 6.0), 12);
    }

    private static TissueValue V(double value) => new(value, "test", "", TissueValueBasis.Measured);
}
