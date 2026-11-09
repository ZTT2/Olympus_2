using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class EquipmentManagerViewModel
{
    // ------------------------------------------------------------- reports and shielding designs

    /// <summary>The selected unit's Reports tab.</summary>
    public UnitReportsViewModel ReportsTab { get; }

    /// <summary>The selected unit's Shielding Designs tab (shown on the Client Report Viewer).</summary>
    public UnitDesignsViewModel DesignsTab { get; }

    /// <summary>Where the Reports tab is among this page's unit tabs.</summary>
    protected virtual int ReportsTabIndex => 4;

    /// <summary>Where the Shielding Designs tab is among this page's unit tabs; -1 when the page has none.</summary>
    protected virtual int DesignsTabIndex => -1;

    /// <summary>The selected site, when this page may show it.</summary>
    private Sites? VisibleSelectedSite => Source?.RowSelection?.SelectedItem is { } site && IsVisible(site.SiteID) ? site : null;

    /// <summary>
    /// Tells the Reports and Shielding Designs tabs which unit is selected; the one that is shown reads its rows now,
    /// the other when it is first shown.
    /// </summary>
    private void ShowReportsAndDesigns(Units? unit)
    {
        if (SelectedUnitTabIndex == ReportsTabIndex) ReportsTab.Load(unit);
        else ReportsTab.SetUnit(unit);
        if (SelectedUnitTabIndex == DesignsTabIndex) DesignsTab.Load(unit);
        else DesignsTab.SetUnit(unit);
    }

    // ------------------------------------------------------------- units

    private Units? SelectedUnitItem => SourceUnit?.RowSelection?.SelectedItem;

    [RelayCommand]
    private void AddNewUnit()
    {
        if (IsReadOnly || Source.RowSelection?.SelectedItem is not { } site) return;
        OpenUnitEditor(site, null);
    }

    [RelayCommand]
    private void EditSelectedUnit()
    {
        if (IsReadOnly || Source.RowSelection?.SelectedItem is not { } site ||
            SourceUnit.RowSelection?.SelectedItem is not { } unit) return;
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
        var unit = SourceUnit.RowSelection?.SelectedItem;
        if (unit is null) return;

        Dialog.CreateDialog("Delete the selected unit?", "WARNING: This action cannot be undone")
            .WithPrimaryButton("Delete", () =>
                {
                    // Previously this called DeleteSite(unit.id), which deleted the *site*
                    // whose ID happened to match the unit's ID.
                    // A unit with signed tests or signed shielding verifications can't be deleted: the refusal
                    // message reaches the user through Try.
                    if (!Try("Unit Manager", () => EquipmentManager.DeleteUnit(unit.id), "Unit deleted successfully",
                            "Could not delete the unit."))
                    {
                        Dialog.Close(false);
                        return;
                    }

                    Dialog.Close(true);
                    RefreshUnits();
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
            SiteList.ReplaceAll(sites.Where(s => IsVisible(s.SiteID)));
            UpdateSelectedSite();
        });
    }

    /// <summary>Re-reads units in place so the selected site stays selected, then refreshes counts.</summary>
    private void RefreshUnits()
    {
        _ = Loading.Run("the units", () => EquipmentManager.GetUnits(), units =>
        {
            UnitList.ReplaceAll(units.Where(u => IsVisible(u.SiteID)));
            UpdateSelectedSite();
        });
    }
}
