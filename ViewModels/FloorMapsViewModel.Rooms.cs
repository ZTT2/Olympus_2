using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

// Room outlines (glossary: Room outline): the selected unit's room drawn as a box (Draw Room) or found by a click inside it
// (Find Room), and the lookup the other way: a click inside a room outline shows that room's unit.
public sealed partial class FloorMapsViewModel
{
    /// <summary>What Find Room or Draw Room said last (a problem, or nothing).</summary>
    [ObservableProperty] private string? _roomMessage;

    partial void OnRoomMessageChanged(string? value) => RaiseScene();

    public bool SelectedHasRoom => SelectedUnitId is { } id && _data.MarkerOf(id)?.Outline is not null;

    /// <summary>The selected unit's room size when the floor has a scale ("about 24 m²").</summary>
    public string? SelectedRoomArea => SelectedUnitId is { } id && _data.MarkerOf(id) is { Outline: { } outline } && Floor is { MetresPerPixel: { } mpp } map
        ? $"Room about {FloorMapGeometry.AreaSquareMetres(outline, map.PixelWidth, map.PixelHeight, mpp):0} m²"
        : null;

    public bool CanOutlineSelected => CanEdit && SelectedUnitId is { } id && _data.MarkerOf(id)?.FloorMapId == Floor?.Id && Floor is not null;

    private void RaiseRoomState()
    {
        OnPropertyChanged(nameof(SelectedHasRoom));
        OnPropertyChanged(nameof(SelectedRoomArea));
        OnPropertyChanged(nameof(CanOutlineSelected));
        OnPropertyChanged(nameof(SelectedShielding));
        OnPropertyChanged(nameof(HasSelectedShielding));
    }

    partial void OnSelectedUnitIdChanged(int? oldValue, int? newValue)
    {
        RoomMessage = null;
        if (Tool is FloorMapTool.DrawOutline or FloorMapTool.FindRoom) Tool = FloorMapTool.Select;
        RaiseRoomState();
    }

    [RelayCommand]
    private void StartDrawRoom()
    {
        if (!CanOutlineSelected) return;
        RoomMessage = null;
        Tool = Tool == FloorMapTool.DrawOutline ? FloorMapTool.Select : FloorMapTool.DrawOutline;
    }

    [RelayCommand]
    private void StartFindRoom()
    {
        if (!CanOutlineSelected) return;
        RoomMessage = null;
        Tool = Tool == FloorMapTool.FindRoom ? FloorMapTool.Select : FloorMapTool.FindRoom;
    }

    [RelayCommand]
    private void ClearRoom()
    {
        if (!CanEdit || SelectedUnitId is not { } id) return;
        if (Try("Clear room", () => FloorMapManager.SetOutline(id, null))) Reload();
    }

    /// <summary>Draw Room: a box dragged on the drawing as shown becomes the room's four corners.</summary>
    private void RoomDragged(ViewPoint from, ViewPoint to)
    {
        if (_transform is not { } t || SelectedUnitId is not { } id) return;
        if (Math.Abs(from.X - to.X) < 4 || Math.Abs(from.Y - to.Y) < 4) return;
        var corners = new[] { from, new ViewPoint(to.X, from.Y), to, new ViewPoint(from.X, to.Y) }
            .Select(p => t.ToOriginal(p)).Select(p => MapPoint.Clamp(p.X, p.Y)).ToList();
        SaveRoom(id, corners);
    }

    /// <summary>Find Room: fills out from the click to the walls of the drawing as shown (Clean Up and Blank Out help).</summary>
    private void RoomFound(ViewPoint view)
    {
        if (_transform is not { } t || _shown is not { } shown || SelectedUnitId is not { } id) return;
        var fill = FloorMapImage.FindRoom(shown, view);
        if (fill.Outline is not { } outline)
        {
            RoomMessage = fill.Problem;
            return;
        }

        SaveRoom(id, outline.Select(p => t.ToOriginal(p)).Select(p => MapPoint.Clamp(p.X, p.Y)).ToList());
    }

    private void SaveRoom(int unitId, System.Collections.Generic.IReadOnlyList<MapPoint> outline)
    {
        if (!Try("Room outline", () => FloorMapManager.SetOutline(unitId, outline))) return;
        RoomMessage = null;
        Tool = FloorMapTool.Select;
        Reload();
        RaiseRoomState();
    }

    /// <summary>The unit whose room outline holds a point of this floor (the smallest room when outlines overlap).</summary>
    public int? UnitInRoomAt(MapPoint point) => _data.Markers
        .Where(m => m.FloorMapId == Floor?.Id && m.Outline is { } o && FloorMapGeometry.Contains(o, point))
        .OrderBy(m => Floor is { } map ? FloorMapGeometry.AreaSquareMetres(m.Outline!, map.PixelWidth, map.PixelHeight, 1) : 0)
        .Select(m => (int?)m.UnitId).FirstOrDefault();

    /// <summary>A click on the drawing with the Select tool: inside a room outline it shows that room's unit, elsewhere it clears.</summary>
    private void DrawingSelectClicked(MapPoint point) => SelectedUnitId = UnitInRoomAt(point);
}
