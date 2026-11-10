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
    [InlineData("Approved", StatusBadgeCell.Accent)]
    [InlineData("approved", StatusBadgeCell.Accent)]
    [InlineData("Draft", StatusBadgeCell.Neutral)]
    [InlineData("", StatusBadgeCell.Neutral)]
    [InlineData(null, StatusBadgeCell.Neutral)]
    public void Design_status_badge_is_accent_only_when_approved(string? status, string expected)
    {
        Assert.Equal(expected, ShieldingViewModel.DesignStatusBadgeClass(status));
        Assert.Equal(status == "Approved" || status == "approved", ShieldingViewModel.IsApprovedStatus(status));
    }

    [AvaloniaFact]
    public void Verification_shortcuts_do_nothing_without_a_selection_or_barriers()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Site", "SN-1");
        var vm = new ShieldingViewModel();

        Assert.False(vm.HasDesignBarriers);
        Assert.False(vm.CanDeleteVerification);
        vm.NewVerificationCommand.Execute(null);
        vm.DeleteVerificationCommand.Execute(null);
        Assert.False(vm.VerificationSelected);
    }
}
