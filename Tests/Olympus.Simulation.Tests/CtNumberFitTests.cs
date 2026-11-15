using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

/// <summary>Step 2.8b remainder: the fitted ACR densities meet their reference-spectrum CT-number targets, and the fit reproduces them.</summary>
public class CtNumberFitTests
{
    /// <summary>Allowed difference between the committed bone mimic's HU(80)/HU(140) and the fitted ratio.</summary>
    private const double RatioTolerance = 0.005;

    [Fact]
    public void Fitted_densities_meet_their_120_kV_targets()
    {
        Assert.InRange(CtNumberReference.Hu(CtPhantomMaterials.SolidWater, 120), -1.0, 1.0);
        double background = CtNumberReference.Hu(CtPhantomMaterials.AcrModule2Background, 120);
        Assert.Equal(90.0, background, 1e-6);
        Assert.InRange(CtNumberReference.Hu(CtPhantomMaterials.AcrModule2Rod, 120) - background, 5.9, 6.1);
        double bone120 = CtNumberReference.Hu(CtPhantomMaterials.BoneMimic, 120);
        Assert.InRange(bone120, 945.0, 965.0);
        double ratio = CtNumberReference.Hu(CtPhantomMaterials.BoneMimic, 80) / CtNumberReference.Hu(CtPhantomMaterials.BoneMimic, 140);
        // The committed material reproduces the fit's own 80/140 ratio to ±0.005 (a ±15 % band around the target would never fail).
        BoneMimicFit fit = CtNumberFit.FitBoneMimic(CtPhantomMaterials.BoneMimicTargetHu, CtPhantomMaterials.BoneMimicTargetRatio80To140,
            0.30, 0.50, 0.001, 1.5, 1.6)!;
        Assert.InRange(ratio, fit.Ratio80To140 - RatioTolerance, fit.Ratio80To140 + RatioTolerance);
        Assert.InRange(CtPhantomMaterials.BoneMimicHydroxyapatiteFraction, 0.30, 0.50);
        Assert.InRange(CtPhantomMaterials.BoneMimicDensity, 1.5, 1.6);
    }

    [Fact]
    public void The_fit_reproduces_the_committed_constants()
    {
        BoneMimicFit? bone = CtNumberFit.FitBoneMimic(CtPhantomMaterials.BoneMimicTargetHu, CtPhantomMaterials.BoneMimicTargetRatio80To140,
            0.30, 0.50, 0.001, 1.5, 1.6);
        Assert.NotNull(bone);
        Assert.Equal(CtPhantomMaterials.BoneMimicHydroxyapatiteFraction, bone.HydroxyapatiteFraction, 1e-9);
        Assert.Equal(CtPhantomMaterials.BoneMimicDensity, bone.DensityGPerCm3, 1e-4);
        double solid = CtNumberFit.DensityForHu(CtPhantomMaterials.SolidWater.MassFractions, 0.0, CtNumberReference.Spectrum(120));
        Assert.Equal(CtPhantomMaterials.SolidWaterDensity, solid, 1e-4);
    }

    [Fact]
    public void Reference_spectrum_is_the_unit_beam_hardened_by_100_mm_of_water()
    {
        var unit = Olympus.Simulation.Phantoms.BuiltInDefinitions.Units.Get(CtNumberReference.UnitKeyAtVersion);
        var expected = CtBeam.ForUnit(unit, 120, "body").AtIsocentre.Filter(BuiltInMaterials.Water, 100.0);
        Assert.Equal(expected.Fluence, CtNumberReference.Spectrum(120).Fluence);
        Assert.Equal(-1000.0, CtNumberReference.Hu(BuiltInMaterials.Air, 120), 2.0);
        Assert.Equal(0.0, CtNumberReference.Hu(BuiltInMaterials.Water, 80), 12);
    }
}
