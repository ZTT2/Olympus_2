using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>Shielding verification barrier sections (Phase 8): inspection, void test threshold and suggestions, worst-of.</summary>
public class VerificationSectionsTests
{
    private static ShieldingVerification Verification(string? nuclide = "Cs-137", double? background = null) => new()
    {
        DesignId = 1, UnitId = 1, Date = new DateTime(2026, 11, 7), Method = VerificationMethods.CheckSource,
        SourceNuclide = nuclide, SourceActivity = 10, SourceActivityUnit = ActivityUnits.MilliCurie, SourceReferenceDate = new DateTime(2026, 11, 7),
        ReadingUnit = ReadingUnits.MicroGrayPerHour, DetectionMode = DetectionModes.Rate, Background = background
    };

    private static ShieldingVerificationBarrier Barrier(string key = "w1", string spec = "1/16 in Pb") =>
        new() { BarrierKey = key, BarrierName = key, Material = "Lead", SpecifiedThickness = spec };

    private static ShieldingInspectionItem Item(string code, string? result, string key = "w1", string? notes = null) =>
        new() { BarrierKey = key, ItemCode = code, Result = result, Notes = notes };

    private static ShieldingVerificationPoint Point(double? shielded, string key = "w1", double open = 1000) =>
        new() { BarrierKey = key, OpenReading = open, ShieldedReading = shielded, SourceDistance = 0.3, DetectorDistance = 0.3 };

    [Fact]
    public void Inspection_is_not_tested_until_answered_then_incomplete_until_every_item_is()
    {
        var b = Barrier();
        Assert.Equal(VerificationResults.NotTested, ShieldingVerificationSections.EvaluateInspection(b, new[] { Item("seams", null, notes: "later") }).Result);

        var partial = ShieldingVerificationSections.EvaluateInspection(b, new[] { Item("seams", "Pass"), Item("frames", "N/A") });
        Assert.Equal(VerificationResults.Incomplete, partial.Result);
        Assert.Contains("2 of 6", partial.Reason);

        var all = InspectionItems.All.Select(i => Item(i.Code, i.Code == InspectionItems.Frames ? "N/A" : "Pass"));
        b.InspectionStage = InspectionStages.Final;
        var pass = ShieldingVerificationSections.EvaluateInspection(b, all);
        Assert.Equal(VerificationResults.Pass, pass.Result);
        Assert.Contains("final", pass.Reason);
        Assert.Contains("2.1 m", pass.Reason);
    }

    [Fact]
    public void A_failed_inspection_item_fails_the_inspection_even_when_others_are_unanswered()
    {
        var e = ShieldingVerificationSections.EvaluateInspection(Barrier(), new[] { Item("penetrations", "Fail", notes: "outlet box unbacked") });
        Assert.Equal(VerificationResults.Fail, e.Result);
        Assert.Contains("penetrations backed (outlet box unbacked)", e.Reason);
    }

    [Fact]
    public void Inspection_height_defaults_to_full_height_for_nuclear_medicine()
    {
        var b = Barrier();
        b.UseDefaultInspectionHeight(nuclearMedicine: true);
        Assert.True(b.InspectionFullHeight);
        Assert.Contains("full height", b.InspectionHeightText);
        b.UseDefaultInspectionHeight(nuclearMedicine: false);
        Assert.Equal(2.1, b.InspectionHeight);
        Assert.Equal("2.1 m", b.InspectionHeightText);
    }

    [Fact]
    public void Any_void_fails_the_void_test_whatever_was_entered()
    {
        var v = Verification();
        var b = Barrier();
        b.VoidTestResult = VerificationResults.Pass;
        var voids = new List<ShieldingVoid> { new() { BarrierKey = "w1", Description = "gap at seam" } };
        var e = ShieldingVerificationSections.EvaluateVoidTest(v, b, new List<ShieldingVerificationPoint>(), voids, null, null);
        Assert.Equal(VerificationResults.Fail, e.Result);
        Assert.Contains("V1 (gap at seam)", e.Reason);

        var clean = ShieldingVerificationSections.EvaluateVoidTest(v, b, new List<ShieldingVerificationPoint>(), new List<ShieldingVoid>(), null, null);
        Assert.Equal(VerificationResults.Pass, clean.Result);
        b.VoidTestResult = null;
        Assert.Equal(VerificationResults.NotTested,
            ShieldingVerificationSections.EvaluateVoidTest(v, b, new List<ShieldingVerificationPoint>(), new List<ShieldingVoid>(), null, null).Result);
    }

    [Fact]
    public void The_threshold_is_twice_the_median_baseline_when_there_is_no_expected_reading()
    {
        var v = Verification(nuclide: null);                                         // no check energy → no expectation
        var points = new List<ShieldingVerificationPoint> { Point(1), Point(2), Point(10) };
        var e = ShieldingVerificationSections.EvaluateVoidTest(v, Barrier(), points, new List<ShieldingVoid>(), null, null);
        Assert.Equal(2, e.Baseline);
        Assert.True(e.BaselineFromPoints);
        Assert.Equal(4, e.Threshold);
        Assert.Equal(new[] { points[2] }, e.SuggestedPoints);                        // 10 > 4

        var b = Barrier();
        b.VoidBaseline = 3;
        b.VoidThresholdFactor = 3;
        var edited = ShieldingVerificationSections.EvaluateVoidTest(v, b, points, new List<ShieldingVoid>(), null, null);
        Assert.False(edited.BaselineFromPoints);
        Assert.Equal(9, edited.Threshold);
    }

    [Fact]
    public void The_threshold_is_the_lower_of_the_baseline_rule_and_the_specification_plus_ten_percent()
    {
        var v = Verification(background: 0.5);
        var b = Barrier();
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out _);
        var expectedNet = ShieldingVerificationSections.ExpectedShieldedForSpecification(v, b, 0.6, energy, null)!.Value;
        Assert.True(expectedNet > 0);

        b.VoidBaseline = expectedNet * 100;                                           // baseline rule far higher
        var e = ShieldingVerificationSections.EvaluateVoidTest(v, b, new List<ShieldingVerificationPoint> { Point(null) }, new List<ShieldingVoid>(), energy, null);
        Assert.Equal(expectedNet * 1.1 + 0.5, e.Threshold!.Value, 9);
        Assert.Contains("specification", e.ThresholdBasis);

        b.VoidBaseline = expectedNet / 10;                                            // baseline rule lower
        var low = ShieldingVerificationSections.EvaluateVoidTest(v, b, new List<ShieldingVerificationPoint> { Point(null) }, new List<ShieldingVoid>(), energy, null);
        Assert.Equal(expectedNet / 5, low.Threshold!.Value, 9);
    }

    [Fact]
    public void A_barrier_takes_the_worst_of_its_tested_sections()
    {
        SectionResult S(string r, string why = "x") => new(r, why);
        var notTested = S(VerificationResults.NotTested);

        var voidFails = ShieldingVerificationSections.Combine(S(VerificationResults.Pass), notTested, S(VerificationResults.Fail, "1 void found."));
        Assert.Equal(VerificationResults.Fail, voidFails.Result);
        Assert.Equal("Void test: 1 void found.", voidFails.Reason);

        var inspectedOnly = ShieldingVerificationSections.Combine(notTested, S(VerificationResults.Pass, "Inspection passed."), notTested);
        Assert.Equal(VerificationResults.Pass, inspectedOnly.Result);
        Assert.Equal("Inspection passed.", inspectedOnly.Reason);                     // one section: its own reason

        Assert.Equal(VerificationResults.Incomplete,
            ShieldingVerificationSections.Combine(S(VerificationResults.Pass), S(VerificationResults.Incomplete), notTested).Result);
        Assert.Equal(VerificationResults.NotTested, ShieldingVerificationSections.Combine(notTested, notTested, notTested).Result);
    }

    [Fact]
    public void Evaluate_combines_points_inspection_and_voids_per_barrier()
    {
        var v = Verification();
        v.Barriers.Add(Barrier("w1"));
        v.Barriers.Add(Barrier("w2"));
        v.Points.Add(new ShieldingVerificationPoint { BarrierKey = "w1", OpenReading = 100, ShieldedReading = 1 });     // passes 1/16 in
        foreach (var item in InspectionItems.All) v.InspectionItems.Add(Item(item.Code, "Pass", "w2"));
        ShieldingVerificationCalculator.Evaluate(v);

        Assert.Equal(VerificationResults.Pass, v.Barriers[0].ThicknessResult);
        Assert.Equal(VerificationResults.NotTested, v.Barriers[0].InspectionResult);
        Assert.Equal(VerificationResults.Pass, v.Barriers[1].Result);                 // inspected only
        Assert.Equal(VerificationResults.Pass, v.Result);

        v.Voids.Add(new ShieldingVoid { BarrierKey = "w1", Description = "nail hole" });
        ShieldingVerificationCalculator.Evaluate(v);
        Assert.Equal(VerificationResults.Fail, v.Barriers[0].Result);
        Assert.Contains("Void test", v.Barriers[0].ResultReason);
        Assert.Equal(VerificationResults.Fail, v.Result);
        Assert.NotNull(v.Barriers[0].VoidThreshold);
    }
}
