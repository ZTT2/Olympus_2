using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

/// <summary>One wall or door Find Walls proposes (B3.33), waiting for the person to accept or reject it.</summary>
public sealed partial class WallProposalRow(int number, MapLine line, bool isDoor, string text) : ObservableObject
{
    public int Number { get; } = number;
    public MapLine Line { get; } = line;
    public bool IsDoor { get; } = isDoor;
    public string Text { get; } = text;
    public string Label => (IsDoor ? "Door " : "Wall ") + Number;
}

// Find Walls (B3.33, glossary: Find Walls): walls at any angle and door openings found on the drawing by line detection (WallFinder), shown
// over the drawing as numbered proposals. Nothing is added until the person accepts a proposal (one, or all); a rejected one is dropped.
// Accepted walls join the traced walls, accepted doors the trace's doors. Proposals already traced are left out.
public sealed partial class FloorMapsViewModel
{
    public BulkObservableCollection<WallProposalRow> WallProposals { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasWallProposals))] private bool _isFindingWalls;

    public bool HasWallProposals => WallProposals.Count > 0;

    public string WallProposalsText => WallProposals.Count == 0
        ? string.Empty
        : $"{WallProposals.Count(p => !p.IsDoor).Plural("wall")} and {WallProposals.Count(p => p.IsDoor).Plural("door")} to review. Nothing is added until you accept it.";

    /// <summary>The proposals and the accepted doors, as the canvas draws them.</summary>
    private IReadOnlyList<FloorMapOverlay> TraceOverlays(SiteFloorMap map)
    {
        var list = new List<FloorMapOverlay>();
        if (ShowsTrace || IsTracing)
            list.AddRange(map.Trace.Doors.Select(d => new FloorMapOverlay([new MapPoint(d.X1, d.Y1), new MapPoint(d.X2, d.Y2)], PinTone.Muted, false, true, null, false)));
        if (IsTracing)
            list.AddRange(WallProposals.Select(p => new FloorMapOverlay([new MapPoint(p.Line.X1, p.Line.Y1), new MapPoint(p.Line.X2, p.Line.Y2)],
                p.IsDoor ? PinTone.Success : PinTone.Warning, false, p.IsDoor, p.Number.ToString(System.Globalization.CultureInfo.CurrentCulture), false)));
        return list;
    }

    [RelayCommand]
    private async Task FindWalls()
    {
        if (!CanEdit || Floor is not { Id: not null } map || _shown is not { } shown || _transform is not { } t || IsFindingWalls) return;
        IsFindingWalls = true;
        try
        {
            var found = await Task.Run(() => WallFinder.Find(shown));
            ShowProposals(map, found.Select(c => (Line: ToLine(t, c.A, c.B), c.IsDoor)).ToList());
            if (WallProposals.Count == 0) NotifyUser("No walls found", "Try Clean Up and Blank Out in Simplify first, or draw the walls.", false);
        }
        finally
        {
            IsFindingWalls = false;
        }
    }

    private static MapLine ToLine(FloorMapTransform t, ViewPoint a, ViewPoint b)
    {
        var pa = t.ToOriginal(a);
        var pb = t.ToOriginal(b);
        return new MapLine(Clamp(pa.X), Clamp(pa.Y), Clamp(pb.X), Clamp(pb.Y));
    }

    /// <summary>Lists the proposals (in fractions of the original drawing), leaving out those the trace already has.</summary>
    internal void ShowProposals(SiteFloorMap map, IReadOnlyList<(MapLine Line, bool IsDoor)> found)
    {
        const double tolerance = 0.006;
        var traced = map.Trace.Walls.Concat(map.Trace.Doors).ToList();
        var fresh = found.Where(f => !traced.Any(w => Near(w, f.Line, tolerance))).ToList();
        var walls = 0;
        var doors = 0;
        WallProposals.ReplaceAll(fresh.Select(f =>
        {
            var metres = map.Metres(new MapPoint(f.Line.X1, f.Line.Y1), new MapPoint(f.Line.X2, f.Line.Y2));
            var length = metres is { } m ? $"{m:0.0} m" : "no scale";
            return new WallProposalRow(f.IsDoor ? ++doors : ++walls, f.Line, f.IsDoor, length);
        }).OrderBy(p => p.IsDoor).ToList());
        RaiseProposals();
    }

    private static bool Near(MapLine traced, MapLine line, double tolerance)
    {
        var a = new WallCandidate(new ViewPoint(traced.X1, traced.Y1), new ViewPoint(traced.X2, traced.Y2), false);
        var b = new WallCandidate(new ViewPoint(line.X1, line.Y1), new ViewPoint(line.X2, line.Y2), false);
        return WallFinder.Covers(a, b, tolerance);
    }

    [RelayCommand]
    private void AcceptProposal(WallProposalRow? row)
    {
        if (row is null) return;
        Accept([row]);
    }

    [RelayCommand]
    private void RejectProposal(WallProposalRow? row)
    {
        if (row is null || !WallProposals.Remove(row)) return;
        RaiseProposals();
    }

    [RelayCommand]
    private void AcceptAllProposals() => Accept(WallProposals.ToList());

    [RelayCommand]
    private void RejectAllProposals()
    {
        WallProposals.Clear();
        RaiseProposals();
    }

    private void Accept(IReadOnlyList<WallProposalRow> rows)
    {
        if (!CanEdit || Floor is not { Id: { } id } map || rows.Count == 0) return;
        var trace = map.Trace with
        {
            Walls = map.Trace.Walls.Concat(rows.Where(r => !r.IsDoor).Select(r => r.Line)).ToList(),
            Doors = map.Trace.Doors.Concat(rows.Where(r => r.IsDoor).Select(r => r.Line)).ToList()
        };
        if (!Try("Trace", () => FloorMapManager.SaveTrace(id, trace))) return;
        foreach (var row in rows) WallProposals.Remove(row);
        Reload();
        RaiseTrace();
        RaiseProposals();
    }

    private void RaiseProposals()
    {
        OnPropertyChanged(nameof(HasWallProposals));
        OnPropertyChanged(nameof(WallProposalsText));
        RaiseScene();
    }
}
