using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>Retire Unit…, Return to Service, Duplicate Unit and the units list's Show retired units (<see cref="UnitLifecycleFlow"/>).</summary>
public partial class EquipmentManagerViewModel
{
    /// <summary>Retired units are left out of the units list unless this is ticked.</summary>
    [ObservableProperty] private bool _showRetired;

    /// <summary>The selected unit is retired: its menu offers Return to Service instead of Retire Unit….</summary>
    [ObservableProperty] private bool _selectedUnitIsRetired;

    /// <summary>The selected site has a retired unit (Show retired units is offered only then).</summary>
    public bool SiteHasRetiredUnits => SelectedSiteId is { } siteId && UnitList.Any(u => u.SiteID == siteId && u.IsRetired);

    partial void OnShowRetiredChanged(bool value) => ApplyUnitFilter();

    [RelayCommand]
    private void RetireSelectedUnit() => RetireSelectedUnitOrReplace(addReplacement: false);

    /// <summary>Retire Unit…; Replace Unit… (EQM.11) opens it with "Add replacement unit now…" chosen.</summary>
    private void RetireSelectedUnitOrReplace(bool addReplacement)
    {
        if (IsReadOnly || SelectedSite is not { } site || SelectedUnitItem is not { } unit || unit.IsRetired) return;
        UnitLifecycleFlow.Retire(Dialog, site, unit, UnitList.Where(u => u.SiteID == site.SiteID).ToList(), NotifyUser, RefreshUnits, addReplacement);
    }

    [RelayCommand]
    private void ReturnSelectedUnitToService()
    {
        if (IsReadOnly || SelectedUnitItem is not { } unit || !unit.IsRetired) return;
        UnitLifecycleFlow.ReturnToService(Dialog, unit, Try, RefreshUnits);
    }

    [RelayCommand]
    private void DuplicateSelectedUnit()
    {
        if (IsReadOnly || SelectedSite is not { } site || SelectedUnitItem is not { } unit) return;
        UnitLifecycleFlow.Duplicate(Dialog, site, unit, NotifyUser, RefreshUnits);
    }
}
