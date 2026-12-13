using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Start from Floor Map on the Floorplan tab (SHD.17): an empty floor plan of an editable design takes its walls from the unit's
/// room outline on the site's floor map, with an area beyond each wall named and given a T from the map. Nothing else changes.
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    /// <summary>The site's floor maps (a seam for tests).</summary>
    internal Func<int, SiteFloorMaps> ReadFloorMaps { get; set; } = FloorMapManager.ForSite;

    /// <summary>The site's units, to name the rooms beside this one (a seam for tests).</summary>
    internal Func<int, List<Units>> ReadSiteUnits { get; set; } = EquipmentManager.GetUnitsOfSite;

    private int RoomUnitId => _unit.id ?? -1;

    private SiteFloorMaps? _floorMaps;

    /// <summary>The summary of the last Start from Floor Map, shown under the button.</summary>
    [ObservableProperty] private string? _roomStartMessage;

    private SiteFloorMaps FloorMaps => _floorMaps ??= _site.SiteID is { } id
        ? ReadOrDefault(() => ReadFloorMaps(id), SiteFloorMaps.Empty)
        : SiteFloorMaps.Empty;

    /// <summary>Why the room can't start the floor plan, or null.</summary>
    public string? RoomStartProblem
    {
        get
        {
            var marker = FloorMaps.MarkerOf(RoomUnitId);
            return ShieldingRoomStart.Problem(marker is null ? null : FloorMaps.Map(marker.FloorMapId), marker);
        }
    }

    public string RoomStartTip => RoomStartProblem
        ?? "Draw the walls of this unit's room from its outline on the site floor map, with the areas beyond them";

    /// <summary>Shown while the floor plan is empty and the design can be edited.</summary>
    public bool ShowStartFromFloorMap => !IsReadOnly && Floorplan.Walls.Count == 0;

    public bool CanStartFromFloorMap => ShowStartFromFloorMap && RoomStartProblem is null;

    [RelayCommand]
    private void StartFromFloorMap()
    {
        if (!CanStartFromFloorMap || FloorMaps.MarkerOf(RoomUnitId) is not { } marker || FloorMaps.Map(marker.FloorMapId) is not { } map) return;
        var units = _site.SiteID is { } siteId ? ReadOrDefault(() => ReadSiteUnits(siteId), []) : [];
        var neighbours = FloorMaps.Markers
            .Where(m => m.FloorMapId == map.Id && m.UnitId != RoomUnitId)
            .Select(m => (Marker: m, Unit: units.FirstOrDefault(u => u.id == m.UnitId)))
            .Where(x => x.Unit is not null)
            .Select(x => new RoomStartNeighbour(NeighbourName(x.Unit!), x.Marker.Point, x.Marker.Outline));
        if (ShieldingRoomStart.From(map, marker, neighbours, FloorMaps.Notes, FloorMaps.Maps) is not { } start) return;

        foreach (var zone in start.Zones) Floorplan.Zones.Add(zone);
        foreach (var wall in start.Walls) Floorplan.Walls.Add(wall);
        RoomStartMessage = start.Summary;
        NotifyRoomStart();
    }

    private static string NeighbourName(Units u) =>
        string.IsNullOrWhiteSpace(u.Room) ? $"{u.Modality} room" : $"{u.Room} ({u.Modality})";

    private void NotifyRoomStart()
    {
        OnPropertyChanged(nameof(ShowStartFromFloorMap));
        OnPropertyChanged(nameof(CanStartFromFloorMap));
    }

    private T ReadOrDefault<T>(Func<T> read, T fallback)
    {
        var value = fallback;
        Attempt(() => value = read(), "Could not read the site's floor maps.");
        return value;
    }
}
