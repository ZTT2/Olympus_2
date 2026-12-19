using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

// The traced drawing (glossary: Traced drawing, beta): wall lines over the import, found by Trace Walls (long straight runs of
// ink, horizontal and vertical only) and edited by hand (Draw Wall, Undo Wall). Shown crisp in both themes with the scan faded.
// Kept in fractions of the original drawing, so Simplify and turns never move it.
public sealed partial class FloorMapsViewModel
{
    /// <summary>Shows the traced walls with the scan faded behind them.</summary>
    [ObservableProperty] private bool _showsTrace;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSidePanelFree), nameof(ShowsSidePanelUnits))]
    private bool _isTracing;

    /// <summary>How much of the scan shows behind the traced walls.</summary>
    public const double TracedScanOpacity = 0.15;

    partial void OnShowsTraceChanged(bool value) => RaiseScene();

    public bool HasTrace => Floor?.Trace.Walls.Count > 0;
    public string TraceText => Floor?.Trace.Walls.Count is { } n and > 0 ? n.Plural("wall") + " traced" : "Nothing traced yet.";

    private void RaiseTrace()
    {
        OnPropertyChanged(nameof(HasTrace));
        OnPropertyChanged(nameof(TraceText));
    }

    private partial IReadOnlyList<MapLine> WallsOnFloor(SiteFloorMap map) =>
        ShowsTrace || IsTracing ? map.Trace.Walls : Array.Empty<MapLine>();

    private partial double DrawingOpacity(SiteFloorMap map) => (ShowsTrace || IsTracing) && map.Trace.Walls.Count > 0 ? TracedScanOpacity : 1;

    [RelayCommand]
    private void StartTrace()
    {
        if (!CanEdit || Floor is null) return;
        IsFloorFormOpen = false;
        IsSimplifying = false;
        IsSettingScale = false;
        IsTracing = true;
        RaiseTrace();
        RaiseScene();
    }

    [RelayCommand]
    private void CloseTrace()
    {
        IsTracing = false;
        WallProposals.Clear();
        RaiseProposals();
        if (Tool == FloorMapTool.TraceEdit) Tool = FloorMapTool.Select;
        RaiseScene();
    }

    /// <summary>Trace Walls (beta): replaces the trace with the long straight ink runs of the drawing as shown.</summary>
    [RelayCommand]
    private void TraceWalls()
    {
        if (!CanEdit || Floor?.Id is not { } id || _shown is not { } shown || _transform is not { } t) return;
        var walls = FloorMapImage.TraceWalls(shown)
            .Select(w => (A: t.ToOriginal(w.A), B: t.ToOriginal(w.B)))
            .Select(w => new MapLine(Clamp(w.A.X), Clamp(w.A.Y), Clamp(w.B.X), Clamp(w.B.Y))).ToList();
        SaveWalls(id, walls);
        if (walls.Count == 0) NotifyUser("No walls found", "Try Clean Up and Blank Out in Simplify first, or draw the walls.", false);
    }

    private static double Clamp(double v) => Math.Clamp(v, 0, 1);

    [RelayCommand]
    private void StartDrawWall() => Tool = Tool == FloorMapTool.TraceEdit ? FloorMapTool.Select : FloorMapTool.TraceEdit;

    /// <summary>Draw Wall: a drag adds a wall; one that is nearly level or upright is straightened.</summary>
    private void WallDragged(ViewPoint from, ViewPoint to)
    {
        if (!CanEdit || Floor is not { Id: { } id } map || _transform is not { } t) return;
        if (Math.Abs(from.X - to.X) + Math.Abs(from.Y - to.Y) < 6) return;
        if (Math.Abs(to.Y - from.Y) < Math.Abs(to.X - from.X) * 0.1) to = to with { Y = from.Y };
        else if (Math.Abs(to.X - from.X) < Math.Abs(to.Y - from.Y) * 0.1) to = to with { X = from.X };
        var a = t.ToOriginal(from);
        var b = t.ToOriginal(to);
        SaveWalls(id, map.Trace.Walls.Append(new MapLine(Clamp(a.X), Clamp(a.Y), Clamp(b.X), Clamp(b.Y))).ToList());
    }

    [RelayCommand]
    private void UndoWall()
    {
        if (!CanEdit || Floor is not { Id: { } id } map || map.Trace.Walls.Count == 0) return;
        SaveWalls(id, map.Trace.Walls.Take(map.Trace.Walls.Count - 1).ToList());
    }

    [RelayCommand]
    private void ClearTrace()
    {
        if (!CanEdit || Floor?.Id is not { } id) return;
        if (!Try("Trace", () => FloorMapManager.SaveTrace(id, Floor.Trace with { Walls = Array.Empty<MapLine>(), Doors = Array.Empty<MapLine>() }))) return;
        Reload();
        RaiseTrace();
    }

    /// <summary>Saves the walls and keeps the rest of the drawing data (the MR zones, B3.15).</summary>
    private void SaveWalls(int id, IReadOnlyList<MapLine> walls)
    {
        var trace = (Floor?.Id == id ? Floor.Trace : FloorMapManager.ForSite(SiteId).Map(id)?.Trace) ?? new FloorMapTrace();
        if (!Try("Trace", () => FloorMapManager.SaveTrace(id, trace with { Walls = walls }))) return;
        Reload();
        RaiseTrace();
    }
}
