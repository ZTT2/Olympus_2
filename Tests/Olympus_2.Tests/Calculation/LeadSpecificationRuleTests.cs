using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using static Olympus_2.Tests.Calculation.LeadSpecificationWorkedCaseTests;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// The lead-specification rule (WP-01c, M07-1/M07-2/M07-4): what stays unchanged, the design energy of each calculation
/// method, missing data, "Meets required", the survey planner and the void threshold, and the Table A.1 kVp fallback.
/// </summary>
[Collection("Shielding constants")]
public class LeadSpecificationRuleTests : IDisposable
{
    private const string Distribution = "Rad Room (all barriers)";

    public LeadSpecificationRuleTests() => ShieldingConstantsService.Reload();

    public void Dispose() => ShieldingConstantsService.Reload();

    private static PointEvaluation EvalPoint(ShieldingVerification v, ShieldingDesign? design)
    {
        var barrier = v.Barriers.Single();
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out var problem);
        return ShieldingVerificationCalculator.EvaluatePoint(v, barrier, v.Points.Single(), energy, problem, null,
            DesignEnergy.For(design, barrier));
    }

    /// <summary>A nuclear medicine design whose one wall "w1" sees every source location (one per nuclide).</summary>
    private static ShieldingDesign Nuclear(params string[] nuclides)
    {
        var plan = new FloorplanModel();
        plan.Walls.Add(new FloorplanWall { Id = "w1", X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North" });
        foreach (var n in nuclides)
            plan.Sources.Add(new FloorplanSource
            {
                Kind = FloorplanSourceKinds.NmSourceLocation, Nuclide = n, X = 2, Y = 2, ActivityMBq = 500, PatientsPerWeek = 10, HoursAtLocation = 1
            });
        return new ShieldingDesign
        {
            DesignID = 1, CalculationMethod = ShieldingOptions.MethodNuclearMedicine, FloorplanData = plan.ToJson(),
            Barriers = { new ShieldingBarrier { WallId = "w1", Name = "North", Material = "Concrete", BarrierType = "Secondary" } }
        };
    }

    private static void UseDistributionFits()
    {
        var d = ShieldingConstantsService.Current.WorkloadDistributions.First(x => x.Name == Distribution);
        d.Primary["Lead"] = new ArcherParameters { Alpha = 2.346, Beta = 15.90, Gamma = 0.4982 };
        d.Primary["Concrete"] = new ArcherParameters { Alpha = 0.03626, Beta = 0.1429, Gamma = 0.4932 };
        d.Secondary["Lead"] = new ArcherParameters { Alpha = 2.298, Beta = 17.30, Gamma = 0.6193 };
        d.Secondary["Concrete"] = new ArcherParameters { Alpha = 0.03610, Beta = 0.1433, Gamma = 0.5600 };
    }

    /// <summary>2 mm Pb at the design energy as mm of concrete.</summary>
    private static double Wall(VerificationEnergy design, double leadMm = 2) =>
        design.Thickness("Concrete", design.Transmission("Lead", leadMm)!.Value)!.Value;

    // ------------------------------------------------------------------ unchanged

    [Fact]
    public void A_lead_barrier_is_unchanged_with_or_without_a_design()
    {
        var v = Verification("Cs-137", "Lead", "2 mm Pb", 0);
        v.Points.Single().ShieldedReading = 800;
        var withDesign = EvalPoint(v, Radiographic(material: "Lead"));
        var without = EvalPoint(v, null);
        Assert.Equal(2, withDesign.SpecifiedLeadEquivalent);
        Assert.Equal(2, without.SpecifiedLeadEquivalent);
        Assert.Equal(without.Result, withDesign.Result);
        Assert.Equal(without.Reason, withDesign.Reason);
    }

    [Fact]
    public void A_specification_in_mm_of_the_wall_material_is_unchanged()
    {
        var v = Verification("Tc-99m", "Concrete", "130 mm", 130);
        var expected = VerificationEnergy.ForNuclide(RadionuclideDataService.Get("Tc-99m")!).LeadEquivalentOf("Concrete", 130);
        var withDesign = EvalPoint(v, Radiographic());
        var without = EvalPoint(v, null);
        Assert.Equal(expected, withDesign.SpecifiedLeadEquivalent);
        Assert.Equal(expected, without.SpecifiedLeadEquivalent);
        Assert.Equal(VerificationResults.Pass, without.Result);
        Assert.Equal(without.Reason, withDesign.Reason);
    }

    // ------------------------------------------------------------------ the design energy isn't known, or has no data

    public static TheoryData<string> NoEnergy() => new() { "none", "outside", "radiographic without kVp or distribution" };

    [Theory]
    [MemberData(nameof(NoEnergy))]
    public void Without_a_design_energy_the_point_is_incomplete_never_the_raw_number(string kind)
    {
        ShieldingDesign? design = kind switch
        {
            "none" => null,
            "outside" => new ShieldingDesign { CalculationMethod = ShieldingOptions.MethodOutside },
            _ => WithoutDistribution(Radiographic(kvp: null))
        };
        var e = EvalPoint(Verification("I-131", "Concrete", "2 mm Pb", 70), design);
        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Null(e.SpecifiedLeadEquivalent);
        Assert.Contains("The design energy isn't known, so the lead specification on this Concrete barrier can't be converted.", e.Reason);
    }

    private static ShieldingDesign WithoutDistribution(ShieldingDesign d)
    {
        d.WorkloadDistribution = null;
        return d;
    }

    [Fact]
    public void No_wall_material_data_at_the_check_energy_is_incomplete_and_named()
    {
        // I-131 has no gypsum wallboard curve; Table A.1 at 100 kVp has one.
        var v = Verification("Tc-99m", "Gypsum Wallboard", "1 mm Pb", 50);
        v.SourceNuclide = "I-131";
        var e = EvalPoint(v, Radiographic(material: "Gypsum Wallboard"));
        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Contains("There is no Gypsum Wallboard transmission data at I-131", e.Reason);
    }

    [Fact]
    public void No_wall_material_data_at_the_design_energy_is_incomplete_and_named()
    {
        var design = Nuclear("I-131");
        design.Barriers[0].Material = "Gypsum Wallboard";
        var e = EvalPoint(Verification("Tc-99m", "Gypsum Wallboard", "1 mm Pb", 50), design);
        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Contains("There is no Gypsum Wallboard transmission data at I-131 (design energy) to convert the 1 mm Pb specification.", e.Reason);
    }

    [Fact]
    public void A_distribution_without_fits_is_incomplete_and_named()
    {
        var e = EvalPoint(Verification("I-131", "Concrete", "2 mm Pb", 100), Radiographic(kvp: null));
        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Contains($"There is no Lead transmission data at {Distribution} secondary fit (design energy)", e.Reason);
    }

    [Theory]
    [InlineData(40)]   // Table A.1 has no lead fit at 40 kVp: no fallback for the design energy
    [InlineData(102)]  // not tabulated: no snapping, as ArcherCalculator
    public void A_beam_kVp_without_its_own_Table_A1_row_is_incomplete_and_named(int kvp)
    {
        var e = EvalPoint(Verification("I-131", "Concrete", "2 mm Pb", 100), Radiographic(kvp: kvp));
        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Contains($"There is no Lead transmission data at {kvp} kVp (design energy) to convert the 2 mm Pb specification.", e.Reason);
    }

    [Fact]
    public void A_ct_kVp_the_ct_method_does_not_offer_is_not_a_design_energy()
    {
        var ct = new ShieldingDesign { CalculationMethod = ShieldingOptions.MethodCt, CtKvp = 130 };
        Assert.Empty(DesignEnergy.For(ct, new ShieldingVerificationBarrier { BarrierKey = "w1" }));
        var e = EvalPoint(Verification("I-131", "Concrete", "2 mm Pb", 100), ct);
        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Contains(LeadSpecification.UnknownDesignEnergy("Concrete"), e.Reason);
    }

    [Fact]
    public void Nm_source_locations_that_contribute_nothing_are_not_design_energies()
    {
        var design = Nuclear("I-131", "Tc-99m", "F-18");
        var plan = FloorplanModel.FromJson(design.FloorplanData);
        plan.Sources[1].PatientsPerWeek = 0;    // Tc-99m: no patients
        plan.Sources[2].HoursAtLocation = 0;    // F-18: no time there
        design.FloorplanData = plan.ToJson();
        var energies = DesignEnergy.For(design, new ShieldingVerificationBarrier { BarrierKey = "w1" });
        Assert.Equal(new[] { "I-131" }, energies.Select(x => x.Label));
    }

    // ------------------------------------------------------------------ design energy by method

    [Fact]
    public void Without_a_beam_kVp_the_distribution_fit_of_the_barrier_type_is_the_design_energy()
    {
        UseDistributionFits();
        var primary = DesignEnergy.For(Radiographic(kvp: null, barrierType: "Primary"), new ShieldingVerificationBarrier { BarrierKey = "w1" }).Single();
        var secondary = DesignEnergy.For(Radiographic(kvp: null), new ShieldingVerificationBarrier { BarrierKey = "w1" }).Single();
        Assert.Equal($"{Distribution} primary fit", primary.Label);
        Assert.Equal($"{Distribution} secondary fit", secondary.Label);

        // As ArcherCalculator would: B of 2 mm lead with the lead fit, concrete thickness with the concrete fit.
        var b = ArcherCalculator.Transmission(2, 2.346, 15.90, 0.4982);
        Assert.Equal(ArcherCalculator.Thickness(b, 0.03626, 0.1429, 0.4932), Wall(primary), 9);
        Assert.NotEqual(Wall(primary), Wall(secondary), 3);

        var check = VerificationEnergy.ForNuclide(RadionuclideDataService.Get("I-131")!);
        var p = EvalPoint(Verification("I-131", "Concrete", "2 mm Pb", 100), Radiographic(kvp: null, barrierType: "Primary"));
        var s = EvalPoint(Verification("I-131", "Concrete", "2 mm Pb", 100), Radiographic(kvp: null));
        Assert.Equal(check.LeadEquivalentOf("Concrete", Wall(primary)), p.SpecifiedLeadEquivalent);
        Assert.Equal(check.LeadEquivalentOf("Concrete", Wall(secondary)), s.SpecifiedLeadEquivalent);
    }

    [Fact]
    public void A_ct_design_uses_its_ct_scatter_fit()
    {
        var ct = new ShieldingDesign { CalculationMethod = ShieldingOptions.MethodCt, CtKvp = 120 };
        var energy = DesignEnergy.For(ct, new ShieldingVerificationBarrier { BarrierKey = "w1" }).Single();
        var lead = NcrpCtData.Get(120, "Lead")!.Value;
        var concrete = NcrpCtData.Get(120, "Concrete")!.Value;
        var b = ArcherCalculator.Transmission(2, lead.Alpha, lead.Beta, lead.Gamma);
        Assert.Equal(ArcherCalculator.Thickness(b, concrete.Alpha, concrete.Beta, concrete.Gamma), Wall(energy), 9);
    }

    [Fact]
    public void With_two_nuclides_the_most_demanding_governs()
    {
        var tc = VerificationEnergy.ForNuclide(RadionuclideDataService.Get("Tc-99m")!);
        var i = VerificationEnergy.ForNuclide(RadionuclideDataService.Get("I-131")!);
        var check = VerificationEnergy.ForNuclide(RadionuclideDataService.Get("I-131")!);
        var thickest = Math.Max(Wall(tc), Wall(i));
        var governing = Wall(tc) >= Wall(i) ? "Tc-99m" : "I-131";

        var e = EvalPoint(Verification("I-131", "Concrete", "2 mm Pb", 100), Nuclear("I-131", "Tc-99m"));
        Assert.Equal(check.LeadEquivalentOf("Concrete", thickest), e.SpecifiedLeadEquivalent);
        Assert.Contains($"{governing} governs", e.Reason);
        Assert.Equal(2, DesignEnergy.For(Nuclear("I-131", "Tc-99m"), new ShieldingVerificationBarrier { BarrierKey = "w1" }).Count);
    }

    // ------------------------------------------------------------------ Meets required (M07-2)

    [Theory]
    [InlineData("I-131", 70, false)]
    [InlineData("Tc-99m", 130, true)]
    public void Meets_required_agrees_with_the_result_in_the_worked_cases(string nuclide, double wallMm, bool meets)
    {
        // The design's requirement: 2 mm Pb at 100 kVp (≈ 128.7 mm concrete).
        var e = EvalPoint(Verification(nuclide, "Concrete", "2 mm Pb", wallMm, required: 2), Radiographic());
        Assert.Equal(meets ? VerificationResults.Pass : VerificationResults.Fail, e.Result);
        Assert.Equal(meets, e.MeetsRequired);
    }

    [Fact]
    public void A_lead_barrier_meets_required_as_before()
    {
        var v = Verification("Cs-137", "Lead", "2 mm Pb", 0, required: 2);
        v.Points.Single().ShieldedReading = 800;   // ≈ 2.3 mm Pb at Cs-137
        Assert.Equal(EvalPoint(v, null).MeetsRequired, EvalPoint(v, Radiographic(material: "Lead")).MeetsRequired);
        Assert.True(EvalPoint(v, null).MeetsRequired);
    }

    // ------------------------------------------------------------------ planner and void threshold

    [Fact]
    public void The_survey_planner_uses_the_converted_specification()
    {
        var barrier = new ShieldingVerificationBarrier { BarrierKey = "w1", Material = "Concrete", SpecifiedThickness = "2 mm Pb" };
        var settings = new PlannerSettings { Date = new DateTime(2026, 11, 7), ReadingUnit = ReadingUnits.MicroGrayPerHour, Background = 0.1 };
        var source = new PlannerSource("I-131 vial", "I-131", 370, null);
        var cs = VerificationEnergy.ForNuclide(RadionuclideDataService.Get("I-131")!);
        var wall = Wall(VerificationEnergy.ForKvp(100));

        var plan = SurveyPlanner.Plan(barrier, source, settings, DesignEnergy.For(Radiographic(), barrier));
        Assert.Null(plan.Problem);
        Assert.Equal(cs.Transmission("Concrete", wall)!.Value, plan.Transmission!.Value, 12);
        Assert.Equal(cs.LeadEquivalentOf("Concrete", wall)!.Value, plan.SpecifiedLeadEquivalent!.Value, 12);
        Assert.Equal(plan.ExpectedOpenReading!.Value * plan.Transmission.Value, plan.ExpectedShieldedReading!.Value, 9);

        var unknown = SurveyPlanner.Plan(barrier, source, settings);
        Assert.Null(unknown.Transmission);
        Assert.Equal(LeadSpecification.UnknownDesignEnergy("Concrete"), unknown.Problem);

        var all = SurveyPlanner.PlanAll(new[] { barrier }, source, settings, Radiographic()).Single();
        Assert.Equal(plan.Transmission, all.Transmission);
    }

    [Fact]
    public void The_void_threshold_uses_the_converted_specification()
    {
        var v = Verification("I-131", "Concrete", "2 mm Pb", 100);
        v.SourceActivity = 10;
        v.SourceActivityUnit = ActivityUnits.MilliCurie;
        v.SourceReferenceDate = v.Date;
        var barrier = v.Barriers.Single();
        var cs = VerificationEnergy.ForNuclide(RadionuclideDataService.Get("I-131")!);
        var wall = Wall(VerificationEnergy.ForKvp(100));
        var open = ShieldingVerificationCalculator.ExpectedOpenReading(v, 0.6)!.Value;

        var expected = ShieldingVerificationSections.ExpectedShieldedForSpecification(v, barrier, 0.6, cs, null, DesignEnergy.For(Radiographic(), barrier));
        Assert.Equal(open * cs.Transmission("Concrete", wall)!.Value, expected!.Value, 12);
        Assert.Null(ShieldingVerificationSections.ExpectedShieldedForSpecification(v, barrier, 0.6, cs, null));

        var withPoints = ShieldingVerificationSections.EvaluateVoidTest(v, barrier, Array.Empty<ShieldingVerificationPoint>(),
            Array.Empty<ShieldingVoid>(), cs, null, 0.6, DesignEnergy.For(Radiographic(), barrier));
        Assert.Equal(expected.Value * ShieldingVerificationSections.SpecificationMargin, withPoints.Threshold!.Value, 12);
    }

    // ------------------------------------------------------------------ Table A.1 kVp fallback (M07-4)

    [Theory]
    [InlineData(38)]
    [InlineData(40)]
    [InlineData(45)]
    [InlineData(47)]
    public void A_kVp_landing_on_a_row_without_lead_uses_the_50_kVp_row(int kvp)
    {
        var energy = VerificationEnergy.ForKvp(kvp);
        Assert.Equal("50 kVp", energy.Label);
        Assert.NotNull(energy.LeadThickness(0.1));
        Assert.Contains("50 kVp is used", energy.Note);
        Assert.DoesNotContain("molybdenum", energy.Note);
    }

    [Theory]
    [InlineData(35, "35 kVp")]
    [InlineData(37, "35 kVp")]
    [InlineData(48, "50 kVp")]
    public void Other_kVps_keep_the_nearest_row(int kvp, string label)
    {
        var energy = VerificationEnergy.ForKvp(kvp);
        Assert.Equal(label, energy.Label);
        Assert.NotNull(energy.LeadThickness(0.1));
    }
}
