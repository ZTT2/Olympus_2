using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The review of saved lead equivalents around the A14-21 correction (WP-01a): which barriers are affected, pending or
/// differ, the display copy and its note, and the values a new verification is seeded with. A stub rule stands in for
/// the correction (WP-01b).
/// </summary>
[Collection("Shielding constants")]
public class LeadEquivalentReviewTests
{
    public LeadEquivalentReviewTests() => ShieldingConstantsService.Reload();

    private static IDisposable CorrectionStub() => ArcherCalculator.UseCustomLeadCredit((_, _, _) => 0);

    internal static ShieldingBarrier Barrier(string material = "Concrete", string? preshielding = ShieldingConstantsService.PreshieldCustom,
        double? custom = 30, string type = "Primary", string? thickness = "0.5 mm Pb", string name = "North") => new()
    {
        Name = name, BarrierType = type, Material = material, Distance = 2, OccupancyFactor = 1, UseFactor = 1, DesignGoal = 0.02,
        Preshielding = preshielding, PreshieldingCustom = custom, Thickness = thickness
    };

    internal static ShieldingDesign Design(string? method = null, params ShieldingBarrier[] barriers)
    {
        var d = new ShieldingDesign
        {
            DesignID = 7, Name = "Room", Status = "Draft", CalculationMethod = method, WorkloadDistribution = "Rad Room (floor or other barriers)",
            PatientsPerWeek = 125, BeamKvp = 80, HeadProceduresPerWeek = 40, BodyProceduresPerWeek = 100, CtKvp = 120,
            Barriers = barriers.Length == 0 ? [Barrier()] : [.. barriers]
        };
        return d;
    }

    /// <summary>Stores each barrier's results as the program calculated them before the correction.</summary>
    internal static ShieldingDesign StoreLegacy(ShieldingDesign d)
    {
        using (ArcherCalculator.UseCustomLeadCredit(ArcherCalculator.LegacyCustomLeadCredit))
            foreach (var b in d.Barriers)
            {
                var r = ShieldingReportService.CalculateBarrier(d, b, null);
                b.RequiredThickness = r.RequiredThickness;
                b.RequiredLeadEquivalent = r.RequiredLeadEquivalent;
            }

        return d;
    }

    [Fact]
    public void An_affected_barrier_shows_the_corrected_value_and_loses_its_pass_and_the_loaded_barrier_is_unchanged()
    {
        var d = StoreLegacy(Design());
        var loaded = d.Barriers[0];
        Assert.True(loaded.RequiredThickness > 0);
        Assert.Equal("Existing is sufficient", loaded.AdditionalText);
        Assert.True(loaded.IsShieldingEnough);
        var stored = loaded.RequiredLeadEquivalent;

        using var _ = CorrectionStub();
        var entry = Assert.Single(LeadEquivalentReview.ReviewDesign(d));
        Assert.Equal(LeadEquivalentReviewState.Affected, entry.State);
        Assert.True(entry.Corrected > 0.5, $"corrected {entry.Corrected}");
        Assert.True(entry.PossiblyUnderShielded);
        Assert.Equal(7, entry.DesignId);

        var shown = LeadEquivalentReview.ForDisplay(d, loaded, new DateTime(2026, 11, 25));
        Assert.NotSame(loaded, shown.Barrier);
        Assert.Equal(entry.Corrected, shown.Barrier.RequiredLeadEquivalent);
        Assert.StartsWith("Add ", shown.Barrier.AdditionalText);
        Assert.True(shown.Barrier.NeedsMoreShielding);
        Assert.False(shown.Barrier.IsShieldingEnough);
        Assert.Equal($"Lead equivalent recalculated {new DateTime(2026, 11, 25):d} (software correction); value when approved: " +
                     $"{stored!.Value:0.##} mm Pb", shown.Note);

        Assert.Equal(stored, loaded.RequiredLeadEquivalent);
        Assert.Equal("Existing is sufficient", loaded.AdditionalText);
    }

    [Fact]
    public void The_rule_in_force_corrects_a_stored_legacy_value_and_the_legacy_rule_lists_nothing()
    {
        var d = StoreLegacy(Design());
        var entry = Assert.Single(LeadEquivalentReview.ReviewDesign(d));
        Assert.Equal(LeadEquivalentReviewState.Affected, entry.State);
        Assert.Equal(entry.Corrected, LeadEquivalentReview.ForDisplay(d, d.Barriers[0]).Barrier.RequiredLeadEquivalent);

        using var _ = ArcherCalculator.UseCustomLeadCredit(ArcherCalculator.LegacyCustomLeadCredit);
        Assert.Empty(LeadEquivalentReview.ReviewDesign(d));
        Assert.Null(LeadEquivalentReview.ForDisplay(d, d.Barriers[0]).Note);
    }

    public static TheoryData<string> NeverListed() => new()
    {
        "lead barrier", "table preshielding", "no custom amount", "secondary", "nuclear medicine", "CT", "outside"
    };

    [Theory]
    [MemberData(nameof(NeverListed))]
    public void Barriers_the_correction_does_not_concern_are_never_listed(string kind)
    {
        var d = kind switch
        {
            "lead barrier" => Design(null, Barrier(material: "Lead")),
            "table preshielding" => Design(null, Barrier(preshielding: ShieldingConstantsService.PreshieldTable, custom: null)),
            "no custom amount" => Design(null, Barrier(custom: 0)),
            "secondary" => Design(null, Barrier(type: "Secondary")),
            "nuclear medicine" => Design(ShieldingOptions.MethodNuclearMedicine),
            "CT" => Design(ShieldingOptions.MethodCt),
            _ => Design(ShieldingOptions.MethodOutside)
        };
        StoreLegacy(d);
        d.Barriers[0].RequiredLeadEquivalent = 0.37;

        using var _ = CorrectionStub();
        Assert.Empty(LeadEquivalentReview.ReviewDesign(d));
        Assert.Null(LeadEquivalentReview.ForDisplay(d, d.Barriers[0]).Note);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stored_value_matching_neither_calculation_differs(bool corrected)
    {
        var d = StoreLegacy(Design());
        d.Barriers[0].RequiredLeadEquivalent = 5;

        using var _ = corrected ? CorrectionStub() : null;
        var entry = Assert.Single(LeadEquivalentReview.ReviewDesign(d));
        Assert.Equal(LeadEquivalentReviewState.Differs, entry.State);
        Assert.Equal(5, entry.Stored);
        Assert.Equal(5, LeadEquivalentReview.ForDisplay(d, d.Barriers[0]).Barrier.RequiredLeadEquivalent);
    }

    [Fact]
    public void A_stored_value_already_corrected_is_not_listed()
    {
        var d = StoreLegacy(Design());
        using var _ = CorrectionStub();
        d.Barriers[0].RequiredLeadEquivalent = LeadEquivalentReview.ReviewDesign(d).Single().Corrected;

        Assert.Empty(LeadEquivalentReview.ReviewDesign(d));
    }

    [Fact]
    public void A_new_verification_of_an_affected_design_is_seeded_with_the_corrected_value()
    {
        var d = StoreLegacy(Design(null, Barrier(), Barrier(type: "Secondary", name: "South")));
        d.Barriers[1].RequiredLeadEquivalent = 0.42;

        using var _ = CorrectionStub();
        var corrected = LeadEquivalentReview.ReviewDesign(d).Single().Corrected;
        var seeded = ShieldingVerificationManager.BarriersFromDesign(d);

        Assert.Equal(corrected, seeded.Single(b => b.BarrierKey == "North").RequiredLeadEquivalent);
        Assert.Equal(0.42, seeded.Single(b => b.BarrierKey == "South").RequiredLeadEquivalent);
        Assert.NotEqual(corrected, d.Barriers[0].RequiredLeadEquivalent);
    }

    [Theory]
    [InlineData(ShieldingOptions.MethodNuclearMedicine)]
    [InlineData(ShieldingOptions.MethodCt)]
    [InlineData(ShieldingOptions.MethodOutside)]
    public void Nm_ct_and_outside_designs_seed_exactly_the_stored_values(string method)
    {
        var d = StoreLegacy(Design());
        var stored = d.Barriers[0].RequiredLeadEquivalent;
        using var _ = CorrectionStub();
        Assert.Equal(LeadEquivalentReviewState.Affected, LeadEquivalentReview.ReviewDesign(d).Single().State);   // radiographic: corrected

        d.CalculationMethod = method;
        Assert.Equal(stored, ShieldingVerificationManager.BarriersFromDesign(d).Single().RequiredLeadEquivalent);
    }

    [Fact]
    public void Under_the_legacy_rule_a_barrier_seeds_the_stored_value()
    {
        var d = StoreLegacy(Design());
        using var _ = ArcherCalculator.UseCustomLeadCredit(ArcherCalculator.LegacyCustomLeadCredit);

        Assert.Equal(d.Barriers[0].RequiredLeadEquivalent, ShieldingVerificationManager.BarriersFromDesign(d).Single().RequiredLeadEquivalent);
    }

    [Fact]
    public void Possibly_under_shielded_barriers_rank_first()
    {
        var d = StoreLegacy(Design(null, Barrier(thickness: "10 mm Pb", name: "Thick"), Barrier(thickness: "0.5 mm Pb", name: "Thin"),
            Barrier(thickness: "6 in", name: "Unread")));

        using var _ = CorrectionStub();
        var entries = LeadEquivalentReview.Rank(LeadEquivalentReview.ReviewDesign(d));

        Assert.Equal(["Thin", "Thick", "Unread"], entries.Select(e => e.BarrierName));
        Assert.Equal([true, false, false], entries.Select(e => e.PossiblyUnderShielded));
    }

    [Fact]
    public void The_specified_lead_thickness_also_counts()
    {
        var b = Barrier(thickness: null);
        b.SpecifiedThickness = "0.5 mm Pb";
        var d = StoreLegacy(Design(null, b));

        using var _ = CorrectionStub();
        Assert.True(LeadEquivalentReview.ReviewDesign(d).Single().PossiblyUnderShielded);
    }
}
