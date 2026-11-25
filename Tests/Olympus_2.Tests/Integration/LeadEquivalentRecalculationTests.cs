using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Services;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Saved lead equivalents around the A14-21 correction (WP-01a): the scan over all designs, the verifications beside
/// them, and Recalculate on a draft design with its one audit row per changed barrier.
/// </summary>
[Collection("Shielding constants")]
public class LeadEquivalentRecalculationTests
{
    public LeadEquivalentRecalculationTests() => ShieldingConstantsService.Reload();

    private static IDisposable CorrectionStub() => ArcherCalculator.UseCustomLeadCredit((_, _, _) => 0);

    private static int AddDesign(int unitId, string status = "Draft", params ShieldingBarrier[] barriers)
    {
        var d = LeadEquivalentReviewTests.StoreLegacy(LeadEquivalentReviewTests.Design(null, barriers));
        d.DesignID = null;
        d.UnitID = unitId;
        d.Status = status;
        d.DesignType = ShieldingOptions.DesignTypes[0];
        return ShieldingManager.AddDesign(d);
    }

    private static List<AuditEntry> Corrections(int designId) =>
        AuditTrail.For(ShieldingManager.DesignEntity, designId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Where(e => e.Action == AuditTrail.Corrected).ToList();

    [Fact]
    public void Recalculate_corrects_each_affected_barrier_once_with_one_audit_row()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Draft", LeadEquivalentReviewTests.Barrier(),
            LeadEquivalentReviewTests.Barrier(type: "Secondary", name: "South"));
        var before = ShieldingManager.GetDesign(id)!;

        using var _ = CorrectionStub();
        var corrected = LeadEquivalentReview.ReviewDesign(before).Single().Corrected;

        Assert.Equal(1, ShieldingManager.RecalculateLeadEquivalents(id));

        var after = ShieldingManager.GetDesign(id)!;
        Assert.Equal(corrected, after.Barriers.Single(b => b.Name == "North").RequiredLeadEquivalent);
        Assert.Equal(before.Barriers.Single(b => b.Name == "South").RequiredLeadEquivalent,
            after.Barriers.Single(b => b.Name == "South").RequiredLeadEquivalent);
        Assert.Equal(before.Barriers.Select(b => b.BarrierID), after.Barriers.Select(b => b.BarrierID));
        Assert.Empty(LeadEquivalentReview.ReviewDesign(after));
        Assert.True(after.ModifiedDate > before.ModifiedDate);

        var row = Assert.Single(Corrections(id));
        Assert.Equal("Barrier North#1 · RequiredLeadEquivalent", row.Field);
        Assert.Equal(before.Barriers[0].RequiredLeadEquivalent!.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture), row.OldValue);
        Assert.StartsWith(corrected.ToString("R", System.Globalization.CultureInfo.InvariantCulture), row.NewValue);
        Assert.Contains("A14-21 correction", row.NewValue);
        Assert.Single(AuditTrail.For(ShieldingManager.DesignEntity, id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            e => e.Action != AuditTrail.Created);

        Assert.Equal(0, ShieldingManager.RecalculateLeadEquivalents(id));
        Assert.Single(Corrections(id));
    }

    [Fact]
    public void Under_the_legacy_rule_recalculate_changes_nothing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value);
        var stored = ShieldingManager.GetDesign(id)!.Barriers[0].RequiredLeadEquivalent;
        using var legacy = ArcherCalculator.UseCustomLeadCredit(ArcherCalculator.LegacyCustomLeadCredit);

        Assert.Equal(0, ShieldingManager.RecalculateLeadEquivalents(id));
        Assert.Equal(stored, ShieldingManager.GetDesign(id)!.Barriers[0].RequiredLeadEquivalent);
        Assert.Empty(Corrections(id));
    }

    [Theory]
    [InlineData("Approved")]
    [InlineData("In Review")]
    [InlineData("Archived")]
    public void Only_a_draft_design_can_be_recalculated(string status)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, status);
        var stored = ShieldingManager.GetDesign(id)!.Barriers[0].RequiredLeadEquivalent;

        using var _ = CorrectionStub();
        Assert.Throws<InvalidOperationException>(() => ShieldingManager.RecalculateLeadEquivalents(id));
        Assert.Equal(stored, ShieldingManager.GetDesign(id)!.Barriers[0].RequiredLeadEquivalent);
        Assert.Empty(Corrections(id));
    }

    [Fact]
    public void The_scan_lists_every_design_with_the_under_shielded_first_and_the_verification_snapshots_beside_them()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var thick = AddDesign(unit.id!.Value, "Approved", LeadEquivalentReviewTests.Barrier(thickness: "10 mm Pb", name: "Thick"));
        var thin = AddDesign(unit.id!.Value, "Approved", LeadEquivalentReviewTests.Barrier(thickness: "0.5 mm Pb", name: "Thin"));
        AddDesign(unit.id!.Value, "Approved", LeadEquivalentReviewTests.Barrier(material: "Lead", name: "Lead"));
        var verification = new ShieldingVerification
        {
            DesignId = thin, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7),
            Barriers = SeededUnderLegacyRule(thin)
        };
        ShieldingVerificationManager.Save(verification);
        var snapshot = verification.Barriers.Single().RequiredLeadEquivalent;

        using var _ = CorrectionStub();
        var entries = LeadEquivalentReview.ScanAllDesigns();

        Assert.Equal([thin, thick], entries.Select(e => e.DesignId));
        Assert.All(entries, e => Assert.Equal(LeadEquivalentReviewState.Affected, e.State));
        var seen = Assert.Single(LeadEquivalentReview.ScanVerifications());
        Assert.Equal(verification.Id, seen.VerificationId);
        Assert.Equal(snapshot, seen.SnapshotRequiredLeadEquivalent);
        Assert.Equal(entries[0].Corrected, seen.Corrected);
        Assert.False(seen.DesignCorrected);
        Assert.Equal(snapshot, ShieldingVerificationManager.Get(verification.Id!.Value)!.Barriers.Single().RequiredLeadEquivalent);
    }

    /// <summary>A verification's barriers as seeded before the correction (the legacy rule in force).</summary>
    private static List<ShieldingVerificationBarrier> SeededUnderLegacyRule(int designId)
    {
        using var _ = ArcherCalculator.UseCustomLeadCredit(ArcherCalculator.LegacyCustomLeadCredit);
        return ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(designId)!);
    }
}
