using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class EquipmentManagerViewModel
{
    // ------------------------------------------------------------- reports and shielding designs

    /// <summary>The selected unit's Reports tab.</summary>
    public UnitReportsViewModel ReportsTab { get; }

    /// <summary>The selected unit's Shielding Designs tab (shown on the Client Report Viewer).</summary>
    public UnitDesignsViewModel DesignsTab { get; }

    /// <summary>The selected unit's Service Log tab (not on the Client Report Viewer).</summary>
    public UnitServiceLogViewModel ServiceLogTab { get; }

    /// <summary>The selected unit's Components tab: the detectors, transducers or collimators fitted to it (not on the Client Report Viewer).</summary>
    public UnitComponentsViewModel Components { get; }

    /// <summary>Where the Components tab is among this page's unit tabs; -1 when the page has none.</summary>
    protected virtual int ComponentsTabIndex => 7;

    /// <summary>The selected unit's Tasks tab: the tasks linked to the unit, as a board (not on the Client Report Viewer).</summary>
    public Boards.UnitTasksViewModel TasksTab { get; }

    /// <summary>Where the Tasks tab is among this page's unit tabs; -1 when the page has none.</summary>
    protected virtual int TasksTabIndex => 8;

    /// <summary>The selected unit's Protocols tab: a CT or MR unit's clinical protocols and the site's protocol library (read-only on the Client Report Viewer).</summary>
    public UnitProtocolsViewModel Protocols { get; }

    /// <summary>Where the Protocols tab is among this page's unit tabs; -1 when the page has none.</summary>
    protected virtual int ProtocolsTabIndex => 9;

    /// <summary>Where the Reports tab is among this page's unit tabs.</summary>
    protected virtual int ReportsTabIndex => 4;

    /// <summary>Where the Service Log tab is among this page's unit tabs; -1 when the page has none.</summary>
    protected virtual int ServiceLogTabIndex => 6;

    /// <summary>Where the Shielding Designs tab is among this page's unit tabs; -1 when the page has none.</summary>
    protected virtual int DesignsTabIndex => -1;

    /// <summary>The selected site, when this page may show it.</summary>
    private Sites? VisibleSelectedSite => SelectedSite is { } site && IsVisible(site.SiteID) ? site : null;

    /// <summary>
    /// Tells the Reports and Shielding Designs tabs which unit is selected; the one that is shown reads its rows now,
    /// the other when it is first shown.
    /// </summary>
    private void ShowReportsAndDesigns(Units? unit)
    {
        if (SelectedUnitTabIndex == ReportsTabIndex) ReportsTab.Load(unit);
        else ReportsTab.SetUnit(unit);
        if (DesignsTabIndex >= 0 && SelectedUnitTabIndex == DesignsTabIndex) DesignsTab.Load(unit);
        else DesignsTab.SetUnit(unit);
        if (ServiceLogTabIndex >= 0 && SelectedUnitTabIndex == ServiceLogTabIndex) ServiceLogTab.Load(unit);
        else ServiceLogTab.SetUnit(unit);
        if (ComponentsTabIndex >= 0 && SelectedUnitTabIndex == ComponentsTabIndex) Components.Load(unit);
        else Components.SetUnit(unit);
        if (TasksTabIndex >= 0 && SelectedUnitTabIndex == TasksTabIndex) TasksTab.Load(unit);
        else TasksTab.SetUnit(unit);
        if (ProtocolsTabIndex >= 0 && SelectedUnitTabIndex == ProtocolsTabIndex) Protocols.Load(unit);
        else Protocols.SetUnit(unit);
    }

    // ------------------------------------------------------------- units

    protected Units? SelectedUnitItem => SourceUnit?.RowSelection?.SelectedItem?.Item;

    [RelayCommand]
    private void AddNewUnit()
    {
        if (IsReadOnly || SelectedSite is not { } site) return;
        OpenUnitEditor(site, null);
    }

    [RelayCommand]
    private void EditSelectedUnit()
    {
        if (IsReadOnly || SelectedSite is not { } site ||
            SelectedUnitItem is not { } unit) return;
        OpenUnitEditor(site, unit);
    }

    private void OpenUnitEditor(Sites site, Units? unit)
    {
        var editor = new UnitEditorViewModel(Dialog, site, unit);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                RefreshUnits();
                NotifyUser("Unit Manager", unit is null ? "Unit added" : "Unit saved");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteSelectedUnit()
    {
        if (IsReadOnly) return;
        var unit = SelectedUnitItem;
        if (unit is null) return;

        Dialog.CreateDialog("Delete the selected unit?", "The unit is deleted with its unsigned tests, reports, designs and follow-ups. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    // A unit with signed tests or signed shielding verifications can't be deleted: said now, not after
                    // the Undo time. The delete itself waits for it (Services/PendingDeletes).
                    string? refusal = null;
                    if (unit.id is not { } id || !Try("Unit Manager", () => refusal = EquipmentManager.UnitDeleteRefusal(id), failure: "Could not delete the unit."))
                        return;
                    if (refusal is not null)
                    {
                        NotifyUser("Unit Manager", refusal, success: false);
                        return;
                    }

                    DeleteWithUndo("Unit Manager", "Units", id, $"unit {Units.LabelWithSerial(unit)}",
                        () => EquipmentManager.DeleteUnit(id), RefreshUnits, "Could not delete the unit.");
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () =>
                Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Re-reads sites into the existing collection (the grid updates in place).</summary>
    private void RefreshSites()
    {
        _ = Loading.Run("the sites", () => EquipmentManager.GetSites(), sites =>
        {
            SiteList.ReplaceAll(PendingDeletes.Current.Visible(sites.Where(s => IsVisible(s.SiteID)), "Sites", s => s.SiteID));
            RebuildSiteGroups();   // the site picker's cards show the edited name, address and photo
            UpdateSelectedSite();
            ShowRegister();
        });
    }

    /// <summary>Re-reads units in place so the selected site stays selected, then refreshes counts.</summary>
    private void RefreshUnits()
    {
        _ = Loading.Run("the units", () => EquipmentManager.GetUnits(), units =>
        {
            UnitList.ReplaceAll(PendingDeletes.Current.Visible(units.Where(u => IsVisible(u.SiteID)), "Units", u => u.id));
            RebuildSiteGroups();   // the site picker's unit counts
            UpdateSelectedSite();
            ShowRegister();
        });
    }
}
