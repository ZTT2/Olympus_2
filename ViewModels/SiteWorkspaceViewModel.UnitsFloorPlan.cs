using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The Units tab's Floor Plan view: the units the tab shows (the modality drop-down applies) as room tiles, a group per
// modality, in rows of as many tiles as fit (the shared RoomFloorPlan control sets UnitTileColumns). A tile selects its
// unit's row, so the details pane is the list's. The view chosen (List or Floor Plan) is kept per account.
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The Units tab shows the floor plan (true) or the list (false); kept per account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsUnitsFloorPlan), nameof(ShowsListRows))]
    private bool _isUnitsFloorPlan = SiteWorkspaceViewStore.LoadUnitsFloorPlan();

    /// <summary>The floor plan's groups: one per modality shown, its tiles in rows of <see cref="UnitTileColumns"/>.</summary>
    public BulkObservableCollection<FloorPlanGroup<WorkspaceUnitTile>> UnitFloorGroups { get; } = new();

    /// <summary>Tiles per row of the floor plan; the RoomFloorPlan control sets it from its width.</summary>
    [ObservableProperty] private int _unitTileColumns = 3;

    /// <summary>The tiles of the units the tab shows, by modality group in order (the floor plan is cut into rows from these).</summary>
    private IReadOnlyList<(string Group, IReadOnlyList<WorkspaceUnitTile> Tiles)> _unitTileGroups = Array.Empty<(string, IReadOnlyList<WorkspaceUnitTile>)>();

    public bool IsUnitsTab => SelectedTab?.Kind == WorkspaceTabKind.Units;

    /// <summary>The List | Floor Plan switch shows on a site's Units tab.</summary>
    public bool ShowsUnitsViewSwitch => IsUnitsTab;

    /// <summary>The Units tab shows its floor plan (it has units, and Floor Plan is chosen).</summary>
    public bool ShowsUnitsFloorPlan => IsUnitsTab && IsUnitsFloorPlan && !HasNoRows;

    /// <summary>The list's header and rows show: every list tab, and the Units tab in its List view.</summary>
    public bool ShowsListRows => !HasNoRows && !ShowsUnitsFloorPlan;

    partial void OnIsUnitsFloorPlanChanged(bool value)
    {
        SiteWorkspaceViewStore.SaveUnitsFloorPlan(value);
        RebuildUnitsTab();
    }

    partial void OnUnitTileColumnsChanged(int value) => CutUnitFloorPlan();

    [RelayCommand]
    private void ShowUnitsList() => IsUnitsFloorPlan = false;

    [RelayCommand]
    private void ShowUnitsFloorPlan() => IsUnitsFloorPlan = true;

    /// <summary>The list's visibility flags, after its rows or the tab changed.</summary>
    private void NotifyRowsShown()
    {
        OnPropertyChanged(nameof(HasNoRows));
        OnPropertyChanged(nameof(ShowsUnitsFloorPlan));
        OnPropertyChanged(nameof(ShowsListRows));
    }

    /// <summary>The tiles of the units shown, grouped as the list is; each group's tiles in room order.</summary>
    private void SetUnitTiles(WorkspaceRecordData r, IEnumerable<IGrouping<string, DueItem>> shownGroups)
    {
        var selected = SelectedRow?.Key;
        _unitTileGroups = shownGroups.Select(g => (g.Key, (IReadOnlyList<WorkspaceUnitTile>)g
            .Select(d => new WorkspaceUnitTile(d, OpenCount(r, d.Unit), UnitKey(d.Unit) == selected, SelectTile))
            .OrderBy(t => t.Room, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Model, StringComparer.CurrentCultureIgnoreCase)
            .ToList())).ToList();
        CutUnitFloorPlan();
    }

    /// <summary>No units tab: no tiles.</summary>
    private void ClearUnitTiles()
    {
        if (_unitTileGroups.Count == 0 && UnitFloorGroups.Count == 0) return;
        _unitTileGroups = Array.Empty<(string, IReadOnlyList<WorkspaceUnitTile>)>();
        UnitFloorGroups.Clear();
    }

    /// <summary>The floor plan's groups from the tiles: rows of <see cref="UnitTileColumns"/>, a hint of the group's units and how many need a test.</summary>
    private void CutUnitFloorPlan() =>
        UnitFloorGroups.ReplaceAll(_unitTileGroups.Select(g => FloorPlanGroup<WorkspaceUnitTile>.Of(g.Group, GroupHint(g.Tiles), g.Tiles, UnitTileColumns)).ToList());

    /// <summary>"3 units · 1 overdue · 1 due soon".</summary>
    private static string GroupHint(IReadOnlyList<WorkspaceUnitTile> tiles)
    {
        var parts = new List<string> { tiles.Count.Plural("unit") };
        if (tiles.Count(t => t.IsOverdue) is > 0 and var overdue) parts.Add($"{overdue} overdue");
        if (tiles.Count(t => t.IsDueSoon) is > 0 and var soon) parts.Add($"{soon} due soon");
        return string.Join(" · ", parts);
    }

    /// <summary>A tile: selects its unit's row (the details pane opens, as from the list).</summary>
    private void SelectTile(WorkspaceUnitTile tile) => SelectedRow = Rows.FirstOrDefault(x => x.Key == tile.Key);

    /// <summary>The selected row's tile is marked, the others not.</summary>
    private void MarkSelectedTile(WorkspaceRow? row)
    {
        foreach (var tile in _unitTileGroups.SelectMany(g => g.Tiles)) tile.IsSelected = row is not null && tile.Key == row.Key;
    }

    /// <summary>The Units tab again from the record (another modality or view), keeping the selected unit while it is shown.</summary>
    private void RebuildUnitsTab()
    {
        if (_record is not { } r || SelectedTab?.Kind != WorkspaceTabKind.Units) return;
        var keep = SelectedRow?.Key;
        BuildList(r, WorkspaceTabKind.Units);
        NotifyRowsShown();
        SelectedRow = keep is null ? null : Rows.FirstOrDefault(x => x.Key == keep);
    }
}
