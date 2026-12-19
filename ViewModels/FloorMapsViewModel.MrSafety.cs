using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

// The MR safety layer (B3.15; glossary: MR safety layer): each placed MR unit's fringe-field lines from its magnet model (the extents typed from
// the vendor's siting drawing, never built in) and the MR zones I to IV painted on the floor. Read when the layer is turned on; zones are kept in
// the floor's traced drawing (DrawingData), the bore angle on the unit's marker.
public sealed partial class FloorMapsViewModel
{
    private Dictionary<int, MagnetFringe> _fringes = new();

    /// <summary>Shows the MR safety layer: zones and fringe-field lines.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsMrPanel))] private bool _showsMrSafety;

    /// <summary>The zone the MR Zone tool paints, 1 to 4.</summary>
    [ObservableProperty] private int _zoneLevel = 4;

    public bool ShowsMrPanel => ShowsMrSafety && HasFloor;

    public bool CanPaintZones => CanEdit && ShowsMrPanel;

    partial void OnShowsMrSafetyChanged(bool value)
    {
        if (!value && Tool == FloorMapTool.MrZone) Tool = FloorMapTool.Select;
        if (value) LoadFringes();
        else RaiseScene();
        RaiseMr();
    }

    private void LoadFringes()
    {
        var magnets = _units.Where(u => MrSafetyLayer.IsMagnet(u.Modality)).Select(u => u.UnitId).ToList();
        _ = Loading.Run("the magnets' fringe-field lines", () => ReadFringes(magnets), fringes =>
        {
            _fringes = fringes;
            RaiseScene();
            RaiseMr();
        });
    }

    /// <summary>Each MR unit's fringe-field lines from its linked reference model.</summary>
    internal static Dictionary<int, MagnetFringe> ReadFringes(IEnumerable<int> unitIds)
    {
        var result = new Dictionary<int, MagnetFringe>();
        foreach (var id in unitIds)
        {
            var unit = EquipmentManager.GetUnit(id);
            var model = unit?.ReferenceModelID is { } modelId ? ReferenceDataManager.GetReferenceModel(modelId) : null;
            result[id] = MrSafetyLayer.Fringe(id, model);
        }

        return result;
    }

    /// <summary>The zones and the lines of the MR units on this floor, as the canvas and the print draw them (zones first, so lines stay on top).</summary>
    internal IReadOnlyList<FloorMapOverlay> MrOverlays(SiteFloorMap map)
    {
        if (!ShowsMrSafety) return [];
        var list = map.Trace.MrZones.Select(z => new FloorMapOverlay(FloorMapGeometry.Corners(z.Area), ZoneTone(z.Level), true, false, z.Name)).ToList();
        foreach (var (marker, line) in LinesOn(map))
            if (MrSafetyLayer.Contour(marker.Point, line, marker.BoreAngle, map.MetresPerPixel, map.PixelWidth, map.PixelHeight) is { } contour)
                list.Add(new FloorMapOverlay(contour, line.IsControlledAreaLine ? PinTone.Error : PinTone.Warning, false, !line.IsControlledAreaLine, line.Label));
        return list;
    }

    private IEnumerable<(UnitMapMarker Marker, FringeLine Line)> LinesOn(SiteFloorMap map) =>
        _data.Markers.Where(m => m.FloorMapId == map.Id && _fringes.ContainsKey(m.UnitId))
            .SelectMany(m => _fringes[m.UnitId].Lines.Select(l => (m, l)));

    /// <summary>Zone I muted, II green, III amber, IV red: the farther in, the stronger.</summary>
    public static PinTone ZoneTone(int level) => level switch { 4 => PinTone.Error, 3 => PinTone.Warning, 2 => PinTone.Success, _ => PinTone.Muted };

    /// <summary>What the layer found on this floor: one line per MR unit, and the zone check.</summary>
    public IReadOnlyList<string> MrNotes
    {
        get
        {
            if (!ShowsMrSafety || Floor is not { } map) return [];
            var notes = new List<string>();
            var onFloor = _data.Markers.Where(m => m.FloorMapId == map.Id && _fringes.ContainsKey(m.UnitId)).ToList();
            if (onFloor.Count == 0) notes.Add("No MR unit is placed on this floor.");
            if (onFloor.Count > 0 && !map.HasScale) notes.Add("Set the scale of this floor to draw the fringe-field lines in metres.");
            foreach (var marker in onFloor)
            {
                var fringe = _fringes[marker.UnitId];
                var name = _units.FirstOrDefault(u => u.UnitId == marker.UnitId)?.RoomOrName ?? "MR unit";
                if (fringe.Missing is { } missing) notes.Add($"{name}: {missing}");
                foreach (var line in fringe.Lines)
                    notes.Add(string.Create(CultureInfo.CurrentCulture, $"{name}: {line.Label}, {line.AxialMetres:0.0#} m along the bore, {line.RadialMetres:0.0#} m across."));
                if (!map.HasScale || map.Trace.MrZones.Count == 0) continue;
                foreach (var line in fringe.Lines.Where(l => l.IsControlledAreaLine))
                    if (MrSafetyLayer.Contour(marker.Point, line, marker.BoreAngle, map.MetresPerPixel, map.PixelWidth, map.PixelHeight) is { } c
                        && MrSafetyLayer.OutsideControlledZones(c, map.Trace.MrZones) is > 0 and var outside)
                        notes.Add($"{name}: part of the {line.Label} ({outside * 100 / c.Count} %) lies outside Zones III and IV. " +
                                  "IEC 60601-2-33 puts it inside the controlled access area; the ACR Manual on MR Safety restricts it to Zone III or IV.");
            }

            if (onFloor.Count > 0)
                notes.Add("Lines are ellipses through the vendor's radial and axial extents: the vendor's siting drawing is the reference, and the field also reaches the floors above and below.");
            return notes;
        }
    }

    public bool HasMrNotes => MrNotes.Count > 0;

    public string ZoneText => Floor?.Trace.MrZones.Count is { } n and > 0 ? n.Plural("zone") + " painted" : "No zones painted on this floor.";

    public bool HasZones => Floor?.Trace.MrZones.Count > 0;

    /// <summary>The selected unit is an MR unit placed on this floor: its bore can be turned.</summary>
    public bool CanTurnBore => CanEdit && ShowsMrSafety && SelectedUnit is { } u && MrSafetyLayer.IsMagnet(u.Modality) && _data.MarkerOf(u.UnitId) is not null;

    public string BoreText => SelectedUnitId is { } id && _data.MarkerOf(id) is { } m
        ? string.Create(CultureInfo.CurrentCulture, $"Bore axis {m.BoreAngle ?? 0:0}° from the drawing's horizontal")
        : string.Empty;

    private void RaiseMr()
    {
        OnPropertyChanged(nameof(MrNotes));
        OnPropertyChanged(nameof(HasMrNotes));
        OnPropertyChanged(nameof(ZoneText));
        OnPropertyChanged(nameof(HasZones));
        OnPropertyChanged(nameof(CanTurnBore));
        OnPropertyChanged(nameof(BoreText));
        OnPropertyChanged(nameof(ShowsMrPanel));
        OnPropertyChanged(nameof(CanPaintZones));
    }

    /// <summary>Paint Zone I…IV: the next drag on the drawing is a box of that zone.</summary>
    [RelayCommand]
    private void PaintZone(string? level)
    {
        if (!CanEdit || !int.TryParse(level, NumberStyles.Integer, CultureInfo.InvariantCulture, out var zone) || zone is < MrZone.Lowest or > MrZone.Highest) return;
        ZoneLevel = zone;
        Tool = FloorMapTool.MrZone;
    }

    private void ZoneDragged(ViewPoint from, ViewPoint to)
    {
        if (!CanEdit || Floor is not { Id: { } id } map || _transform is not { } t) return;
        if (MrSafetyLayer.ZoneFrom(t.ToOriginal(from), t.ToOriginal(to), ZoneLevel) is not { } zone) return;
        SaveZones(id, map, map.Trace.MrZones.Append(zone).ToList());
    }

    /// <summary>A click with the MR Zone tool takes the zone on top off.</summary>
    private void ZoneClicked(MapPoint point)
    {
        if (!CanEdit || Floor is not { Id: { } id } map || MrSafetyLayer.ZoneAt(map.Trace.MrZones, point) is not { } zone) return;
        SaveZones(id, map, map.Trace.MrZones.Where(z => !ReferenceEquals(z, zone)).ToList());
    }

    [RelayCommand]
    private void UndoZone()
    {
        if (!CanEdit || Floor is not { Id: { } id } map || map.Trace.MrZones.Count == 0) return;
        SaveZones(id, map, map.Trace.MrZones.Take(map.Trace.MrZones.Count - 1).ToList());
    }

    [RelayCommand]
    private void ClearZones()
    {
        if (!CanEdit || Floor is not { Id: { } id } map || map.Trace.MrZones.Count == 0) return;
        SaveZones(id, map, []);
    }

    private void SaveZones(int id, SiteFloorMap map, IReadOnlyList<MrZone> zones)
    {
        if (!Try("MR zones", () => FloorMapManager.SaveTrace(id, map.Trace with { MrZones = zones }))) return;
        Reload();
        RaiseMr();
    }

    /// <summary>Turns the selected MR unit's bore by the given degrees (15 or 90).</summary>
    [RelayCommand]
    private void TurnBore(string? degrees)
    {
        if (!CanTurnBore || SelectedUnitId is not { } id || _data.MarkerOf(id) is not { } marker
            || !double.TryParse(degrees, NumberStyles.Float, CultureInfo.InvariantCulture, out var by)) return;
        if (!Try("Turn bore", () => FloorMapManager.SetBoreAngle(id, (marker.BoreAngle ?? 0) + by))) return;
        Reload();
        RaiseMr();
    }
}
