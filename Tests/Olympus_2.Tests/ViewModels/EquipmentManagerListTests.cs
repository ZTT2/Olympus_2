using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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
        page.Source.RowSelection!.SelectedIndex = new IndexPath(0);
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

        vm.Source.RowSelection!.SelectedIndex = new IndexPath(0);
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
        vm.Source.RowSelection!.SelectedIndex = new IndexPath(0);
        vm.UnitFilterString = "no such unit";
        Assert.True(vm.SiteHasNoUnits);
        Assert.False(vm.NoUnitsMatch);
    }
}
