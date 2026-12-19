using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A floor in the Floor Maps tab's list: its title, how many units are placed on it and their worst tone.</summary>
public sealed record FloorMapFloorRow(int Id, string Floor, string? BuildingHeading, int UnitCount, PinTone Tone, bool IsSelected)
{
    public string CountText => UnitCount.Plural("unit");
    public bool IsBad => Tone == PinTone.Error;
    public bool IsWarn => Tone == PinTone.Warning;
    public bool IsGood => Tone == PinTone.Success;
    public bool HasHeading => BuildingHeading is not null;
}

/// <summary>An unplaced unit in the tray: drag it onto the drawing, or choose Place and click.</summary>
public sealed record FloorMapTrayUnit(int UnitId, string Name, string Detail, bool Suggested, bool IsPlacing)
{
    public string DragKey => UnitId.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A unit found by Find a Unit, with its floor (or "Not placed").</summary>
public sealed record FloorMapFoundUnit(int UnitId, string Name, string Where);

/// <summary>A filter chip: a tone with its label, on or off.</summary>
public sealed partial class FloorMapToneChip(PinTone tone, string label, int count, Action changed) : ObservableObject
{
    public PinTone Tone { get; } = tone;
    public string Label { get; } = label;
    public int Count { get; } = count;
    public string Text => $"{Label} {Count}";
    public bool IsBad => Tone == PinTone.Error;
    public bool IsWarn => Tone == PinTone.Warning;
    public bool IsGood => Tone == PinTone.Success;

    [ObservableProperty] private bool _isOn;

    partial void OnIsOnChanged(bool value) => changed();
}

/// <summary>
/// The Site Workspace's Floor Maps tab (glossary: Floor map): a drawing per floor of the site, its units as markers in the
/// Site Map colours, the unplaced units to drag on, labels and filter chips. Physicists and administrators change floor
/// maps; client accounts only look (D310). Values and delegates come from the workspace (D52): no reference back.
/// </summary>
public sealed partial class FloorMapsViewModel : ViewModelBase, IFloorMapCanvasHost
{
    private readonly Action<int> _openUnit;
    private readonly Action<string, string, bool> _notify;
    private readonly Dictionary<int, MapBitmap?> _originals = new();
    private IReadOnlyList<MapUnit> _units;
    private SiteFloorMaps _data = SiteFloorMaps.Empty;
    private MapBitmap? _working;
    private Bitmap? _picture;

    public FloorMapsViewModel(int siteId, string siteName, IReadOnlyList<MapUnit> units, bool canEdit, Action<int> openUnit,
        Action<string, string, bool> notify)
    {
        SiteId = siteId;
        SiteName = siteName;
        _units = units;
        CanEdit = canEdit;
        _openUnit = openUnit;
        _notify = notify;
        _label = FloorMapViewStore.LoadLabel();
        Reload();
    }

    public int SiteId { get; }
    public string SiteName { get; }

    /// <summary>Physicists and administrators: add floors, place and move markers, Simplify, Set Scale, outlines, notes.</summary>
    public bool CanEdit { get; }

    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    // ------------------------------------------------------------------ floors

    public BulkObservableCollection<FloorMapFloorRow> Floors { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFloor), nameof(FloorTitle), nameof(FloorSummary))]
    private SiteFloorMap? _floor;

    public bool HasFloor => Floor is not null;
    public bool HasNoFloors => _data.Maps.Count == 0;
    public string FloorTitle => Floor?.Title ?? string.Empty;

    public string FloorSummary
    {
        get
        {
            if (Floor is not { } f) return string.Empty;
            var placed = _data.Markers.Count(m => m.FloorMapId == f.Id);
            var parts = new List<string> { placed.Plural("unit") };
            if (Unplaced.Count > 0) parts.Add($"{Unplaced.Count} not placed");
            parts.Add(f.HasScale ? "scale set" : "no scale");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>The drawing's file is not on this computer yet (still syncing), or could not be read.</summary>
    [ObservableProperty] private string? _drawingProblem;

    [RelayCommand]
    private void SelectFloor(int id)
    {
        if (_data.Map(id) is not { } map || map.Id == Floor?.Id) return;
        ShowFloor(map);
    }

    /// <summary>Re-reads the site's floor maps, keeping the floor shown when it still exists.</summary>
    public void Reload(int? show = null)
    {
        var keep = show ?? Floor?.Id;
        _ = Loading.Run("the floor maps", () => FloorMapManager.ForSite(SiteId), data =>
        {
            _data = data;
            _originals.Keys.Where(k => data.Map(k) is null).ToList().ForEach(k => _originals.Remove(k));
            OnPropertyChanged(nameof(HasNoFloors));
            var floor = (keep is { } id ? data.Map(id) : null) ?? data.Maps.FirstOrDefault();
            if (floor is null)
            {
                Floor = null;
                SetPicture(null, null);
            }
            else if (floor.Id != Floor?.Id || floor.FilePath != Floor?.FilePath || !ReferenceEquals(floor, Floor))
            {
                ShowFloor(floor);
                return;
            }

            Refresh();
        });
    }

    /// <summary>The workspace re-read the site: new due states and follow-ups.</summary>
    public void Update(IReadOnlyList<MapUnit> units)
    {
        _units = units;
        Reload();
    }

    private void ShowFloor(SiteFloorMap map)
    {
        var sameDrawing = Floor is { } shown && shown.Id == map.Id && shown.FilePath == map.FilePath;
        Floor = map;
        SelectedUnitId = SelectedUnitId is { } u && _data.MarkerOf(u)?.FloorMapId == map.Id ? u : null;
        if (!sameDrawing || _working is null) LoadDrawing(map);
        else RenderDrawing();
        Refresh();
    }

    private void LoadDrawing(SiteFloorMap map)
    {
        var id = map.Id!.Value;
        if (_originals.TryGetValue(id, out var cached))
        {
            _working = cached;
            RenderDrawing();
            return;
        }

        var file = map.ResolvedFile;
        _ = Loading.RunHeavy("the floor map drawing", () => file is null ? null : FloorMapFiles.Read(file) is { } full ? FloorMapImage.Shrink(full) : null, image =>
        {
            if (Floor?.Id != id) return;
            _originals[id] = image;
            _working = image;
            RenderDrawing();
            Refresh();
        });
    }

    private void RenderDrawing()
    {
        if (Floor is not { } map || _working is not { } working)
        {
            DrawingProblem = Floor is { } f && f.ResolvedFile is null
                ? "This floor's drawing is not on this computer yet. It arrives with the next sync."
                : Floor is null ? null : "This floor's drawing could not be read.";
            _renderedFor = null;
            SetPicture(null, null);
            return;
        }

        DrawingProblem = null;
        var adjustments = ShownAdjustments(map);
        var key = $"{map.Id}|{map.FilePath}|{adjustments.ToJson()}";
        if (key == _renderedFor && _picture is not null) return;
        _renderedFor = key;
        var shown = FloorMapImage.Render(working, adjustments);
        _shown = shown;
        SetPicture(DocumentViewerViewModel.ToBitmap(new RenderedPage(shown.Bgra, shown.Width, shown.Height)),
            new FloorMapTransform(working.Width, working.Height, adjustments));
    }

    private FloorMapTransform? _transform;
    private string? _renderedFor;
    private MapBitmap? _shown;

    private void SetPicture(Bitmap? picture, FloorMapTransform? transform)
    {
        _picture = picture;   // the old bitmap is not disposed: a frame being drawn may still use it
        _transform = transform;
    }

    // ------------------------------------------------------------------ units, markers and the tray

    /// <summary>The units not on any floor map, the ones whose Location suggests this floor first.</summary>
    public BulkObservableCollection<FloorMapTrayUnit> Unplaced { get; } = new();

    public bool HasUnplaced => Unplaced.Count > 0;
    public bool ShowsTray => CanEdit && HasFloor;

    /// <summary>The unit chosen with Place (the next click on the drawing puts it there).</summary>
    [ObservableProperty] private int? _placingUnitId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedUnit), nameof(SelectedUnit), nameof(SelectedUnitTitle), nameof(SelectedUnitDetail),
        nameof(SelectedUnitState), nameof(SelectedUnitFollowUps), nameof(SelectedUnitIsPortable))]
    private int? _selectedUnitId;

    public MapUnit? SelectedUnit => SelectedUnitId is { } id ? _units.FirstOrDefault(u => u.UnitId == id) : null;
    public bool HasSelectedUnit => SelectedUnit is not null;
    public string SelectedUnitTitle => SelectedUnit?.Name ?? string.Empty;
    public string SelectedUnitDetail => SelectedUnit is { } u ? string.Join(" · ", new[] { u.Modality, u.Room is null ? null : "Room " + u.Room, u.SerialNumber is null ? null : "S/N " + u.SerialNumber }.Where(x => x is not null)) : string.Empty;
    public string SelectedUnitState => SelectedUnit?.StateText ?? string.Empty;
    public string SelectedUnitFollowUps => SelectedUnit is { OpenFollowUps: > 0 } u ? u.OpenFollowUps.Plural("open follow-up") : "No open follow-ups";
    public bool SelectedUnitIsPortable => SelectedUnit?.IsPortable == true;

    partial void OnSelectedUnitIdChanged(int? value)
    {
        RaiseScene();
        RaiseMr();
    }

    [RelayCommand]
    private void StartPlacing(int unitId)
    {
        if (!CanEdit) return;
        PlacingUnitId = PlacingUnitId == unitId ? null : unitId;
        Tool = PlacingUnitId is null ? FloorMapTool.Select : FloorMapTool.Place;
        RefreshTray();
    }

    /// <summary>Places a unit at the middle of the drawing (Enter in the tray: placing without a mouse).</summary>
    [RelayCommand]
    private void PlaceInMiddle(int unitId)
    {
        if (_transform is not { } t) return;
        Place(unitId, t.ToOriginal(new ViewPoint(t.ViewWidth / 2, t.ViewHeight / 2)));
    }

    private void Place(int unitId, MapPoint point)
    {
        if (!CanEdit || Floor?.Id is not { } mapId || _units.FirstOrDefault(u => u.UnitId == unitId) is not { } unit) return;
        var snapped = FloorMapLayout.Snap(point, unit, RoomsOnFloor(unitId));
        if (!Try("Place unit", () => FloorMapManager.PlaceMarker(unitId, mapId, snapped))) return;
        PlacingUnitId = null;
        if (Tool == FloorMapTool.Place) Tool = FloorMapTool.Select;
        SelectedUnitId = unitId;
        Reload();
    }

    /// <summary>The outlines on this floor with their unit's room (a drop snaps into a matching room).</summary>
    private IEnumerable<(string? Room, IReadOnlyList<MapPoint> Outline)> RoomsOnFloor(int except) => _data.Markers
        .Where(m => m.FloorMapId == Floor?.Id && m.UnitId != except && m.Outline is not null)
        .Select(m => (_units.FirstOrDefault(u => u.UnitId == m.UnitId)?.Room, m.Outline!));

    [RelayCommand]
    private void OpenSelectedUnit()
    {
        if (SelectedUnitId is { } id) _openUnit(id);
    }

    /// <summary>Takes the selected unit off the floor map (back to the tray).</summary>
    [RelayCommand]
    private void RemoveSelectedFromMap()
    {
        if (!CanEdit || SelectedUnitId is not { } id) return;
        if (!Try("Remove from floor map", () => FloorMapManager.RemoveMarker(id))) return;
        SelectedUnitId = null;
        Reload();
    }

    [RelayCommand]
    private void CloseSelectedUnit() => SelectedUnitId = null;

    // ------------------------------------------------------------------ Find a Unit

    [ObservableProperty] private string? _findText;

    public BulkObservableCollection<FloorMapFoundUnit> Found { get; } = new();
    public bool HasFound => Found.Count > 0;

    partial void OnFindTextChanged(string? value)
    {
        var text = value?.Trim() ?? string.Empty;
        Found.ReplaceAll(text.Length == 0
            ? Array.Empty<FloorMapFoundUnit>()
            : _units.Where(u => u.Name.ContainsText(text) || u.Room.ContainsText(text) || u.Modality.ContainsText(text) || u.SerialNumber.ContainsText(text))
                .Take(8)
                .Select(u => new FloorMapFoundUnit(u.UnitId, u.Name, _data.MarkerOf(u.UnitId) is { } m && _data.Map(m.FloorMapId) is { } map
                    ? map.Title + (u.Room is null ? "" : " · " + u.Room) : "Not placed")));
        OnPropertyChanged(nameof(HasFound));
    }

    /// <summary>Shows a unit: its floor, selected (an unplaced unit is selected in the tray's place list).</summary>
    [RelayCommand]
    private void GoToUnit(int unitId)
    {
        FindText = null;
        if (_data.MarkerOf(unitId) is { } marker && _data.Map(marker.FloorMapId) is { } map)
        {
            if (map.Id != Floor?.Id) ShowFloor(map);
            SelectedUnitId = unitId;
        }
        else
        {
            SelectedUnitId = null;
            NotifyUser("Find a unit", "That unit is not on a floor map yet." + (CanEdit ? " Place it from the list of units not placed." : ""), success: false);
        }
    }

    // ------------------------------------------------------------------ labels and filter chips

    public IReadOnlyList<string> LabelChoices { get; } = new[] { "Room", "Modality", "Next due", "None" };

    private MarkerLabel _label;

    public string LabelChoice
    {
        get => LabelChoices[(int)_label];
        set
        {
            var index = Math.Max(0, LabelChoices.ToList().IndexOf(value));
            if ((int)_label == index) return;
            _label = (MarkerLabel)index;
            FloorMapViewStore.SaveLabel(_label);
            OnPropertyChanged();
            RaiseScene();
        }
    }

    public BulkObservableCollection<FloorMapToneChip> Chips { get; } = new();

    /// <summary>Only units with open follow-ups (a chip with the follow-up dot).</summary>
    [ObservableProperty] private bool _onlyFollowUps;

    partial void OnOnlyFollowUpsChanged(bool value) => RaiseScene();

    private bool Matches(MapUnit unit)
    {
        var on = Chips.Where(c => c.IsOn).Select(c => c.Tone).ToList();
        return (on.Count == 0 || on.Contains(unit.Tone)) && (!OnlyFollowUps || unit.OpenFollowUps > 0);
    }

    // ------------------------------------------------------------------ refresh

    private void Refresh()
    {
        Floors.ReplaceAll(_data.Maps.Select((m, i) => new FloorMapFloorRow(m.Id!.Value, m.Floor,
            i == 0 || !string.Equals(_data.Maps[i - 1].BuildingName, m.BuildingName, StringComparison.CurrentCultureIgnoreCase)
                ? m.BuildingName.Length > 0 ? m.BuildingName : _data.Maps.Any(x => x.BuildingName.Length > 0) ? "Other floors" : null
                : null,
            FloorMapLayout.Summary(m, _units, _data.Markers).Count, FloorMapLayout.Summary(m, _units, _data.Markers).Worst, m.Id == Floor?.Id)));
        var onFloor = _units.Where(u => _data.MarkerOf(u.UnitId)?.FloorMapId is { } id && id == Floor?.Id).ToList();
        var chipsOn = Chips.Where(c => c.IsOn).Select(c => c.Tone).ToHashSet();
        Chips.ReplaceAll(FloorMapLayout.ToneChips.Select(t => new FloorMapToneChip(t.Tone, t.Label, onFloor.Count(u => u.Tone == t.Tone), RaiseScene)
        {
            IsOn = chipsOn.Contains(t.Tone)
        }));
        RefreshTray();
        OnPropertyChanged(nameof(FloorSummary));
        OnPropertyChanged(nameof(ShowsTray));
        OnPropertyChanged(nameof(SelectedUnit));
        RaiseRoomState();
        RefreshNotes();
        ResetRoute();
        RaiseMr();
        RaiseScene();
    }

    private void RefreshTray()
    {
        Unplaced.ReplaceAll(FloorMapLayout.Unplaced(_units, _data.Markers, Floor).Select(u => new FloorMapTrayUnit(u.UnitId, u.Name,
            string.Join(" · ", new[] { u.Modality, u.Room, u.Location }.Where(x => !string.IsNullOrWhiteSpace(x))),
            Floor is not null && FloorMapLayout.Suggests(u, Floor), u.UnitId == PlacingUnitId)));
        OnPropertyChanged(nameof(HasUnplaced));
    }

    // ------------------------------------------------------------------ the canvas host

    public event EventHandler? SceneChanged;

    [ObservableProperty] private FloorMapScene? _scene;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectTool), nameof(ToolHint))]
    private FloorMapTool _tool = FloorMapTool.Select;

    public bool IsSelectTool => Tool == FloorMapTool.Select;

    partial void OnToolChanged(FloorMapTool value)
    {
        if (value != FloorMapTool.Place && PlacingUnitId is not null)
        {
            PlacingUnitId = null;
            RefreshTray();
        }

        ToolPoints.Clear();
        OnToolChangedMore(value);
        RaiseScene();
    }

    partial void OnToolChangedMore(FloorMapTool value);

    /// <summary>The points the current tool has collected (Set Scale's two points, Measure's two points).</summary>
    private List<MapPoint> ToolPoints { get; } = new();

    public bool CanMoveMarkers => CanEdit && Tool == FloorMapTool.Select;

    /// <summary>A line at the top of the drawing telling what the tool wants next.</summary>
    public string? ToolHint => Tool switch
    {
        FloorMapTool.Place when PlacingUnitId is { } id => $"Click where {_units.FirstOrDefault(u => u.UnitId == id)?.RoomOrName ?? "the unit"} is. Esc stops.",
        _ => MoreToolHint(Tool)
    };

    private void RaiseScene()
    {
        Scene = BuildScene();
        OnPropertyChanged(nameof(ToolHint));
        SceneChanged?.Invoke(this, EventArgs.Empty);
    }

    private FloorMapScene? BuildScene()
    {
        if (Floor is not { } map || _picture is null || _transform is null) return null;
        var markers = _data.Markers.Where(m => m.FloorMapId == map.Id).Select(m => (Marker: m, Unit: _units.FirstOrDefault(u => u.UnitId == m.UnitId)))
            .Where(x => x.Unit is not null)
            .Select(x => Visual(x.Marker, x.Unit!))
            .OrderBy(v => v.Selected).ToList();
        return new FloorMapScene(_picture, _transform, markers, NotesOnFloor(map), WallsOnFloor(map), RouteOnFloor(map), ToolPoints.ToList(),
            ShowsEntrance(map) ? map.Paths.Entrance : null, ShowsEntrance(map) ? map.Paths.Lift : null, ToolHint, map.MetresPerPixel, map.PixelWidth,
            DrawingOpacity(map), [.. MrOverlays(map), .. TraceOverlays(map)]);
    }

    private FloorMapMarkerVisual Visual(UnitMapMarker marker, MapUnit unit) => new(
        unit.UnitId, marker.Point, ToneFor(unit), MarkerInner(unit), LabelFor(unit), !Matches(unit) || IsDimmedMore(unit),
        unit.UnitId == SelectedUnitId, unit.IsPortable, unit.OpenFollowUps > 0, marker.Outline, ShowsPoints, ShowsOutlines && marker.Outline is not null,
        RingOf(unit), IsHatched(unit));

    // Later stages fill these in (visit mode, layers, outlines, trace).
    private partial string MarkerInner(MapUnit unit);
    private partial PinTone ToneFor(MapUnit unit);
    private partial string LabelFor(MapUnit unit);
    private partial bool IsDimmedMore(MapUnit unit);
    private partial PinTone? RingOf(MapUnit unit);
    private partial bool IsHatched(MapUnit unit);
    private partial IReadOnlyList<MapPoint> NotesOnFloor(SiteFloorMap map);
    private partial IReadOnlyList<MapLine> WallsOnFloor(SiteFloorMap map);
    private partial IReadOnlyList<MapPoint> RouteOnFloor(SiteFloorMap map);
    private partial bool ShowsEntrance(SiteFloorMap map);
    private partial double DrawingOpacity(SiteFloorMap map);
    private partial FloorMapAdjustments ShownAdjustments(SiteFloorMap map);
    private partial string? MoreToolHint(FloorMapTool tool);
    private partial bool ShowsPoints { get; }
    private partial bool ShowsOutlines { get; }

    public void MarkerClicked(int unitId)
    {
        if (Tool == FloorMapTool.Place) return;
        SelectedUnitId = SelectedUnitId == unitId ? null : unitId;
        UnitClickedMore(unitId);
    }

    partial void UnitClickedMore(int unitId);

    /// <summary>A double-click on a marker opens the unit's record.</summary>
    public void MarkerOpened(int unitId) => _openUnit(unitId);

    public void MarkerMoved(int unitId, MapPoint point)
    {
        if (!CanEdit || Floor?.Id is not { } mapId) return;
        if (Try("Move unit", () => FloorMapManager.PlaceMarker(unitId, mapId, point))) Reload();
    }

    public void DrawingClicked(MapPoint point, ViewPoint view)
    {
        switch (Tool)
        {
            case FloorMapTool.Place when PlacingUnitId is { } id:
                Place(id, point);
                break;
            case FloorMapTool.Select:
                DrawingSelectClicked(point);
                break;
            default:
                ToolClicked(point, view);
                break;
        }
    }

    private partial void ToolClicked(MapPoint point, ViewPoint view);

    public void DrawingDragged(ViewPoint from, ViewPoint to) => ToolDragged(from, to);

    private partial void ToolDragged(ViewPoint from, ViewPoint to);

    public void UnitDropped(int unitId, MapPoint point) => Place(unitId, point);

    public string? TooltipFor(int unitId)
    {
        if (_units.FirstOrDefault(u => u.UnitId == unitId) is not { } u) return null;
        var lines = new List<string> { u.Name, string.Join(" · ", new[] { u.Modality, u.Room }.Where(x => x is not null)), u.StateText };
        if (u.OpenFollowUps > 0) lines.Add(u.OpenFollowUps.Plural("open follow-up"));
        if (u.IsPortable) lines.Add("Portable: this is its home room");
        lines.Add("Double-click to open the unit");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Esc: stops the tool, then clears the selection.</summary>
    [RelayCommand]
    private void Escape()
    {
        if (Tool != FloorMapTool.Select) Tool = FloorMapTool.Select;
        else SelectedUnitId = null;
    }

    [RelayCommand]
    private void UseSelectTool() => Tool = FloorMapTool.Select;
}
