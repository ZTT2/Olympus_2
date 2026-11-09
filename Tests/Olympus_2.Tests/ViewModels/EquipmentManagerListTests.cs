using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

public class EquipmentManagerListTests
{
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
        db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var vm = new EquipmentManagerViewModel();
        vm.Source.RowSelection!.SelectedIndex = new IndexPath(0);
        vm.UnitList.Clear();
        vm.UnitFilterString = "no such unit";
        Assert.True(vm.SiteHasNoUnits);
        Assert.False(vm.NoUnitsMatch);
    }
}
