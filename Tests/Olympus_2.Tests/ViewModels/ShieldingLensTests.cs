using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Shielding page's cross-site lens (UI/UX unification SHD-01, -02, -04, -07, -08, -09, -10): every design at every site with
/// status pills, the filter bar, the design summary beside the list, the Verifications and Rooms views, the review chip and the
/// hand-off to the Site Workspace's Shielding tab.
/// </summary>
public class ShieldingLensTests
{
    private static int AddDesign(Units unit, string name, string? status = null, DateTime? modified = null) =>
        ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = name, Revision = 1, Status = status, ModifiedDate = modified,
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });

    private static Units AddUnit(Sites site, string serial, string modality, string room)
    {
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = modality, Make = "GE", Model = "Revolution", SerialNumber = serial, Room = room });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private static async Task<ShieldingViewModel> OpenPage()
    {
        var page = new ShieldingViewModel();
        await page.Lens.ApplyFilters();
        return page;
    }

    [AvaloniaFact]
    public async Task The_page_opens_on_every_design_at_every_site_grouped_by_site_with_pills()
    {
        using var db = TestDatabase.Create();
        var (alpha, xray) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (beta, betaUnit) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
        var approved = AddDesign(xray, "Rad room 1", ShieldingManager.ApprovedStatus);
        AddDesign(betaUnit, "Beta room", "Draft");
        ShieldingVerificationManager.Save(new ShieldingVerification
        {
            DesignId = approved, UnitId = xray.id!.Value, Date = new DateTime(2026, 9, 28), Result = VerificationResults.Pass
        });

        var page = await OpenPage();
        var lens = page.Lens;

        Assert.True(page.IsLensOpen);
        Assert.Equal("All sites", lens.ScopeText);
        Assert.Equal(["Alpha Clinic (1)", "Beta Clinic (1)"], lens.Rows.Select(r => r.Label));
        var rad = lens.ShownRows.Single(r => r.DesignName == "Rad room 1");
        Assert.Equal(("Approved", StatusBadgeCell.Ok), (rad.Status.Text, rad.Status.Tone));
        Assert.Equal(("Pass · 2026-09-28", StatusBadgeCell.Ok), (rad.Latest.Text, rad.Latest.Tone));
        var draft = lens.ShownRows.Single(r => r.DesignName == "Beta room");
        Assert.Equal((ShieldingPills.NotVerified, StatusBadgeCell.Neutral), (draft.Latest.Text, draft.Latest.Tone));   // warn only once approved
        Assert.Equal(1, lens.Filters.Chip(ShieldingLensViewModel.NotVerifiedKey)!.Count);
        Assert.Equal("2 of 2 designs", lens.Filters.ResultText);

        // The chips: the Site chip names the scope; Not verified keeps the designs whose latest verification did not pass.
        lens.Filters.Chip(ShieldingLensViewModel.SiteKey)!.Choose("Beta Clinic");
        await lens.ApplyFilters();
        Assert.Equal("Beta Clinic", lens.ScopeText);
        Assert.Equal(["Beta room"], lens.ShownRows.Select(r => r.DesignName));
        lens.Filters.ClearAll();
        lens.Filters.Chip(ShieldingLensViewModel.NotVerifiedKey)!.IsActive = true;
        await lens.ApplyFilters();
        Assert.Equal(["Beta room"], lens.ShownRows.Select(r => r.DesignName));
        lens.Filters.ClearAll();
        lens.Filters.Chip(ShieldingLensViewModel.StatusKey)!.Choose(ShieldingManager.ApprovedStatus);
        await lens.ApplyFilters();
        Assert.Equal(["Rad room 1"], lens.ShownRows.Select(r => r.DesignName));
    }

    [AvaloniaFact]
    public async Task Selecting_a_row_shows_its_summary_beside_the_list_and_the_site_view_stays_one_click_away()
    {
        using var db = TestDatabase.Create();
        var (_, xray) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (_, betaUnit) = db.AddSiteAndUnit("Beta Clinic", "SN-B");
        AddDesign(xray, "Rad room 1");
        var beta = AddDesign(betaUnit, "Beta room", ShieldingManager.ApprovedStatus);

        var page = await OpenPage();
        Assert.True(page.Lens.Select(beta));

        Assert.True(page.IsLensOpen);   // the site view stays hidden
        Assert.True(page.DesignSelected);
        Assert.Equal("Beta room", page.DesignName);
        Assert.Equal(("Approved", StatusBadgeCell.Ok), (page.DesignStatusText, page.DesignStatusTone));
        Assert.Equal("Beta Clinic", page.SiteName);

        page.Lens.ShowInSiteViewCommand.Execute(null);
        Assert.False(page.IsLensOpen);
        Assert.True(page.IsSiteOpen);
        Assert.Equal("Beta room", page.SourceDesign.RowSelection!.SelectedItem?.Design.Name);
        page.ShowSitePickerCommand.Execute(null);   // All sites: back to the lens
        Assert.True(page.IsLensOpen);
    }

    [AvaloniaFact]
    public async Task Enter_opens_the_design_in_the_editor_and_the_row_hands_off_to_the_site_workspace()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var id = AddDesign(unit, "Rad room 1");
        var previous = SiteWorkspaceNavigator.OpenHandler;
        try
        {
            SiteWorkspaceRequest? opened = null;
            SiteWorkspaceNavigator.OpenHandler = r => opened = r;
            var page = await OpenPage();
            Assert.True(page.Lens.Select(id));

            page.Lens.OpenInSiteWorkspaceCommand.Execute(null);
            Assert.Equal(SiteWorkspaceRequest.ShieldingDesign(site.SiteID!.Value, id) with { ReturnLabel = "Shielding · All sites" }, opened);

            page.Lens.OpenCommand.Execute(null);
            Assert.True(page.IsDesignEditorOpen);
            Assert.False(page.IsLensOpen);
            Assert.Equal("Rad room 1", page.DesignEditor!.Name);
        }
        finally
        {
            SiteWorkspaceNavigator.OpenHandler = previous;
        }
    }

    [AvaloniaFact]
    public async Task Rooms_shows_each_shielded_room_of_the_chosen_site_with_its_state_and_starts_a_design_for_an_empty_room()
    {
        using var db = TestDatabase.Create();
        var (site, xray) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var ct = AddUnit(site, "SN-CT", Modalities.CT, "CT 2");
        AddUnit(site, "SN-US", Modalities.Ultrasound, "US 1");   // not shielded: no tile
        AddDesign(xray, "Rad room 1", ShieldingManager.ApprovedStatus);

        var page = await OpenPage();
        var lens = page.Lens;
        lens.Filters.ViewMode = ShieldingLensViewModel.RoomsMode;   // Rooms needs a site
        Assert.True(lens.IsRoomsView);
        Assert.True(lens.ShowRoomsHint);

        lens.Filters.Chip(ShieldingLensViewModel.SiteKey)!.Choose("Alpha Clinic");
        await lens.ApplyFilters();
        Assert.False(lens.ShowRoomsHint);
        Assert.Equal(2, lens.Rooms.Count);
        Assert.Equal("Approved · not verified", lens.Rooms.Single(t => t.Unit.id == xray.id).State.Text);
        var empty = lens.Rooms.Single(t => t.Unit.id == ct.id);
        Assert.Equal(("No design", StatusBadgeCell.Bad), (empty.State.Text, empty.State.Tone));
        Assert.Equal(2, lens.RoomGroups.Count);   // one group per modality

        lens.OpenRoomCommand.Execute(empty);
        Assert.True(page.IsDesignEditorOpen);
        Assert.Equal(ct.id, page.DesignEditor!.UnitId);
    }

    [AvaloniaFact]
    public async Task New_Design_with_no_site_chosen_asks_for_the_site_and_room_then_opens_the_editor()
    {
        using var db = TestDatabase.Create();
        var (site, xray) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var ct = AddUnit(site, "SN-CT", Modalities.CT, "CT 2");
        AddUnit(site, "SN-US", Modalities.Ultrasound, "US 1");   // not shielded: not offered
        db.AddSiteAndUnit("Beta Clinic", "SN-B");

        var page = await OpenPage();
        page.Lens.NewDesignCommand.Execute(null);   // no design selected, no Site chip: the dialog, not silence

        var chooser = page.NewDesignChooser;
        Assert.NotNull(chooser);
        Assert.Null(chooser.SelectedSite);
        Assert.Equal(2, chooser.SiteChoices.Count);
        Assert.False(page.IsDesignEditorOpen);

        chooser.ConfirmCommand.Execute(null);   // nothing chosen: said, not ignored
        Assert.Equal("Choose a site.", chooser.SiteError);

        chooser.SelectedSite = chooser.SiteChoices.Single(s => s.SiteID == site.SiteID);
        Assert.Equal(2, chooser.Rooms.Count);   // the X-ray and CT rooms
        Assert.DoesNotContain(chooser.Rooms, r => r.Unit.Modality == Modalities.Ultrasound);
        chooser.SelectedRoom = chooser.Rooms.Single(r => r.Unit.id == ct.id);
        chooser.ConfirmCommand.Execute(null);

        Assert.True(page.IsDesignEditorOpen);
        Assert.Equal(ct.id, page.DesignEditor!.UnitId);
        Assert.NotEqual(xray.id, page.DesignEditor.UnitId);
    }

    [AvaloniaFact]
    public async Task New_Design_fills_in_the_Site_chip_site()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        db.AddSiteAndUnit("Beta Clinic", "SN-B");

        var page = await OpenPage();
        page.Lens.Filters.Chip(ShieldingLensViewModel.SiteKey)!.Choose("Alpha Clinic");
        await page.Lens.ApplyFilters();
        page.Lens.NewDesignCommand.Execute(null);

        var chooser = page.NewDesignChooser!;
        Assert.Equal(site.SiteID, chooser.SelectedSite?.SiteID);
        Assert.NotNull(chooser.SelectedRoom);   // the site's only shielded room is chosen for you
    }

    [AvaloniaFact]
    public async Task Verifications_lists_every_verification_and_the_review_banner_filters_the_designs()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var id = AddDesign(unit, "Rad room 1", ShieldingManager.ApprovedStatus);
        ShieldingVerificationManager.Save(new ShieldingVerification { DesignId = id, UnitId = unit.id!.Value, Result = VerificationResults.Fail });

        var page = await OpenPage();
        var lens = page.Lens;
        lens.Filters.ViewMode = ShieldingLensViewModel.VerificationsMode;
        await lens.ApplyFilters();
        var row = Assert.Single(lens.ShownVerifications);
        Assert.Equal(("Fail", StatusBadgeCell.Bad), (row.Result.Text, row.Result.Tone));
        Assert.Equal("1 of 1 verification", lens.Filters.ResultText);

        lens.ShowNeedsReviewCommand.Execute(null);
        Assert.True(lens.IsDesignsView);
        Assert.True(lens.Filters.IsOn(ShieldingLensViewModel.NeedsReviewKey));
        await lens.ApplyFilters();
        Assert.Empty(lens.ShownRows);   // no design needs a review here
        Assert.True(lens.NoDesignsMatch);
    }

    [Fact]
    public void Pills_use_one_word_per_state()
    {
        Assert.Equal(("Draft", StatusBadgeCell.Neutral), (ShieldingPills.Design(null).Text, ShieldingPills.Design(null).Tone));
        Assert.Equal(StatusBadgeCell.Neutral, ShieldingPills.DesignTone(ShieldingManager.ArchivedStatus));
        Assert.Equal(StatusBadgeCell.Warn, ShieldingPills.Latest([], ShieldingManager.ApprovedStatus).Tone);
        Assert.Equal(StatusBadgeCell.Warn, ShieldingPills.ResultTone(VerificationResults.Inconclusive));
        Assert.Equal(StatusBadgeCell.Neutral, ShieldingPills.ResultTone(null));
    }
}
