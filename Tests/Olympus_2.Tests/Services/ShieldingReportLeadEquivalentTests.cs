using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The shielding report's lead-equivalent notes (WP-01a): an affected barrier prints the corrected note with the value
/// when approved; pending and other barriers print nothing new. A stub rule stands in for the correction.
/// </summary>
[Collection("Shielding constants")]
public class ShieldingReportLeadEquivalentTests
{
    public ShieldingReportLeadEquivalentTests() => ShieldingConstantsService.Reload();

    private static readonly DateTime Today = new(2026, 11, 25);

    [Fact]
    public void An_affected_barrier_gets_the_corrected_note_and_the_others_none()
    {
        var d = LeadEquivalentReviewTests.StoreLegacy(LeadEquivalentReviewTests.Design(null,
            LeadEquivalentReviewTests.Barrier(), LeadEquivalentReviewTests.Barrier(material: "Lead", name: "Lead wall")));
        var stored = d.Barriers[0].RequiredLeadEquivalent!.Value;

        using var _ = ArcherCalculator.UseCustomLeadCredit((_, _, _) => 0.33);
        var note = Assert.Single(ShieldingReportService.CorrectionNotes(d, Today));

        Assert.Same(d.Barriers[0], note.Barrier);
        Assert.Equal(LeadEquivalentReview.CorrectedNote(Today, stored), note.Note);
        Assert.Contains($"value when approved: {stored:0.##} mm Pb", note.Note);
        Assert.Equal(stored, d.Barriers[0].RequiredLeadEquivalent);

        var pdf = ShieldingReportService.GeneratePdf(new ShieldingReportData(new Sites { Name = "Site" },
            new Units { Make = "GE", Model = "M", SerialNumber = "SN" }, d, null, null));
        Assert.NotEmpty(pdf);
    }

    [Fact]
    public void Under_the_legacy_rule_the_report_prints_nothing_new()
    {
        var d = LeadEquivalentReviewTests.StoreLegacy(LeadEquivalentReviewTests.Design());
        using var _ = ArcherCalculator.UseCustomLeadCredit(ArcherCalculator.LegacyCustomLeadCredit);
        Assert.Empty(ShieldingReportService.CorrectionNotes(d, Today));
    }
}
