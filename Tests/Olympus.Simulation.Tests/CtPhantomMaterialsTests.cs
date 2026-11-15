using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Tests;

/// <summary>Step 2.8b: CT phantom materials (cited, stoichiometric or assumed; fit flags for the materials fitted in Phase 3).</summary>
public class CtPhantomMaterialsTests
{
    [Fact]
    public void Every_material_sums_to_one_and_has_a_cited_source()
    {
        Assert.Equal(9, CtPhantomMaterials.All.Count);
        foreach (PhantomMaterial m in CtPhantomMaterials.All)
        {
            Assert.Equal(1.0, m.MassFractions.Values.Sum(), 1e-9);
            Assert.False(string.IsNullOrWhiteSpace(Sources.Get(m.CompositionSource).Citation));
            Assert.False(string.IsNullOrWhiteSpace(Sources.Get(m.DensityGPerCm3.Source).Citation));
            Assert.True(MaterialMixing.MassAttenuation(m, 60.0) > 0.0);
            Assert.True(PhantomMaterialLibrary.BuiltIn.Contains(m.Key));
        }
        var keys = BuiltInMaterials.All.Concat(CtPhantomMaterials.All).Select(m => m.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void Vendor_materials_wait_for_their_fit_at_120_kV()
    {
        PhantomMaterial[] toFit = [CtPhantomMaterials.SolidWater, CtPhantomMaterials.BoneMimic, CtPhantomMaterials.AcrModule2Background, CtPhantomMaterials.AcrModule2Rod];
        Assert.All(toFit, m =>
        {
            Assert.True(m.NeedsFit);
            Assert.False(m.Fit!.IsFitted);
            Assert.Equal(SourceId.AssumedStartingValue, m.DensityGPerCm3.Source);
        });
        Assert.Equal(toFit.Select(m => m.Key).Order(), CtPhantomMaterials.All.Where(m => m.NeedsFit).Select(m => m.Key).Order());
        Assert.Null(BuiltInMaterials.Water.Fit);
    }

    [Fact]
    public void Bone_mimic_is_hydroxyapatite_in_epoxy_not_ptfe()
    {
        PhantomMaterial bone = CtPhantomMaterials.BoneMimic;
        Assert.InRange(bone.DensityGPerCm3.Value, 1.5, 1.6);
        Assert.False(bone.MassFractions.ContainsKey(9)); // no fluorine
        // Ca in Ca10(PO4)6(OH)2 with XCOM weights: 10 x 40.078 / 1004.6229 = 0.398936; times 40 % = 0.159575.
        Assert.Equal(0.159575, bone.MassFractions[20], 1e-6);
        Assert.True(bone.MassFractions[15] > 0.07);
    }

    [Fact]
    public void Stoichiometric_materials_match_hand_calculations()
    {
        // WC with XCOM weights: 183.85 / (183.85 + 12.011) = 0.938676.
        Assert.Equal(0.938676, CtPhantomMaterials.TungstenCarbide.MassFractions[74], 1e-6);
        Assert.Equal(15.6, CtPhantomMaterials.TungstenCarbide.DensityGPerCm3.Value);
        // (C2H4)n: 2 x 12.011 / (2 x 12.011 + 4 x 1.00794) = 0.856285; NIST ESTAR lists 0.856289 (its own atomic weights).
        Assert.Equal(0.856285, CtPhantomMaterials.Ldpe.MassFractions[6], 1e-6);
        Assert.Equal(BuiltInMaterials.Polyethylene.MassFractions[6], CtPhantomMaterials.Ldpe.MassFractions[6], 1e-5);
        Assert.Equal(2.70, CtPhantomMaterials.Aluminium6061.DensityGPerCm3.Value);
        Assert.Equal(0.9793, CtPhantomMaterials.Aluminium6061.MassFractions[13], 1e-9);
    }

    [Fact]
    public void Module_2_rods_start_six_hu_above_the_background()
    {
        // Same water composition, so a density ratio of 1.006 is +6 HU: 1.096 vs 1.090 g/cm³.
        Assert.Equal(1.090, CtPhantomMaterials.AcrModule2Background.DensityGPerCm3.Value, 9);
        Assert.Equal(1.096, CtPhantomMaterials.AcrModule2Rod.DensityGPerCm3.Value, 9);
        Assert.Equal(BuiltInMaterials.Water.MassFractions, CtPhantomMaterials.AcrModule2Rod.MassFractions);
    }
}
