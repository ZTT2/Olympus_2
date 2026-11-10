using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// Shielding verification calculation. Anchors: Cs-137 lead layers (Smith &amp; Stabin 2012: HVL 7.19, TVL 21.8,
/// MVL 60.7 mm), NCRP 147 Table A.1 lead at 100 kVp, Currie's L_D = 2.71 + 4.65√B, Tc-99m half-life 6.015 h.
/// </summary>
public class VerificationCalculatorTests
{
    private static ShieldingVerification CheckSource(string nuclide = "Cs-137", double? background = null,
        string unit = ReadingUnits.MicroGrayPerHour) => new()
    {
        DesignId = 1, UnitId = 1, Date = new DateTime(2026, 11, 7), Method = VerificationMethods.CheckSource,
        SourceNuclide = nuclide, ReadingUnit = unit, DetectionMode = ReadingUnits.ModeFor(unit), Background = background
    };

    private static ShieldingVerificationBarrier Barrier(string spec = "1/16 in Pb", string material = "Lead", string key = "w1",
        double? required = null) =>
        new() { BarrierKey = key, BarrierName = key, Material = material, SpecifiedThickness = spec, RequiredLeadEquivalent = required };

    private static ShieldingVerificationPoint Point(double? open, double? shielded, string key = "w1", string? label = null) =>
        new() { BarrierKey = key, Label = label, OpenReading = open, ShieldedReading = shielded };

    private static PointEvaluation Eval(ShieldingVerification v, ShieldingVerificationBarrier b, ShieldingVerificationPoint p,
        double? tubeOutput = null)
    {
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out var problem);
        return ShieldingVerificationCalculator.EvaluatePoint(v, b, p, energy, problem, tubeOutput);
    }

    [Theory]
    [InlineData(0.5, 7.19)]
    [InlineData(0.1, 21.8)]
    [InlineData(0.001, 60.7)]
    public void Cs137_transmission_gives_the_published_lead_layers(double transmission, double expectedMm)
    {
        var e = Eval(CheckSource(), Barrier("100 mm Pb"), Point(1000, 1000 * transmission));
        Assert.Equal(transmission, e.Transmission!.Value, 9);
        Assert.Equal(expectedMm, e.InferredLeadEquivalent!.Value, 6);
        Assert.False(e.BelowDetection);
    }

    [Fact]
    public void Pass_needs_ninety_percent_of_the_specified_lead_equivalent()
    {
        var hvl = Point(100, 50);                                                   // 7.19 mm Pb at Cs-137
        Assert.Equal(VerificationResults.Pass, Eval(CheckSource(), Barrier("7.9 mm Pb"), hvl).Result);   // needs 7.11
        var fail = Eval(CheckSource(), Barrier("8 mm Pb"), hvl);                    // needs 7.2
        Assert.Equal(VerificationResults.Fail, fail.Result);
        Assert.Contains("Cs-137", fail.Reason);
        Assert.Equal(8, fail.SpecifiedLeadEquivalent!.Value, 9);

        var strict = CheckSource();
        strict.PassFraction = 1.0;
        Assert.Equal(VerificationResults.Fail, Eval(strict, Barrier("7.9 mm Pb"), hvl).Result);
    }

    [Fact]
    public void Background_is_subtracted_and_a_point_background_wins()
    {
        Assert.Equal(0.5, Eval(CheckSource(background: 2), Barrier(), Point(102, 52)).Transmission!.Value, 9);

        var p = Point(105, 55);
        p.PointBackground = 5;
        Assert.Equal(0.5, Eval(CheckSource(background: 2), Barrier(), p).Transmission!.Value, 9);
    }

    [Fact]
    public void Open_reading_at_another_distance_is_corrected_by_inverse_square()
    {
        var p = Point(25, 50);                       // open at 2 m, shielded at 0.5 + 0.5 = 1 m
        p.OpenDistance = 2;
        p.SourceDistance = 0.5;
        p.DetectorDistance = 0.5;
        Assert.Equal(1.0, p.ShieldedDistance);
        Assert.Equal(0.5, Eval(CheckSource(), Barrier(), p).Transmission!.Value, 9);

        var missing = Point(25, 50);
        missing.OpenDistance = 2;
        var e = Eval(CheckSource(), Barrier(), missing);
        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Contains("distances", e.Reason);
    }

    [Fact]
    public void A_gypsum_specification_is_converted_to_lead_at_the_check_energy()
    {
        var v = CheckSource("Tc-99m");
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out _)!;
        var gypsum = 5.0 / 8 * 25.4;
        var b = energy.Transmission("Gypsum Wallboard", gypsum)!.Value;
        var specPb = energy.LeadEquivalentOf("Gypsum Wallboard", gypsum)!.Value;
        Assert.InRange(specPb, 0.01, 0.5);                                    // 5/8 in gypsum is a fraction of a mm Pb at 140 keV
        Assert.Equal(1.0, energy.LeadEquivalentOf("Lead", 1.0));            // lead is itself

        var e = Eval(v, Barrier("5/8 in", "Gypsum Wallboard"), Point(1000, 1000 * b));
        Assert.Equal(specPb, e.SpecifiedLeadEquivalent!.Value, 6);
        Assert.Equal(specPb, e.InferredLeadEquivalent!.Value, 6);
        Assert.Equal(VerificationResults.Pass, e.Result);
    }

    [Fact]
    public void Xray_method_uses_table_a1_at_the_nearest_kvp()
    {
        var v = CheckSource();
        v.Method = VerificationMethods.XRayBeam;
        v.XrayKvp = 100;
        var lead = NcrpTableA1.Get(100, "Lead")!.Value;
        var b1mm = ArcherCalculator.Transmission(1.0, lead.Alpha, lead.Beta, lead.Gamma);

        var e = Eval(v, Barrier("1/16 in Pb"), Point(1000, 1000 * b1mm));
        Assert.Equal(1.0, e.InferredLeadEquivalent!.Value, 6);
        Assert.Equal(VerificationResults.Fail, e.Result);                     // 1 mm < 0.9 × 1.5875 mm
        Assert.Contains("100 kVp", e.Reason);

        v.XrayKvp = 98;
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out _)!;
        Assert.Equal("100 kVp", energy.Label);
        Assert.Contains("not tabulated", energy.Note);

        v.XrayKvp = null;
        Assert.Null(ShieldingVerificationCalculator.EnergyFor(v, out var problem));
        Assert.Contains("kVp", problem);
        Assert.Equal(VerificationResults.Incomplete, Eval(v, Barrier(), Point(100, 50)).Result);
    }

    [Fact]
    public void Below_detection_gives_a_lower_bound_that_passes_or_is_inconclusive()
    {
        var v = CheckSource(background: 1);
        var pass = Eval(v, Barrier("1/16 in Pb"), Point(1001, 1));               // bound B ≤ 1/1000 → ≥ MVL
        Assert.True(pass.BelowDetection);
        Assert.Equal(60.7, pass.InferredLeadEquivalent!.Value, 6);
        Assert.Equal(VerificationResults.Pass, pass.Result);

        var inconclusive = Eval(v, Barrier("100 mm Pb"), Point(1001, 0.5));
        Assert.True(inconclusive.BelowDetection);
        Assert.Equal(VerificationResults.Inconclusive, inconclusive.Result);

        var noBackground = Eval(CheckSource(), Barrier(), Point(1000, 0));
        Assert.Equal(VerificationResults.Incomplete, noBackground.Result);
    }

    [Fact]
    public void Count_mode_uses_the_currie_detection_limit()
    {
        var ld = ShieldingVerificationCalculator.CurrieDetectionLimit(60, 60)!.Value;   // 60 background counts in 1 min
        Assert.Equal(2.71 + 4.65 * Math.Sqrt(60), ld, 9);
        Assert.Null(ShieldingVerificationCalculator.CurrieDetectionLimit(60, 0));

        var v = CheckSource(background: 60, unit: ReadingUnits.CountsPerMinute);
        Assert.Equal(DetectionModes.Count, v.DetectionMode);
        var p = Point(10060, 80);                                             // net 20 cpm < L_D ≈ 38.7 cpm
        p.CountTimeSeconds = 60;
        var e = Eval(v, Barrier("1/16 in Pb"), p);
        Assert.True(e.BelowDetection);
        Assert.Equal(ld / 10000, e.Transmission!.Value, 9);
        Assert.Null(e.ExpectedOpenReading);                                   // no reference value for counts
    }

    [Fact]
    public void Missing_readings_or_specification_are_incomplete()
    {
        Assert.Equal(VerificationResults.Incomplete, Eval(CheckSource(), Barrier(), Point(null, 5)).Result);
        Assert.Equal(VerificationResults.Incomplete, Eval(CheckSource(), Barrier(), Point(10, null)).Result);
        Assert.Equal(VerificationResults.Incomplete, Eval(CheckSource(background: 10), Barrier(), Point(8, 5)).Result);

        var noSpec = Eval(CheckSource(), Barrier(""), Point(100, 50));
        Assert.Equal(VerificationResults.Incomplete, noSpec.Result);
        Assert.Equal(7.19, noSpec.InferredLeadEquivalent!.Value, 6);           // still reported
        Assert.Contains("specified", noSpec.Reason);

        var noData = Eval(CheckSource(), Barrier("6 in", "Concrete"), Point(100, 50));   // no Cs-137 concrete fit
        Assert.Equal(VerificationResults.Incomplete, noData.Result);
        Assert.Contains("Concrete", noData.Reason);
    }

    [Fact]
    public void Open_reading_is_cross_checked_against_the_decay_corrected_source()
    {
        var v = CheckSource();
        v.SourceActivity = 10;
        v.SourceActivityUnit = ActivityUnits.MicroCurie;
        v.SourceReferenceDate = v.Date;
        Assert.Equal(0.37, v.SourceActivityMBq!.Value, 9);
        var cs = RadionuclideDataService.Get("Cs-137")!;
        var expected = cs.AirKermaRate(0.37, 1)!.Value;                       // µGy/h at 1 m

        var good = Point(expected, expected / 2);
        good.SourceDistance = 0.5;
        good.DetectorDistance = 0.5;
        var e = Eval(v, Barrier(), good);
        Assert.Equal(expected, e.ExpectedOpenReading!.Value, 9);
        Assert.Empty(e.Warnings);

        var high = Point(expected * 2, expected);
        high.SourceDistance = 1;
        var warned = Eval(v, Barrier(), high);
        Assert.Contains(warned.Warnings, w => w.Contains("+100 %"));

        v.ReferenceTolerancePercent = 0;                                      // 0 = off
        Assert.Empty(Eval(v, Barrier(), high).Warnings);
    }

    [Fact]
    public void Source_activity_is_decay_corrected_to_the_survey_date()
    {
        var v = CheckSource("Tc-99m");
        v.SourceActivity = 740;
        v.SourceActivityUnit = ActivityUnits.MegaBecquerel;
        v.SourceReferenceDate = v.Date.AddHours(-6.015);
        Assert.Equal(370, ShieldingVerificationCalculator.DecayCorrectedActivityMBq(v)!.Value, 6);
    }

    [Fact]
    public void Reading_units_convert_through_air_kerma()
    {
        Assert.Equal(8.76, ReadingUnits.ToMicroGray(1, ReadingUnits.MilliRoentgenPerHour)!.Value, 9);
        Assert.Equal(1000, ReadingUnits.FromMicroGray(8.76, ReadingUnits.MicroRoentgenPerHour)!.Value, 9);
        Assert.Equal(5, ReadingUnits.FromMicroGray(5, ReadingUnits.MicroSievertPerHour));
        Assert.Null(ReadingUnits.ToMicroGray(5, ReadingUnits.CountsPerMinute));
        Assert.Equal(DetectionModes.Integrate, ReadingUnits.ModeFor(ReadingUnits.MicroGray));
        Assert.Equal(37, ActivityUnits.ToMegaBecquerel(1, ActivityUnits.MilliCurie));
        Assert.Equal(1000, ActivityUnits.ToMegaBecquerel(1, ActivityUnits.GigaBecquerel));
    }

    [Fact]
    public void Xray_reference_reading_comes_from_tube_output_and_mas()
    {
        var v = CheckSource(unit: ReadingUnits.MicroGray);
        v.Method = VerificationMethods.XRayBeam;
        v.XrayKvp = 100;
        v.XrayMas = 60;                                                       // 1 mA·min
        Assert.Equal(50, ShieldingVerificationCalculator.ExpectedOpenReading(v, 1, 0.05)!.Value, 9);
        Assert.Equal(12.5, ShieldingVerificationCalculator.ExpectedOpenReading(v, 2, 0.05)!.Value, 9);
        Assert.Null(ShieldingVerificationCalculator.ExpectedOpenReading(v, 1, null));
        v.ReadingUnit = ReadingUnits.MicroGrayPerHour;
        Assert.Null(ShieldingVerificationCalculator.ExpectedOpenReading(v, 1, 0.05));   // rate units can't be compared
    }

    [Fact]
    public void Readings_over_the_meter_maximum_are_flagged()
    {
        var v = CheckSource();
        v.MeterMaxReading = 500;
        var e = Eval(v, Barrier(), Point(1000, 500));
        Assert.Contains(e.Warnings, w => w.Contains("maximum"));
        var p = Point(1000, 500);
        ShieldingVerificationCalculator.Apply(p, e);
        Assert.Contains("Warning:", p.ResultReason);
    }

    [Fact]
    public void Meets_required_compares_with_the_design_requirement()
    {
        Assert.True(Eval(CheckSource(), Barrier(required: 7), Point(100, 50)).MeetsRequired);
        Assert.False(Eval(CheckSource(), Barrier(required: 8), Point(100, 50)).MeetsRequired);
        Assert.Null(Eval(CheckSource(), Barrier(), Point(100, 50)).MeetsRequired);
        Assert.Null(Eval(CheckSource(background: 1), Barrier(required: 100), Point(1001, 1)).MeetsRequired);  // bound too low to say
    }

    [Fact]
    public void Barrier_takes_its_worst_point_and_the_verification_its_worst_barrier()
    {
        var v = CheckSource();
        v.Barriers = new() { Barrier("7.9 mm Pb", key: "north"), Barrier("1 mm Pb", key: "door") };
        v.Points = new() { Point(100, 50, "north", "N1"), Point(100, 60, "north", "N2") };   // N2: B 0.6 < HVL → fail

        ShieldingVerificationCalculator.Evaluate(v);
        Assert.Equal(VerificationResults.Pass, v.Points[0].Result);
        Assert.Equal(VerificationResults.Fail, v.Points[1].Result);
        Assert.Equal(VerificationResults.Fail, v.Barriers[0].Result);
        Assert.StartsWith("N2:", v.Barriers[0].ResultReason);
        Assert.Equal(VerificationResults.NotTested, v.Barriers[1].Result);
        Assert.Equal(VerificationResults.Fail, v.Result);
        Assert.Contains("north", v.ResultReason);
        Assert.Contains("1 not tested", v.ResultReason);

        v.Points.RemoveAt(1);                                                  // north passes, door untested
        ShieldingVerificationCalculator.Evaluate(v);
        Assert.Equal(VerificationResults.Incomplete, v.Result);
        Assert.Contains("door has not been tested", v.ResultReason);

        v.Points.Add(Point(100, 10, "door"));
        ShieldingVerificationCalculator.Evaluate(v);
        Assert.Equal(VerificationResults.Pass, v.Result);
        Assert.Contains("Cs-137", v.ResultReason);

        v.Barriers.Clear();
        ShieldingVerificationCalculator.Evaluate(v);
        Assert.Equal(VerificationResults.Incomplete, v.Result);
    }

    [Fact]
    public void Verification_barriers_are_keyed_by_wall_id_or_name_and_snapshot_the_design()
    {
        var drawn = new ShieldingBarrier
        {
            WallId = "w7", Name = "North", Material = "Lead", Thickness = "1/32 in", SpecifiedThickness = "1/16 in",
            RequiredThickness = 1.2
        };
        var typed = new ShieldingBarrier { Name = " Floor ", Material = "Concrete", Thickness = "6 in", RequiredLeadEquivalent = 0.8 };

        var a = ShieldingVerificationBarrier.From(drawn);
        Assert.Equal("w7", a.BarrierKey);
        Assert.Equal("1/16 in", a.SpecifiedThickness);                        // specified wins over existing
        Assert.Equal(1.2, a.RequiredLeadEquivalent);                          // lead: required thickness is the lead equivalent

        var b = ShieldingVerificationBarrier.From(typed);
        Assert.Equal("Floor", b.BarrierKey);
        Assert.Equal("6 in", b.SpecifiedThickness);                           // falls back to existing
        Assert.Equal(0.8, b.RequiredLeadEquivalent);

        var design = new ShieldingDesign { Barriers = { drawn, typed, new ShieldingBarrier { Name = "Floor" }, new ShieldingBarrier() } };
        var barriers = ShieldingVerificationManager.BarriersFromDesign(design);
        Assert.Equal(new[] { "w7", "Floor" }, barriers.Select(x => x.BarrierKey));
    }

    [Fact]
    public void Worst_result_ranks_fail_first()
    {
        Assert.Equal(VerificationResults.Fail,
            VerificationResults.Worst(new[] { VerificationResults.Pass, VerificationResults.Inconclusive, VerificationResults.Fail }));
        Assert.Equal(VerificationResults.Inconclusive,
            VerificationResults.Worst(new[] { VerificationResults.Pass, VerificationResults.Inconclusive, null }));
        Assert.Null(VerificationResults.Worst(Array.Empty<string?>()));
    }

    [Fact]
    public void Same_day_Tc99m_source_decays_between_its_reference_time_and_the_survey_time()
    {
        var v = CheckSource("Tc-99m");
        v.SourceActivity = 740;
        v.SourceActivityUnit = ActivityUnits.MegaBecquerel;
        v.SourceReferenceDate = v.Date;
        v.SourceReferenceTime = new TimeSpan(8, 0, 0);
        v.SurveyTime = TimeSpan.FromHours(14.015);
        var halfLife = RadionuclideDataService.Get("Tc-99m")!.HalfLifeHours;
        var expected = 740 * Math.Pow(0.5, (14.015 - 8) / halfLife);
        Assert.Equal(expected, ShieldingVerificationCalculator.DecayCorrectedActivityMBq(v)!.Value, 6);
        Assert.InRange(expected, 369, 371);
    }

    [Fact]
    public void Without_times_the_decay_is_the_same_as_before_the_times_existed()
    {
        var cs = CheckSource();
        cs.SourceActivity = 10;
        cs.SourceActivityUnit = ActivityUnits.MicroCurie;
        cs.SourceReferenceDate = new DateTime(2020, 1, 1);
        var n = RadionuclideDataService.Get("Cs-137")!;
        Assert.Equal(n.ActivityAt(0.37, new DateTime(2020, 1, 1), cs.Date), ShieldingVerificationCalculator.DecayCorrectedActivityMBq(cs)!.Value, 12);
        cs.SourceReferenceTime = new TimeSpan(8, 0, 0);
        cs.SurveyTime = new TimeSpan(14, 0, 0);                                // 6 h of a 30-year half-life
        Assert.Equal(n.ActivityAt(0.37, new DateTime(2020, 1, 1, 8, 0, 0), cs.Date.AddHours(14)),
            ShieldingVerificationCalculator.DecayCorrectedActivityMBq(cs)!.Value, 12);

        var tc = CheckSource("Tc-99m");
        tc.SourceActivity = 740;
        tc.SourceActivityUnit = ActivityUnits.MegaBecquerel;
        tc.SourceReferenceDate = tc.Date.AddHours(-6.015);                      // a time inside the date, as before
        Assert.Equal(370, ShieldingVerificationCalculator.DecayCorrectedActivityMBq(tc)!.Value, 6);
    }

    [Fact]
    public void With_only_one_of_the_two_times_the_decay_is_corrected_to_the_day_only()
    {
        var tc = CheckSource("Tc-99m");
        tc.SourceActivity = 740;
        tc.SourceActivityUnit = ActivityUnits.MegaBecquerel;
        tc.SourceReferenceDate = tc.Date.AddDays(-1);
        var expected = 740 * RadionuclideDataService.Get("Tc-99m")!.DecayFactor(24);
        tc.SourceReferenceTime = new TimeSpan(8, 0, 0);                        // survey time missing
        Assert.Equal(expected, ShieldingVerificationCalculator.DecayCorrectedActivityMBq(tc)!.Value, 9);
        tc.SourceReferenceTime = null;
        tc.SurveyTime = new TimeSpan(14, 0, 0);                                // reference time missing
        Assert.Equal(expected, ShieldingVerificationCalculator.DecayCorrectedActivityMBq(tc)!.Value, 9);
    }

    [Fact]
    public void A_short_lived_check_source_without_a_time_warns_that_decay_is_corrected_to_the_day_only()
    {
        var v = CheckSource("Tc-99m");
        v.SourceActivity = 740;
        v.SourceActivityUnit = ActivityUnits.MegaBecquerel;
        v.SourceReferenceDate = v.Date;
        var point = Point(100, 50);
        Assert.Contains(ReferenceTimes.DayOnlyWarning, Eval(v, Barrier(), point).Warnings);

        v.SourceReferenceTime = new TimeSpan(8, 0, 0);
        Assert.Contains(ReferenceTimes.DayOnlyWarning, Eval(v, Barrier(), point).Warnings);   // survey time still missing
        v.SurveyTime = new TimeSpan(9, 0, 0);
        Assert.DoesNotContain(ReferenceTimes.DayOnlyWarning, Eval(v, Barrier(), point).Warnings);

        var cs = CheckSource();
        cs.SourceReferenceDate = cs.Date.AddYears(-5);
        Assert.DoesNotContain(ReferenceTimes.DayOnlyWarning, Eval(cs, Barrier(), point).Warnings);   // long-lived: no new noise
    }
}
