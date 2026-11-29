using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>
/// A14-29 (WP-72): the report of an Approved (or Archived) design prints the barrier values stored at approval, and a note
/// when today's calculation gives another result; a Draft or In Review design recalculates as before. The shielding
/// constants are changed in memory to stand in for an edited constants file or an upgrade.
/// </summary>
[Collection("Shielding constants")]
public sealed class ShieldingReportApprovedTests : IDisposable
{
    public ShieldingReportApprovedTests() => ShieldingConstantsService.Reload();

    public void Dispose() => ShieldingConstantsService.Reload();

    /// <summary>A radiographic design whose one primary concrete barrier has table preshielding, its results stored as calculated now.</summary>
    private static ShieldingDesign Stored(string status)
    {
        var d = LeadEquivalentReviewTests.Design(null,
            LeadEquivalentReviewTests.Barrier(preshielding: ShieldingConstantsService.PreshieldTable, custom: null));
        d.Status = status;
        foreach (var b in d.Barriers)
        {
            var r = ShieldingReportService.CalculateBarrier(d, b, null);
            Assert.True(r.Ok, r.Problem);
            b.RequiredThickness = r.RequiredThickness;
            b.RequiredLeadEquivalent = r.RequiredLeadEquivalent;
        }

        Assert.True(d.Barriers[0].RequiredThickness > 0);
        return d;
    }

    /// <summary>Less table preshielding than NCRP 147 Table 4.6, as if the constants file had been edited.</summary>
    private static void ChangeConstants()
    {
        var table = ShieldingConstantsService.Current.Preshielding[ShieldingConstantsService.PreshieldTable];
        table["Concrete"] = 20;
        table["Lead"] = 0.2;
    }

    [Theory]
    [InlineData("Approved")]
    [InlineData("Archived")]
    public void A_reprint_prints_the_stored_values_and_says_today_gives_another_result(string status)
    {
        var d = Stored(status);
        var b = d.Barriers[0];
        var (storedMm, storedPb) = (b.RequiredThickness, b.RequiredLeadEquivalent);
        ChangeConstants();
        var today = ShieldingReportService.CalculateBarrier(d, b, null);
        Assert.NotEqual(storedMm!.Value.ToString("0.##"), today.RequiredThickness!.Value.ToString("0.##"));

        var line = Assert.Single(ShieldingReportService.ReportLines(d, null));

        Assert.Equal(storedMm, line.Result.RequiredThickness);
        Assert.Equal(storedPb, line.Result.RequiredLeadEquivalent);
        Assert.True(line.Result.Ok);
        Assert.Equal(ThicknessParser.AdditionalNeeded(b.Thickness, storedMm, storedPb, b.Material), line.Additional);
        Assert.Equal(ShieldingReportService.ConstantsChangedNote(today, b.Material), line.ApprovalNote);
        Assert.Equal("The calculation has changed since approval: today's calculation gives " +
                     $"{today.RequiredThickness.Value:0.##} mm ({today.RequiredLeadEquivalent!.Value:0.##} mm Pb). " +
                     "The values printed are those stored at approval.", line.ApprovalNote);
        Assert.Equal(storedMm, b.RequiredThickness);   // the loaded barrier is never changed

        Assert.NotEmpty(ShieldingReportService.GeneratePdf(new ShieldingReportData(new Sites { Name = "Site" },
            new Units { Make = "GE", Model = "M", SerialNumber = "SN" }, d, null, null)));
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("In Review")]
    public void A_design_not_yet_approved_still_recalculates_with_todays_constants(string status)
    {
        var d = Stored(status);
        ChangeConstants();
        var today = ShieldingReportService.CalculateBarrier(d, d.Barriers[0], null);

        var line = Assert.Single(ShieldingReportService.ReportLines(d, null));

        Assert.Equal(today, line.Result);
        Assert.Null(line.ApprovalNote);
    }

    [Fact]
    public void An_approved_design_with_unchanged_constants_prints_what_it_printed_before_without_a_note()
    {
        var d = Stored("Approved");
        var today = ShieldingReportService.CalculateBarrier(d, d.Barriers[0], null);

        var line = Assert.Single(ShieldingReportService.ReportLines(d, null));

        Assert.Equal(today.RequiredThickness, line.Result.RequiredThickness);
        Assert.Equal(today.RequiredLeadEquivalent, line.Result.RequiredLeadEquivalent);
        Assert.Equal(today.Detail, line.Result.Detail);
        Assert.Null(line.ApprovalNote);
    }

    [Fact]
    public void An_approved_barrier_with_nothing_stored_prints_todays_calculation_and_says_so()
    {
        var d = Stored("Approved");
        d.Barriers[0].RequiredThickness = null;
        d.Barriers[0].RequiredLeadEquivalent = null;
        var today = ShieldingReportService.CalculateBarrier(d, d.Barriers[0], null);

        var line = Assert.Single(ShieldingReportService.ReportLines(d, null));

        Assert.Equal(today, line.Result);
        Assert.Equal(ShieldingReportService.NoStoredResultNote, line.ApprovalNote);
    }

    [Fact]
    public void An_approved_barrier_corrected_under_D124_keeps_printing_the_corrected_lead_equivalent()
    {
        var d = LeadEquivalentReviewTests.StoreLegacy(LeadEquivalentReviewTests.Design());
        d.Status = "Approved";
        using var _ = ArcherCalculator.UseCustomLeadCredit((_, _, _) => 0.33);
        var today = ShieldingReportService.CalculateBarrier(d, d.Barriers[0], null);
        Assert.NotEqual(d.Barriers[0].RequiredLeadEquivalent, today.RequiredLeadEquivalent);

        var line = Assert.Single(ShieldingReportService.ReportLines(d, null));

        Assert.Equal(today.RequiredLeadEquivalent, line.Result.RequiredLeadEquivalent);
        Assert.Equal(today.RequiredThickness!.Value, line.Result.RequiredThickness!.Value, 12);
        Assert.Null(line.ApprovalNote);
        Assert.Single(ShieldingReportService.CorrectionNotes(d, DateTime.Today));
    }

    [Fact]
    public void An_approved_outside_design_is_printed_as_before()
    {
        var d = LeadEquivalentReviewTests.Design(ShieldingOptions.MethodOutside);
        d.Status = "Approved";
        d.Barriers[0].RequiredByDesigner = "1.5 mm Pb";
        d.Barriers[0].RequiredThickness = 9;   // never printed for an outside design
        var today = ShieldingReportService.CalculateBarrier(d, d.Barriers[0], null);

        var line = Assert.Single(ShieldingReportService.ReportLines(d, null));

        Assert.Equal(today, line.Result);
        Assert.Null(line.ApprovalNote);
    }

    [Fact]
    public void Characterisation_a_draft_prints_exactly_the_barrier_calculation()
    {
        foreach (var method in new string?[] { null, ShieldingOptions.MethodCt })
        {
            var d = LeadEquivalentReviewTests.Design(method, LeadEquivalentReviewTests.Barrier(),
                LeadEquivalentReviewTests.Barrier(material: "Lead", type: "Secondary", name: "South"));
            var lines = ShieldingReportService.ReportLines(d, null);
            Assert.Equal(d.Barriers.Select(b => ShieldingReportService.CalculateBarrier(d, b, null)), lines.Select(l => l.Result));
        }
    }
}
