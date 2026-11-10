using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

public class EquipmentManagerListTests
{
    /// <summary>Adds a site that has no units and returns it with its database id.</summary>
    private static Sites AddSiteWithoutUnits(string name)
    {
        EquipmentManager.AddSite(new Sites
        {
            Name = name, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage",
            State = "Alaska", ZIP = "99501", Shortcode = "TH"
        });
        return EquipmentManager.GetSites().Single(s => s.Name == name);
    }

    [AvaloniaFact]
    public void Empty_states_follow_the_site_and_unit_lists()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();

        var page = new EquipmentManagerViewModel();
        Assert.True(page.HasNoSites);
        Assert.False(page.HasSites);

        var changes = new List<string?>();
        page.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        var site = AddSiteWithoutUnits("Lonely Clinic");
        page.LoadSourceCommand.Execute(null);
        Assert.Contains(nameof(EquipmentManagerViewModel.HasNoSites), changes);
        Assert.True(page.HasSites);
        Assert.False(page.HasNoSites);

        // A selected site with no units shows the "no units" empty state.
        page.SelectSite(GroupedRows.Items(page.SiteGroups).First().SiteID);
        Assert.True(page.SiteHasNoUnits);

        EquipmentManager.DeleteSite(site.SiteID);
        page.LoadSourceCommand.Execute(null);
        Assert.True(page.HasNoSites);
    }

    [AvaloniaFact]
    public void No_sites_match_only_while_a_filter_hides_every_site()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        db.AddSiteAndUnit("Beta Clinic", "SN-B");
        var vm = new EquipmentManagerViewModel();
        Assert.False(vm.NoSitesMatch);

        vm.SiteFilterString = "Alpha";
        Assert.False(vm.NoSitesMatch);

        vm.SiteFilterString = "no such site";
        Assert.True(vm.NoSitesMatch);
        Assert.True(vm.IsFiltering);
        Assert.False(vm.HasNoSites);

        vm.ClearSiteFilterCommand.Execute(null);
        Assert.False(vm.NoSitesMatch);
        Assert.False(vm.IsFiltering);
        Assert.Equal(string.Empty, vm.SiteFilterString);
    }

    [AvaloniaFact]
    public void An_empty_site_list_is_not_a_no_match_state()
    {
        using var db = TestDatabase.Create();
        var vm = new EquipmentManagerViewModel();
        vm.SiteFilterString = "anything";
        Assert.True(vm.HasNoSites);
        Assert.False(vm.NoSitesMatch);
    }

    [AvaloniaFact]
    public void No_units_match_only_while_a_filter_hides_every_unit_of_the_selected_site()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var vm = new EquipmentManagerViewModel();

        vm.UnitFilterString = "no such unit";
        Assert.False(vm.NoUnitsMatch); // no site selected

        vm.SelectSite(GroupedRows.Items(vm.SiteGroups).First().SiteID);
        vm.UnitFilterString = "Ysio";
        Assert.False(vm.NoUnitsMatch);

        vm.UnitFilterString = "no such unit";
        Assert.True(vm.NoUnitsMatch);
        Assert.False(vm.SiteHasNoUnits);

        vm.ClearUnitFilterCommand.Execute(null);
        Assert.False(vm.NoUnitsMatch);
        Assert.False(vm.IsUnitFiltering);
        Assert.Equal(string.Empty, vm.UnitFilterString);
    }

    [AvaloniaFact]
    public void A_site_without_units_is_not_a_no_match_state()
    {
        using var db = TestDatabase.Create();
        AddSiteWithoutUnits("Alpha Clinic");
        var vm = new EquipmentManagerViewModel();
        vm.SelectSite(GroupedRows.Items(vm.SiteGroups).First().SiteID);
        vm.UnitFilterString = "no such unit";
        Assert.True(vm.SiteHasNoUnits);
        Assert.False(vm.NoUnitsMatch);
    }

    private static Sites NewSite(string name, string state, string facility) => new()
    {
        Name = name, FacilityName = facility, AddressLine1 = "1 Main St", City = "Anchorage",
        State = state, ZIP = "99501", Shortcode = name[..2].ToUpperInvariant()
    };

    private static void AddUnit(int? siteId, string modality, string model, string serial, string room = "") =>
        EquipmentManager.AddUnit(new Units
        {
            SiteID = siteId, Modality = modality, Make = "Acme", Model = model, SerialNumber = serial, Room = room
        });

    private static EquipmentManagerViewModel PageWithTwoStates()
    {
        EquipmentManager.AddSite(NewSite("Alpha Clinic", "Alaska", "North Health"));
        EquipmentManager.AddSite(NewSite("Beta Clinic", "Alaska", "North Health"));
        EquipmentManager.AddSite(NewSite("Gamma Clinic", "Texas", "South Health"));
        var sites = EquipmentManager.GetSites().ToDictionary(s => s.Name!, s => s.SiteID);
        AddUnit(sites["Alpha Clinic"], Modalities.MRI, "M1", "SN-1", "Room 1");
        AddUnit(sites["Alpha Clinic"], Modalities.XRayRoom, "X1", "SN-2");
        AddUnit(sites["Alpha Clinic"], Modalities.XRayRoom, "X2", "SN-3");
        AddUnit(sites["Beta Clinic"], Modalities.CT, "C1", "SN-4");
        return new EquipmentManagerViewModel();
    }

    [AvaloniaFact]
    public void Sites_are_grouped_by_state_then_facility_with_counts()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();

        Assert.Equal(new[] { "Alaska (2)", "Texas (1)" }, page.SiteGroups.Select(g => g.Label));
        Assert.Equal(new[] { "North Health (2)" }, page.SiteGroups[0].Children.Select(g => g.Label));
        Assert.Equal(page.SiteList.Count, GroupedRows.Items(page.SiteGroups).Count());
        Assert.Equal("State / facility / site", page.Source.Columns[0].Header?.ToString());
    }

    [AvaloniaFact]
    public void Units_are_grouped_by_modality_in_the_modality_list_order()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();
        Assert.Empty(page.UnitGroups);   // no site selected

        page.SelectSite(page.SiteList.Single(s => s.Name == "Alpha Clinic").SiteID);

        Assert.Equal(new[] { $"{Modalities.XRayRoom} (2)", $"{Modalities.MRI} (1)" },
            page.UnitGroups.Select(g => g.Label));
        Assert.Equal(new[] { "Acme X1", "Acme X2" }, page.UnitGroups[0].Children.Select(c => c.Label));
        Assert.Equal(3, GroupedRows.Items(page.UnitGroups).Count());
        Assert.Equal("Modality / unit", page.SourceUnit.Columns[0].Header?.ToString());
        Assert.Equal(new[] { "Serial Number", "Room" }, Enumerable.Range(1, page.SourceUnit.Columns.Count - 1).Select(i => page.SourceUnit.Columns[i].Header?.ToString()));
    }

    [AvaloniaFact]
    public void Units_with_legacy_modality_spellings_are_grouped_and_found_under_the_canonical_name()
    {
        using var db = TestDatabase.Create();
        EquipmentManager.AddSite(NewSite("Delta Clinic", "Alaska", "North Health"));
        var siteId = EquipmentManager.GetSites().Single(s => s.Name == "Delta Clinic").SiteID;
        AddUnit(siteId, "PET", "P1", "SN-1");
        AddUnit(siteId, Modalities.NMPET, "P2", "SN-2");
        AddUnit(siteId, "Mammography", "MG1", "SN-3");
        var page = new EquipmentManagerViewModel();
        page.SelectSite(siteId);

        Assert.Equal(new[] { $"{Modalities.MammoRoom} (1)", $"{Modalities.NMPET} (2)" }, page.UnitGroups.Select(g => g.Label));

        page.UnitFilterString = "Nuclear Medicine";
        Assert.Equal(new[] { "SN-1", "SN-2" }, GroupedRows.Items(page.UnitGroups).Select(u => u.SerialNumber).Order());
    }

    [AvaloniaFact]
    public void Selecting_a_site_row_loads_its_units_and_a_group_header_selects_nothing()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();
        var beta = page.SiteList.Single(s => s.Name == "Beta Clinic");

        Assert.True(page.SelectSite(beta.SiteID));
        Assert.True(page.FacilitySelected);
        Assert.Equal("Beta Clinic", page.SiteName);
        Assert.Equal(1, page.TotalUnitCount);

        page.Source.RowSelection!.SelectedIndex = new IndexPath(0);   // the "Alaska" header
        Assert.False(page.FacilitySelected);
        Assert.Empty(page.UnitGroups);
    }

    [AvaloniaFact]
    public void The_selected_site_and_unit_survive_the_site_and_unit_filters()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();
        var alpha = page.SiteList.Single(s => s.Name == "Alpha Clinic");
        var mri = page.UnitList.Single(u => u.Modality == Modalities.MRI);
        page.SelectSite(alpha.SiteID);
        page.SelectUnit(mri.id);
        Assert.True(page.UnitSelected);

        page.SiteFilterString = "Alpha";
        Assert.Single(GroupedRows.Items(page.SiteGroups));
        Assert.Equal("Alpha Clinic", page.SiteName);
        Assert.True(page.UnitSelected);

        page.UnitFilterString = "M1";
        Assert.Single(GroupedRows.Items(page.UnitGroups));
        Assert.True(page.UnitSelected);

        page.SiteFilterString = "Gamma";
        Assert.False(page.FacilitySelected);   // the selected site is filtered out
        Assert.Empty(page.UnitGroups);
    }

    [AvaloniaFact]
    public void Revealing_a_site_and_unit_selects_them_and_clears_the_filters()
    {
        using var db = TestDatabase.Create();
        var page = PageWithTwoStates();
        var xray = page.UnitList.First(u => u.Model == "X2");
        var alpha = page.SiteList.Single(s => s.Name == "Alpha Clinic");
        page.SiteFilterString = "Gamma";

        page.Reveal(alpha.SiteID, xray.id);

        Assert.Equal(string.Empty, page.SiteFilterString);
        Assert.Equal("Alpha Clinic", page.SiteName);
        Assert.True(page.UnitSelected);
        Assert.Equal("X2", page.SelectedUnit?.Model);
    }
}
