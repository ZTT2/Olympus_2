using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// M07-1 worked cases (WP-01c): "2 mm Pb" on a concrete wall of a 100 kVp radiographic design is a requirement at the
/// design energy (≈ 128.7 mm concrete with Table A.1), not lead at the check energy. Readings are built from the app's
/// own transmission through the wall, so the inferred lead equivalent is that of the wall at the check energy.
/// </summary>
public class LeadSpecificationWorkedCaseTests
{
    internal static ShieldingDesign Radiographic(int? kvp = 100, string barrierType = "Secondary", string material = "Concrete") => new()
    {
        DesignID = 1, CalculationMethod = ShieldingOptions.MethodRadiographic, BeamKvp = kvp,
        WorkloadDistribution = "Rad Room (all barriers)",
        Barriers = { new ShieldingBarrier { WallId = "w1", Name = "North", Material = material, BarrierType = barrierType } }
    };

    internal static ShieldingVerification Verification(string nuclide, string material, string spec, double wallMm, double? required = null)
    {
        var v = new ShieldingVerification
        {
            DesignId = 1, UnitId = 1, Date = new DateTime(2026, 11, 7), Method = VerificationMethods.CheckSource,
            SourceNuclide = nuclide, ReadingUnit = ReadingUnits.MicroGrayPerHour, DetectionMode = DetectionModes.Rate,
            Barriers = { new ShieldingVerificationBarrier { BarrierKey = "w1", BarrierName = "North", Material = material, SpecifiedThickness = spec, RequiredLeadEquivalent = required } }
        };
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out _)!;
        var b = energy.Transmission(material, wallMm)!.Value;
        v.Points.Add(new ShieldingVerificationPoint { BarrierKey = "w1", OpenReading = 1000, ShieldedReading = 1000 * b });
        return v;
    }

    [Fact]
    public void A_deficient_70_mm_concrete_wall_checked_with_I131_now_fails()
    {
        var v = Verification("I-131", "Concrete", "2 mm Pb", 70);
        ShieldingVerificationCalculator.Evaluate(v, Radiographic());

        var p = Assert.Single(v.Points);
        Assert.Equal(VerificationResults.Fail, p.Result);
        Assert.Contains("100 kVp (design energy)", p.ResultReason);
        Assert.Equal(VerificationResults.Fail, v.Result);
    }

    [Fact]
    public void A_correct_130_mm_concrete_wall_checked_with_Tc99m_now_passes()
    {
        var v = Verification("Tc-99m", "Concrete", "2 mm Pb", 130);
        ShieldingVerificationCalculator.Evaluate(v, Radiographic());

        var p = Assert.Single(v.Points);
        Assert.Equal(VerificationResults.Pass, p.Result);
        Assert.Equal(VerificationResults.Pass, v.Result);
    }

    [Fact]
    public void The_specification_converts_to_about_128_7_mm_concrete_at_100_kVp()
    {
        var design = VerificationEnergy.ForKvp(100);
        var b = design.Transmission("Lead", 2)!.Value;
        Assert.InRange(design.Thickness("Concrete", b)!.Value, 128.2, 129.2);
    }
}
