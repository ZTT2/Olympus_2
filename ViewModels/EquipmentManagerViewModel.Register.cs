using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The unit register (EQM-01): the Equipment Manager opens on every unit at every site instead of the site picker. A row opens in
/// the Site Workspace (EQM-04: the page's own site view, its band, units pane and unit tabs, is gone). A supervised trainee, who has
/// no Site Workspace, opens the unit's tests on the page instead (D306). The Client Report Viewer keeps its site picker.
/// </summary>
public partial class EquipmentManagerViewModel : IEquipmentRegisterHost
{
    private EquipmentRegisterViewModel? _register;

    /// <summary>The Equipment Manager itself (not the Client Report Viewer) shows the unit register instead of the site picker.</summary>
    public bool UsesRegister => GetType() == typeof(EquipmentManagerViewModel);

    /// <summary>The unit register; null on pages that keep the site picker.</summary>
    public EquipmentRegisterViewModel? Register => UsesRegister ? _register ??= new EquipmentRegisterViewModel(this) : null;

    /// <summary>The register is on screen (no unit open on the trainee's unit testing view).</summary>
    public bool IsRegisterOpen => UsesRegister && IsSitePickerOpen;

    /// <summary>The site picker is on screen (pages without the register).</summary>
    public bool IsSitePickerShown => !UsesRegister && IsSitePickerOpen;

    partial void OnIsSitePickerOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(IsRegisterOpen));
        OnPropertyChanged(nameof(IsSitePickerShown));
    }

    /// <summary>Open follow-ups per unit and the physicists' names, for the register; null until read.</summary>
    private IReadOnlyDictionary<int, int>? _openFollowUps;

    private IReadOnlyList<string> _physicists = [];

    /// <summary>Gives the register the sites and units shown now (after each load and refresh).</summary>
    private void ShowRegister()
    {
        if (Register is not { } register) return;
        _ = register.Show(SiteList.ToList(), UnitList.ToList(), _dueIntervals, _openFollowUps, _physicists);
    }

    /// <summary>Reads the open follow-ups per unit and the physicists' names (the register's Follow-ups column and bulk menu).</summary>
    private void LoadRegisterExtras()
    {
        if (!UsesRegister) return;
        _ = Loading.Run("the open follow-ups", () =>
        {
            var followUps = TestIssues.Get().GroupBy(i => i.UnitId).ToDictionary(g => g.Key, g => g.Count());
            var names = PhysicistWorkload.PhysicistNames(CalendarTaskRepository.GetUsers(), EquipmentManager.GetUnits().Select(u => u.Owner));
            return (followUps, names);
        }, loaded =>
        {
            _openFollowUps = loaded.followUps;
            _physicists = loaded.names;
            ShowRegister();
        });
    }

    // ------------------------------------------------------------- IEquipmentRegisterHost

    bool IEquipmentRegisterHost.CanEdit => CanEdit;

    bool IEquipmentRegisterHost.OpensInSiteWorkspace => !IsTraineePage;

    /// <summary>
    /// The hand-off (S9): the unit, or its site, in the Site Workspace. Without a shell (tests) or for a supervised trainee the unit
    /// opens on this page's unit testing view instead.
    /// </summary>
    void IEquipmentRegisterHost.OpenInSiteWorkspace(EquipmentRegisterRow row, bool siteOnly)
    {
        if (!CanOpenSiteWorkspace)
        {
            if (!siteOnly) Reveal(row.SiteId, row.UnitId);
            return;
        }

        SiteWorkspaceNavigator.Open(siteOnly ? SiteWorkspaceRequest.Site(row.SiteId) : SiteWorkspaceRequest.Unit(row.SiteId, row.UnitId));
    }

    void IEquipmentRegisterHost.AddUnit(int? siteId)
    {
        if (IsReadOnly) return;
        if (siteId is not { } id || SiteList.FirstOrDefault(s => s.SiteID == id) is not { } site)
        {
            NotifyUser("Add Unit", "Choose the site first: pick it in the Site filter, or select a unit at that site.", success: false);
            return;
        }

        OpenUnitEditor(site, null);
    }

    void IEquipmentRegisterHost.EditUnit(EquipmentRegisterRow row)
    {
        if (IsReadOnly || SiteList.FirstOrDefault(s => s.SiteID == row.SiteId) is not { } site) return;
        OpenUnitEditor(site, row.Unit);
    }

    void IEquipmentRegisterHost.DuplicateUnit(EquipmentRegisterRow row)
    {
        if (SelectQuietly(row)) DuplicateSelectedUnit();
    }

    void IEquipmentRegisterHost.RetireUnit(EquipmentRegisterRow row)
    {
        if (SelectQuietly(row)) RetireSelectedUnit();
    }

    void IEquipmentRegisterHost.ReturnToService(EquipmentRegisterRow row)
    {
        if (SelectQuietly(row)) ReturnSelectedUnitToService();
    }

    void IEquipmentRegisterHost.DeleteUnit(EquipmentRegisterRow row)
    {
        if (SelectQuietly(row)) DeleteSelectedUnit();
    }

    void IEquipmentRegisterHost.AddSite() => AddNewSite();

    Task IEquipmentRegisterHost.ImportSitesAndUnits(Control? anchor) => ImportSitesAndUnits(anchor);

    Task IEquipmentRegisterHost.ExportUnits(Control? anchor, IReadOnlyList<Units> units) =>
        ExportCsv(anchor, "Export units", "Units.csv", () => CsvWriter.UnitList(units));

    void IEquipmentRegisterHost.BulkChange(string title, string done, Func<int> change)
    {
        if (IsReadOnly) return;
        _ = Loading.Run("the units", change, count =>
        {
            NotifyUser(title, string.Format(System.Globalization.CultureInfo.CurrentCulture, done, count.Plural("unit")));
            RefreshUnits();
        });
    }

    void IEquipmentRegisterHost.Reload() => LoadSource();

    /// <summary>
    /// Selects the row's site and unit in the page's (hidden) site and unit lists without leaving the register, so the unit actions
    /// written for them (Duplicate, Retire, Delete) run on it. False when the unit cannot be selected.
    /// </summary>
    private bool SelectQuietly(EquipmentRegisterRow row)
    {
        if (IsReadOnly) return false;
        var keepRegister = IsSitePickerOpen;
        if (SelectedSiteState is not null) SelectedSiteState = null;
        if (!string.IsNullOrEmpty(_siteFilterString)) SiteFilterString = string.Empty;
        if (!SelectSite(row.SiteId)) return false;
        if (!string.IsNullOrEmpty(_unitFilterString)) UnitFilterString = string.Empty;
        if (row.Unit.IsRetired && !ShowRetired) ShowRetired = true;
        var selected = SelectUnit(row.UnitId);
        IsSitePickerOpen = keepRegister;
        return selected;
    }
}
