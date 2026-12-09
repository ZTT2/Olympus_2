using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

public class ShieldingListTests
{
    [AvaloniaFact]
    public void HasNoSites_is_true_for_an_empty_database_and_false_with_a_site()
    {
        using (var db = TestDatabase.Create())
            Assert.True(new ShieldingViewModel().HasNoSites);

        using (var db = TestDatabase.Create())
        {
            db.AddSiteAndUnit("Site", "SN-1");
            Assert.False(new ShieldingViewModel().HasNoSites);
        }
    }

    [AvaloniaFact]
    public void Shielding_groups_the_units_by_modality_in_the_listed_order_with_counts()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Site", "SN-1");   // an x-ray room
        foreach (var (modality, serial) in new[] { (Modalities.CT, "SN-CT"), (Modalities.XRayRoom, "SN-XR2"), (Modalities.NMPET, "SN-PET") })
            EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = modality, Make = "GE", Model = "M", SerialNumber = serial, Room = "1" });
        var vm = new ShieldingViewModel();
        GroupedRows.Select(vm.Source, vm.SiteGroups, _ => true);

        var expected = Modalities.All.Where(m => ShieldingOptions.IsShielded(m) && vm.UnitList.Any(u => u.Modality == m))
            .Select(m => $"{m} ({vm.UnitList.Count(u => u.Modality == m)})").ToArray();
        Assert.Equal(expected, vm.UnitGroups.Select(g => g.Label).ToArray());
        Assert.Equal(vm.UnitList.Count(u => ShieldingOptions.IsShielded(u.Modality)), GroupedRows.Items(vm.UnitGroups).Count());
        Assert.Equal(vm.SiteList.Count, GroupedRows.Items(vm.SiteGroups).Count());
    }

    [AvaloniaFact]
    public void Shielding_groups_a_legacy_modality_spelling_under_the_canonical_name()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Site", "SN-1");   // an x-ray room
        foreach (var (modality, serial) in new[] { ("PET", "SN-PET1"), (Modalities.NMPET, "SN-PET2") })
            EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = modality, Make = "GE", Model = "M", SerialNumber = serial, Room = "1" });
        var vm = new ShieldingViewModel();
        GroupedRows.Select(vm.Source, vm.SiteGroups, _ => true);

        Assert.Contains($"{Modalities.NMPET} (2)", vm.UnitGroups.Select(g => g.Label));
        Assert.DoesNotContain(vm.UnitGroups, g => g.Label.StartsWith("PET", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void Shielding_selection_survives_a_reload_and_a_site_filter()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Site", "SN-1");
        var vm = new ShieldingViewModel();
        GroupedRows.Select(vm.Source, vm.SiteGroups, s => s.SiteID == site.SiteID);
        GroupedRows.Select(vm.SourceUnit, vm.UnitGroups, u => u.id == unit.id);
        Assert.True(vm.UnitSelected);

        vm.LoadSourceCommand.Execute(null);
        Assert.True(vm.FacilitySelected);
        Assert.True(vm.UnitSelected);

        vm.SiteFilterString = "Site";
        Assert.True(vm.FacilitySelected);
        Assert.Single(GroupedRows.Items(vm.SiteGroups));
        vm.SiteFilterString = "no such site anywhere";
        Assert.Empty(vm.SiteGroups);
    }

    [AvaloniaFact]
    public void Clear_filter_command_shows_the_sites_again()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Site", "SN-1");
        var vm = new ShieldingViewModel();

        vm.SiteFilterString = "no such site anywhere";
        Assert.True(vm.NoSitesMatch);
        Assert.False(vm.HasNoSites);

        vm.ClearSiteFilterCommand.Execute(null);
        Assert.False(vm.NoSitesMatch);
        Assert.Equal(string.Empty, vm.SiteFilterString);
    }

    [Theory]
    [InlineData("Approved", StatusBadgeCell.Ok)]
    [InlineData("approved", StatusBadgeCell.Ok)]
    [InlineData("In Review", StatusBadgeCell.Info)]
    [InlineData("Archived", StatusBadgeCell.Neutral)]
    [InlineData("Draft", StatusBadgeCell.Neutral)]
    [InlineData("", StatusBadgeCell.Neutral)]
    [InlineData(null, StatusBadgeCell.Neutral)]
    public void Design_status_pill_is_ok_when_approved_and_info_in_review(string? status, string expected)
    {
        Assert.Equal(expected, ShieldingViewModel.DesignStatusBadgeClass(status));
        Assert.Equal(status == "Approved" || status == "approved", ShieldingViewModel.IsApprovedStatus(status));
    }

    private static void SelectDesign(ShieldingViewModel vm, int unitId)
    {
        GroupedRows.Select(vm.Source, vm.SiteGroups, _ => true);
        GroupedRows.Select(vm.SourceUnit, vm.UnitGroups, u => u.id == unitId);
        vm.SourceDesign.RowSelection!.SelectedIndex = new Avalonia.Controls.IndexPath(0);
    }

    [AvaloniaFact]
    public void Verification_shortcuts_open_nothing_without_a_design_a_selection_or_barriers()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Site", "SN-1");
        var vm = new ShieldingViewModel();
        var (window, host) = DialogProbe.Show(vm.Dialog, vm.Toast);

        // No design: nothing to verify.
        Assert.False(vm.DesignSelected);
        vm.NewVerificationCommand.Execute(null);
        vm.DeleteVerificationCommand.Execute(null);
        Assert.False(DialogProbe.IsOpen(host));
        Assert.Equal(0, DialogProbe.ToastCount(window));
        Assert.False(vm.VerificationSelected);

        // A design without barriers: New verification only tells the user why it cannot start.
        ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Empty room", Revision = 1 });
        window.Close();
        vm = new ShieldingViewModel();
        (window, host) = DialogProbe.Show(vm.Dialog, vm.Toast);
        SelectDesign(vm, unit.id!.Value);
        Assert.True(vm.DesignSelected);
        Assert.False(vm.HasDesignBarriers);
        vm.NewVerificationCommand.Execute(null);
        vm.DeleteVerificationCommand.Execute(null);
        Assert.False(DialogProbe.IsOpen(host));
        Assert.Equal(1, DialogProbe.ToastCount(window));
        window.Close();
    }

    [AvaloniaFact]
    public void New_verification_opens_the_start_sheet_for_a_design_with_barriers()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Site", "SN-1");
        ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad room", Revision = 1,
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        var vm = new ShieldingViewModel();
        var (window, host) = DialogProbe.Show(vm.Dialog, vm.Toast);
        SelectDesign(vm, unit.id!.Value);
        Assert.True(vm.HasDesignBarriers);

        vm.NewVerificationCommand.Execute(null);

        // SHD-08: the start questions open in the page's side sheet, not a dialog.
        Assert.True(vm.StartSheet.IsOpen);
        Assert.False(DialogProbe.IsOpen(host));
        window.Close();
    }
}
