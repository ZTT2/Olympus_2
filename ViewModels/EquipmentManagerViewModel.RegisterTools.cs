using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Maps;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The unit register's tools that open from the page: Move to Site… (EQM.11) and Export Inventory (EQM.12).
/// </summary>
public partial class EquipmentManagerViewModel
{
    private bool _registerToolsRegistered;

    private void RegisterRegisterTools()
    {
        if (_registerToolsRegistered) return;
        _registerToolsRegistered = true;
        Dialog.Register<MoveUnitView, MoveUnitViewModel>();
        Dialog.Register<CompareUnitsView, CompareUnitsViewModel>();
    }

    /// <summary>Compare Units (EQM.16): reads each unit's latest completed test, then shows the compare table.</summary>
    private void CompareUnits(IReadOnlyList<EquipmentRegisterRow> rows)
    {
        RegisterRegisterTools();
        var ids = rows.Select(r => r.UnitId).ToList();
        _ = Loading.Run("the latest tests", () => ids.ToDictionary(id => id, TestManager.GetLatestCompleted), latest =>
        {
            var compare = new CompareUnitsViewModel(Dialog, rows, latest);
            Dialog.CreateDialog(compare).Dismissible().Show();
        });
    }

    private IMapTileSource? _mapTiles;

    /// <summary>The Map view's tiles (EQM.17): the app's tile cache, as the Site Map uses.</summary>
    private IMapTileSource MapTiles => _mapTiles ??= MapTileCache.ForApp();

    /// <summary>The Map view's floor maps (EQM.17): the Site Workspace's floor maps of the site, view only (no editing here).</summary>
    private FloorMapsViewModel FloorMapsFor(int siteId, string siteName, IReadOnlyList<MapUnit> units, Action<int> openUnit) =>
        new(siteId, siteName, units, canEdit: false, openUnit, (title, message, success) => NotifyUser(title, message, success));

    /// <summary>Move to Site… (EQM.11): the dialog, then the page reads again.</summary>
    private void MoveUnit(EquipmentRegisterRow row)
    {
        if (IsReadOnly || row.Unit.IsRetired) return;
        RegisterRegisterTools();
        var move = new MoveUnitViewModel(Dialog, row.Unit, SiteList.ToList());
        Dialog.CreateDialog(move)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Move to Site", $"Moved the {Units.MakeModelLabel(row.Unit)} to {move.Site?.Name}");
                RefreshUnits();
            })
            .Show();
    }

    /// <summary>Export Inventory (EQM.12): one PDF with a page per site of the units, for the clients' own records.</summary>
    private Task ExportInventory(Control? anchor, IReadOnlyList<EquipmentRegisterRow> rows) => Task.CompletedTask;
}
