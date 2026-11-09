using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// Survey planner. Hand anchors: Cs-137 air-kerma rate constant ≈ 0.078 µGy·m²/(MBq·h) (Γ 3.3 R·cm²/(mCi·h)), lead
/// HVL 7.19 mm (so 1/16 in Pb transmits ≈ 0.86), Currie L_D = 2.71 + 4.65√B.
/// </summary>
public class SurveyPlannerTests
{
    private static readonly DateTime Survey = new(2026, 11, 7);

    private static ShieldingVerificationBarrier Barrier(string spec = "1/16 in Pb", string material = "Lead") =>
        new() { BarrierKey = "w1", BarrierName = "North", Material = material, SpecifiedThickness = spec };

    private static PlannerSource Cs137(double mbq = 370, DateTime? reference = null) => new("Cs-137 rod", "Cs-137", mbq, reference);

    private static PlannerSettings Rate(double? background = 0.1, double? max = null) =>
        new() { Date = Survey, ReadingUnit = ReadingUnits.MicroGrayPerHour, Background = background, MeterMaxReading = max };

    [Fact]
    public void Expected_open_and_shielded_readings_follow_gamma_A_over_d_squared_and_the_specification()
    {
        var cs = RadionuclideDataService.Get("Cs-137")!;
        Assert.InRange(cs.AirKermaRateConstant!.Value, 0.075, 0.095);

        var plan = SurveyPlanner.Plan(Barrier(), Cs137(), Rate());          // 10 mCi at 0.3 + 0.3 m
        Assert.Null(plan.Problem);
        Assert.Equal("Cs-137", plan.EnergyLabel);
        var open = cs.AirKermaRateConstant!.Value * 370 / (0.6 * 0.6);
        Assert.Equal(open, plan.ExpectedOpenReading!.Value, 6);
        Assert.InRange(plan.ExpectedOpenReading!.Value, 75, 95);           // ≈ 80 µGy/h

        var energy = VerificationEnergy.ForNuclide(cs);
        Assert.Equal(energy.Transmission("Lead", 1.5875)!.Value, plan.Transmission!.Value, 9);
        Assert.InRange(plan.Transmission!.Value, 0.83, 0.88);
        Assert.Equal(open * plan.Transmission!.Value, plan.ExpectedShieldedReading!.Value, 6);
        Assert.Equal(1.5875, plan.SpecifiedLeadEquivalent!.Value, 4);

        Assert.Equal(0.1, plan.DetectionLimit);                              // rate mode: twice background
        Assert.True(plan.Detectable);
        Assert.True(plan.IsSuitable);
        Assert.Empty(plan.Warnings);
    }

    [Fact]
    public void Readings_follow_the_reading_unit_and_the_distances()
    {
        var gy = SurveyPlanner.Plan(Barrier(), Cs137(), Rate());
        var mr = SurveyPlanner.Plan(Barrier(), Cs137(),
            new PlannerSettings { Date = Survey, ReadingUnit = ReadingUnits.MilliRoentgenPerHour, SourceDistance = 0.3, DetectorDistance = 0.3 });
        Assert.Equal(gy.ExpectedOpenReading!.Value / 8.76, mr.ExpectedOpenReading!.Value, 6);   // 1 mR = 8.76 µGy

        var far = SurveyPlanner.Plan(Barrier(), Cs137(), new PlannerSettings
        {
            Date = Survey, ReadingUnit = ReadingUnits.MicroGrayPerHour, SourceDistance = 0.6, DetectorDistance = 0.6
        });
        Assert.Equal(gy.ExpectedOpenReading!.Value / 4, far.ExpectedOpenReading!.Value, 6);
    }

    [Fact]
    public void Source_activity_is_decay_corrected_to_the_survey_date()
    {
        var reference = new DateTime(2020, 1, 1);
        var plan = SurveyPlanner.Plan(Barrier(), Cs137(370, reference), Rate());
        var cs = RadionuclideDataService.Get("Cs-137")!;
        Assert.Equal(cs.ActivityAt(370, reference, Survey), plan.ActivityMBq!.Value, 9);
        Assert.InRange(plan.ActivityMBq!.Value / 370, 0.85, 0.86);
    }

    [Fact]
    public void Minimum_activity_for_a_lead_barrier_scales_with_the_detection_limit()
    {
        var settings = new PlannerSettings { Date = Survey, ReadingUnit = ReadingUnits.MicroGrayPerHour, Background = 0.1, DetectionLimit = 2 };
        var plan = SurveyPlanner.Plan(Barrier("6 mm Pb"), Cs137(0.37), settings);
        Assert.Equal("your detection limit", plan.DetectionLimitBasis);
        Assert.Equal(2, plan.DetectionLimit);
        Assert.Equal(0.37 * 2 / plan.ExpectedShieldedReading!.Value, plan.MinimumActivityMBq!.Value, 9);
        Assert.False(plan.Detectable);                                         // 10 µCi gives ≈ 0.05 µGy/h behind 6 mm Pb
        Assert.Contains(plan.Warnings, w => w.Contains("below detection"));

        var justEnough = SurveyPlanner.Plan(Barrier("6 mm Pb"), Cs137(plan.MinimumActivityMBq!.Value), settings);
        Assert.Equal(2, justEnough.ExpectedShieldedReading!.Value, 9);
        Assert.True(justEnough.Detectable);
    }

    [Fact]
    public void Count_mode_uses_Currie_and_gives_the_counting_time_needed()
    {
        // S·t = 2.71 + 4.65·√(B·t): S = 10 cpm over B = 30 cpm needs t ≈ 7.02 min.
        var seconds = SurveyPlanner.MinimumCountTimeSeconds(10, 30)!.Value;
        Assert.Equal(421.0, seconds, 0);
        Assert.Equal(10, ShieldingVerificationCalculator.CurrieDetectionLimit(30, seconds)!.Value, 6);
        Assert.Equal(60 * 2.71 / 5, SurveyPlanner.MinimumCountTimeSeconds(5, 0)!.Value, 9);   // no background: L_D = 2.71 counts
        Assert.Null(SurveyPlanner.MinimumCountTimeSeconds(0, 30));

        var noResponse = SurveyPlanner.Plan(Barrier(), Cs137(),
            new PlannerSettings { Date = Survey, ReadingUnit = ReadingUnits.CountsPerMinute, Background = 30 });
        Assert.Contains("cpm per µSv/h", noResponse.Problem);

        var counts = new PlannerSettings
        {
            Date = Survey, ReadingUnit = ReadingUnits.CountsPerMinute, Background = 30, CountTimeSeconds = 60, CountsPerMicroSievertPerHour = 0.01
        };
        var plan = SurveyPlanner.Plan(Barrier(), Cs137(), counts);
        Assert.Null(plan.Problem);
        Assert.Equal(ShieldingVerificationCalculator.CurrieDetectionLimit(30, 60), plan.DetectionLimit);
        Assert.StartsWith("Currie", plan.DetectionLimitBasis);
        Assert.Equal(SurveyPlanner.MinimumCountTimeSeconds(plan.ExpectedShieldedReading!.Value, 30), plan.MinimumCountTimeSeconds);
    }

    [Fact]
    public void Readings_above_the_meter_maximum_are_flagged_with_the_largest_usable_activity()
    {
        var plan = SurveyPlanner.Plan(Barrier(), Cs137(37000), Rate(max: 1000));   // 1 Ci: ≈ 8 mGy/h open
        Assert.True(plan.OverMaximum);
        Assert.False(plan.IsSuitable);
        Assert.Contains(plan.Warnings, w => w.Contains("meter's maximum"));
        Assert.Equal(37000 * (1000 - 0.1) / plan.ExpectedOpenReading!.Value, plan.MaximumActivityMBq!.Value, 6);
        Assert.False(SurveyPlanner.Plan(Barrier(), Cs137(plan.MaximumActivityMBq!.Value), Rate(max: 1000)).OverMaximum);
    }

    [Fact]
    public void Strong_enough_lists_inventory_sources_that_are_detectable_within_the_meter_maximum()
    {
        var inventory = new[]
        {
            new TestInstrument { Id = 1, Name = "Tiny", Category = TestInstrument.CheckSourceCategory, Nuclide = "Cs-137", Activity = 0.01, ActivityUnit = ActivityUnits.MicroCurie },
            new TestInstrument { Id = 2, Name = "Good", Category = TestInstrument.CheckSourceCategory, Nuclide = "Cs-137", Activity = 10, ActivityUnit = ActivityUnits.MilliCurie },
            new TestInstrument { Id = 3, Name = "Huge", Category = TestInstrument.CheckSourceCategory, Nuclide = "Cs-137", Activity = 1, ActivityUnit = ActivityUnits.GigaBecquerel },
            new TestInstrument { Id = 4, Name = "Meter", Category = TestInstrument.SurveyMeterCategory },
            new TestInstrument { Id = 5, Name = "Retired", Category = TestInstrument.CheckSourceCategory, Nuclide = "Cs-137", Activity = 10, ActivityUnit = ActivityUnits.MilliCurie, IsRetired = true }
        };
        var sources = SurveyPlanner.FromInventory(inventory);
        Assert.Equal(new int?[] { 1, 2, 3 }, sources.Select(s => s.InstrumentId));

        var suitable = SurveyPlanner.StrongEnough(Barrier(), sources, Rate(background: 0.1, max: 200));
        Assert.Equal(new int?[] { 2 }, suitable.Select(p => p.Source.InstrumentId));
    }

    [Fact]
    public void Missing_data_is_reported_not_guessed()
    {
        Assert.Contains("nuclide", SurveyPlanner.Plan(Barrier(), new PlannerSource("?", null, 10, null), Rate()).Problem);
        Assert.Contains("no data", SurveyPlanner.Plan(Barrier(), new PlannerSource("?", "Xx-999", 10, null), Rate()).Problem);
        Assert.Contains("activity", SurveyPlanner.Plan(Barrier(), new PlannerSource("?", "Cs-137", null, null), Rate()).Problem);

        var noSpec = SurveyPlanner.Plan(Barrier(spec: ""), Cs137(), Rate());
        Assert.Contains("no specified thickness", noSpec.Problem);
        Assert.NotNull(noSpec.ExpectedOpenReading);                          // the open reading is still useful
        Assert.Null(noSpec.ExpectedShieldedReading);

        var noBackground = SurveyPlanner.Plan(Barrier(), Cs137(), Rate(background: null));
        Assert.Null(noBackground.Detectable);
        Assert.Contains(noBackground.Warnings, w => w.Contains("background"));
    }

    [Fact]
    public void Settings_and_source_come_from_a_verification()
    {
        var v = new ShieldingVerification
        {
            Date = Survey, ReadingUnit = ReadingUnits.MicroSievertPerHour, Background = 0.2, MeterMaxReading = 500,
            SourceName = "Rod", SourceNuclide = "Cs-137", SourceActivity = 10, SourceActivityUnit = ActivityUnits.MicroCurie,
            SourceReferenceDate = new DateTime(2020, 1, 1), SourceInstrumentId = 4
        };
        var settings = PlannerSettings.From(v, detectorDistance: 0.05);
        Assert.Equal(0.2, settings.Background);
        Assert.Equal(500, settings.MeterMaxReading);
        Assert.Equal(0.3, settings.SourceDistance);
        Assert.Equal(0.05, settings.DetectorDistance);
        var source = PlannerSource.From(v);
        Assert.Equal(4, source.InstrumentId);
        Assert.Equal(0.37, source.ActivityMBq!.Value, 9);
        Assert.Single(SurveyPlanner.PlanAll(new[] { Barrier() }, source, settings));
    }

    [Fact]
    public void Same_day_Tc99m_source_is_decayed_to_the_survey_moment()
    {
        var tc = RadionuclideDataService.Get("Tc-99m")!;
        var source = new PlannerSource("Tc-99m vial", "Tc-99m", 740, Survey, null, new TimeSpan(8, 0, 0));
        var at = Survey.AddHours(8 + tc.HalfLifeHours);
        Assert.Equal(370, source.ActivityMBqOn(at)!.Value, 6);

        var settings = new PlannerSettings { Date = Survey, SurveyTime = new TimeSpan(14, 0, 54), ReadingUnit = ReadingUnits.MicroGrayPerHour, Background = 0.1 };
        Assert.Equal(Survey.AddHours(14).AddSeconds(54), settings.SurveyMoment);
        var plan = SurveyPlanner.Plan(Barrier(), source, settings);
        Assert.Equal(source.ActivityMBqOn(settings.SurveyMoment)!.Value, plan.ActivityMBq!.Value, 9);
        Assert.InRange(plan.ActivityMBq!.Value, 369, 371);
        Assert.DoesNotContain(ReferenceTimes.DayOnlyWarning, plan.Warnings);
    }

    [Fact]
    public void Source_without_a_reference_time_decays_to_the_survey_day_even_when_a_survey_time_is_set()
    {
        var source = new PlannerSource("Tc-99m vial", "Tc-99m", 740, Survey);
        var dayOnly = source.ActivityMBqOn(Survey.AddDays(1))!.Value;
        Assert.Equal(dayOnly, source.ActivityMBqOn(Survey.AddDays(1).AddHours(15))!.Value, 9);
    }

    [Fact]
    public void Planner_warns_for_a_short_lived_source_without_a_time_and_is_unchanged_for_Cs137()
    {
        var withoutTime = new PlannerSource("Tc-99m vial", "Tc-99m", 740, Survey);
        Assert.Contains(ReferenceTimes.DayOnlyWarning, SurveyPlanner.Plan(Barrier(), withoutTime, Rate()).Warnings);
        Assert.Equal(740, withoutTime.ActivityMBqOn(Survey)!.Value, 9);        // reference and survey at midnight: no decay

        var cs = Cs137(370, new DateTime(2020, 1, 1));
        var plan = SurveyPlanner.Plan(Barrier(), cs, Rate());
        Assert.DoesNotContain(ReferenceTimes.DayOnlyWarning, plan.Warnings);
        Assert.Equal(RadionuclideDataService.Get("Cs-137")!.ActivityAt(370, new DateTime(2020, 1, 1), Survey), plan.ActivityMBq!.Value, 12);
    }

    [Fact]
    public void Planner_source_and_settings_carry_the_verifications_times()
    {
        var v = new ShieldingVerification
        {
            Date = Survey, SurveyTime = new TimeSpan(14, 30, 0), SourceNuclide = "Tc-99m", SourceActivity = 740,
            SourceActivityUnit = ActivityUnits.MegaBecquerel, SourceReferenceDate = Survey, SourceReferenceTime = new TimeSpan(8, 15, 0)
        };
        Assert.Equal(new TimeSpan(8, 15, 0), PlannerSource.From(v).ReferenceTime);
        Assert.Equal(Survey.AddHours(14.5), PlannerSettings.From(v).SurveyMoment);
        Assert.Equal(new TimeSpan(9, 0, 0), PlannerSource.From(new TestInstrument { ActivityReferenceTime = new TimeSpan(9, 0, 0) }).ReferenceTime);
    }
}
