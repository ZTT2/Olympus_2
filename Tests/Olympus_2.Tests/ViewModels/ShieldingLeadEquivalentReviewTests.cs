using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Services;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The lead-equivalent review on screen (WP-01a): the Shielding page's banner and its details pane showing corrected
/// copies, the review dialog with Recalculate, the design editor's note, and what a failed load shows. A stub rule
/// stands in for the correction.
/// </summary>
[Collection("Shielding constants")]
public class ShieldingLeadEquivalentReviewTests
{
    public ShieldingLeadEquivalentReviewTests() => ShieldingConstantsService.Reload();

    private static IDisposable CorrectionStub() => ArcherCalculator.UseCustomLeadCredit((_, _, _) => 0.33);

    private static int AddDesign(int unitId, string name, string status, params ShieldingBarrier[] barriers)
    {
        var d = LeadEquivalentReviewTests.StoreLegacy(LeadEquivalentReviewTests.Design(null, barriers));
        d.DesignID = null;
        d.UnitID = unitId;
        d.Name = name;
        d.Status = status;
        d.DesignType = ShieldingOptions.DesignTypes[0];
        return ShieldingManager.AddDesign(d);
    }

    private static User Client() => new() { UserId = 99, Username = "client.review", FirstName = "Clara", AccessLevel = AccessLevels.Client };

    private static void SelectDesign(ShieldingViewModel vm, int unitId)
    {
        GroupedRows.Select(vm.Source, vm.SiteGroups, _ => true);
        GroupedRows.Select(vm.SourceUnit, vm.UnitGroups, u => u.id == unitId);
        vm.SourceDesign.RowSelection!.SelectedIndex = new Avalonia.Controls.IndexPath(0);
    }

    // ------------------------------------------------------------------ the page

    [AvaloniaFact]
    public void The_page_shows_the_banner_and_the_corrected_copy_without_changing_the_saved_barrier()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Rad room", "Approved", LeadEquivalentReviewTests.Barrier());
        var stored = ShieldingManager.GetDesign(id)!.Barriers[0].RequiredLeadEquivalent;

        using var _ = CorrectionStub();
        var corrected = LeadEquivalentReview.ReviewDesign(ShieldingManager.GetDesign(id)!).Single().Corrected;
        var page = new ShieldingViewModel();

        Assert.Equal(1, page.LeadEquivalentReviewCount);
        Assert.True(page.ShowLeadEquivalentReview);
        Assert.Equal("1 barrier needs a lead-equivalent review", page.LeadEquivalentReviewText);

        SelectDesign(page, unit.id!.Value);
        var shown = Assert.Single(page.DesignBarriers);
        Assert.Equal(corrected, shown.Barrier.RequiredLeadEquivalent);
        Assert.True(shown.Barrier.NeedsMoreShielding);
        Assert.StartsWith("Lead equivalent recalculated ", shown.Note);
        Assert.Equal(stored, ShieldingManager.GetDesign(id)!.Barriers[0].RequiredLeadEquivalent);
        Assert.False(page.Loading.HasError);
    }

    [AvaloniaFact]
    public void Without_listed_barriers_the_banner_is_hidden_and_the_barriers_have_no_note()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        AddDesign(unit.id!.Value, "Lead room", "Draft", LeadEquivalentReviewTests.Barrier(material: "Lead"));

        using var _ = CorrectionStub();
        var page = new ShieldingViewModel();
        SelectDesign(page, unit.id!.Value);

        Assert.Equal(0, page.LeadEquivalentReviewCount);
        Assert.False(page.ShowLeadEquivalentReview);
        Assert.Null(Assert.Single(page.DesignBarriers).Note);
    }

    [AvaloniaFact]
    public void A_client_never_sees_the_banner()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        AddDesign(unit.id!.Value, "Rad room", "Approved", LeadEquivalentReviewTests.Barrier());
        GlobalConfig.currentUser = Client();
        try
        {
            using var _ = CorrectionStub();
            var page = new ShieldingViewModel();
            Assert.False(page.ShowLeadEquivalentReview);
            Assert.Equal(0, page.LeadEquivalentReviewCount);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_failed_scan_keeps_the_count_and_shows_the_load_error()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        AddDesign(unit.id!.Value, "Rad room", "Approved", LeadEquivalentReviewTests.Barrier());

        using var _ = CorrectionStub();
        var page = new ShieldingViewModel();
        Assert.Equal(1, page.LeadEquivalentReviewCount);

        db.RenameTable("ShieldingBarriers", "ShieldingBarriers_x");
        page.LoadSourceCommand.Execute(null);
        Assert.True(page.Loading.HasError);
        Assert.Equal(1, page.LeadEquivalentReviewCount);

        db.RenameTable("ShieldingBarriers_x", "ShieldingBarriers");
        page.Loading.RetryCommand.Execute(null);
        Assert.False(page.Loading.HasError);
        Assert.Equal(1, page.LeadEquivalentReviewCount);
    }

    // ------------------------------------------------------------------ the dialog

    [AvaloniaFact]
    public void The_dialog_ranks_the_barriers_offers_recalculate_for_drafts_and_marks_corrected_verifications()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var approved = AddDesign(unit.id!.Value, "Approved room", "Approved", LeadEquivalentReviewTests.Barrier(thickness: "10 mm Pb", name: "Thick"));
        var draft = AddDesign(unit.id!.Value, "Draft room", "Draft", LeadEquivalentReviewTests.Barrier(thickness: "0.5 mm Pb", name: "Thin"));
        var verification = new ShieldingVerification
        {
            DesignId = draft, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7),
            Barriers = SeededUnderLegacyRule(draft)
        };
        ShieldingVerificationManager.Save(verification);

        using var _ = CorrectionStub();
        var recalculated = 0;
        var vm = new ShieldingLeadEquivalentReviewViewModel(new DialogManager(), () => recalculated++);

        Assert.Equal(["Thin", "Thick"], vm.Barriers.Select(b => b.BarrierName));
        Assert.True(vm.Barriers[0].PossiblyUnderShielded);
        Assert.Equal("Draft room", vm.Barriers[0].DesignName);
        Assert.EndsWith(" mm Pb", vm.Barriers[0].CorrectedText);
        Assert.False(vm.ShowEmpty);

        var draftRow = vm.Designs.Single(d => d.DesignId == draft);
        var approvedRow = vm.Designs.Single(d => d.DesignId == approved);
        Assert.True(draftRow.CanRecalculate);
        Assert.False(approvedRow.CanRecalculate);
        Assert.Equal("Approved designs change only through the normal edit", approvedRow.Reason);

        var seen = Assert.Single(vm.Verifications);
        Assert.Contains($"(#{verification.Id})", seen.Title);
        Assert.False(seen.DesignCorrected);
        var corrected = vm.Barriers[0].Entry.Corrected;

        vm.RecalculateCommand.Execute(draftRow);

        Assert.Equal("1 barrier recalculated in Draft room", vm.Message);
        Assert.Equal(1, recalculated);
        Assert.Equal(corrected, ShieldingManager.GetDesign(draft)!.Barriers[0].RequiredLeadEquivalent);
        Assert.Equal(["Thick"], vm.Barriers.Select(b => b.BarrierName));
        Assert.DoesNotContain(vm.Designs, d => d.DesignId == draft);
        var kept = Assert.Single(vm.Verifications);
        Assert.True(kept.DesignCorrected);
        Assert.StartsWith("Design value since corrected to ", kept.CorrectedText);
        var reopened = new ShieldingLeadEquivalentReviewViewModel(new DialogManager());   // found from the data, not the session
        Assert.True(Assert.Single(reopened.Verifications).DesignCorrected);

        vm.RecalculateCommand.Execute(approvedRow);   // not a draft: nothing happens
        Assert.Equal(1, recalculated);
    }

    [AvaloniaFact]
    public void The_rule_in_force_lists_a_stored_legacy_barrier_with_its_corrected_value_and_recalculate()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        AddDesign(unit.id!.Value, "Rad room", "Draft", LeadEquivalentReviewTests.Barrier());

        var vm = new ShieldingLeadEquivalentReviewViewModel(new DialogManager());

        Assert.EndsWith(" mm Pb", Assert.Single(vm.Barriers).CorrectedText);
        Assert.True(Assert.Single(vm.Designs).CanRecalculate);
    }

    [AvaloniaFact]
    public void A_refused_recalculate_shows_the_message_and_changes_nothing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var draft = AddDesign(unit.id!.Value, "Draft room", "Draft", LeadEquivalentReviewTests.Barrier());
        var stored = ShieldingManager.GetDesign(draft)!.Barriers[0].RequiredLeadEquivalent;

        using var _ = CorrectionStub();
        var recalculated = 0;
        var vm = new ShieldingLeadEquivalentReviewViewModel(new DialogManager(), () => recalculated++);
        GlobalConfig.currentUser = Client();
        try
        {
            vm.RecalculateCommand.Execute(vm.Designs.Single());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.False(string.IsNullOrWhiteSpace(vm.Message));
        Assert.Equal(0, recalculated);
        Assert.Equal(stored, ShieldingManager.GetDesign(draft)!.Barriers[0].RequiredLeadEquivalent);
        Assert.Single(vm.Barriers);
    }

    [AvaloniaFact]
    public void A_failed_load_shows_the_error_not_the_empty_list_and_retry_loads_it()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        AddDesign(unit.id!.Value, "Rad room", "Approved", LeadEquivalentReviewTests.Barrier());

        using var _ = CorrectionStub();
        db.RenameTable("ShieldingBarriers", "ShieldingBarriers_x");
        var vm = new ShieldingLeadEquivalentReviewViewModel(new DialogManager());
        Assert.True(vm.Loading.HasError);
        Assert.False(vm.ShowEmpty);
        Assert.Empty(vm.Barriers);

        db.RenameTable("ShieldingBarriers_x", "ShieldingBarriers");
        vm.Loading.RetryCommand.Execute(null);
        Assert.False(vm.Loading.HasError);
        Assert.Single(vm.Barriers);
    }

    // ------------------------------------------------------------------ the design editor

    [AvaloniaFact]
    public void The_design_editor_shows_the_note_in_the_required_detail()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Rad room", "Approved", LeadEquivalentReviewTests.Barrier(),
            LeadEquivalentReviewTests.Barrier(material: "Lead", name: "Lead wall"));

        using var _ = CorrectionStub();
        var editor = new ShieldingDesignEditorViewModel(ShieldingEditorMode.View, site, unit, ShieldingManager.GetDesign(id), new DialogManager());

        Assert.StartsWith("Lead equivalent recalculated ", editor.Barriers[0].RequiredDetail);
        Assert.Null(editor.Barriers[1].CorrectionNote);
        Assert.DoesNotContain("Lead equivalent recalculated", editor.Barriers[1].RequiredDetail ?? "");
    }

    /// <summary>A verification's barriers as seeded before the correction (the legacy rule in force).</summary>
    private static List<ShieldingVerificationBarrier> SeededUnderLegacyRule(int designId)
    {
        using var _ = ArcherCalculator.UseCustomLeadCredit(ArcherCalculator.LegacyCustomLeadCredit);
        return ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(designId)!);
    }
}
