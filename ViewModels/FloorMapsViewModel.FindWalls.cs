using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

/// <summary>One wall or door Find Walls proposes (B3.33), waiting for the person to accept or reject it. W1, W2… and D1, D2… on the drawing.</summary>
public sealed class WallProposalRow(int number, MapLine line, bool isDoor, string text) : ObservableObject
{
    public int Number { get; } = number;
    public MapLine Line { get; } = line;
    public bool IsDoor { get; } = isDoor;
    public string Text { get; } = text;
    public string Label => (IsDoor ? "Door " : "Wall ") + Number.ToString(CultureInfo.CurrentCulture);
    public string Tag => (IsDoor ? "D" : "W") + Number.ToString(CultureInfo.InvariantCulture);
    public string AcceptName => "Accept " + Label;
    public string RejectName => "Reject " + Label;
}

// Find Walls (B3.33, glossary: Find Walls): walls at any angle and door openings found on the drawing by line detection (WallFinder), shown
// over the drawing as W1…/D1… proposals. Nothing is added until the person accepts a proposal (one, or all, with a confirmation past 20); a
// rejected one is dropped. The proposals belong to the floor they were found on: a floor change, Trace… or a result that arrives after the
// floor changed clears them, and Accept refuses a proposal of another floor. Proposals already traced are left out.
public sealed partial class FloorMapsViewModel
{
    /// <summary>Accept All asks first past this many proposals.</summary>
    public const int ConfirmAcceptAllOver = 20;

    public BulkObservableCollection<WallProposalRow> WallProposals { get; } = new();

    private int? _proposalFloorId;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasWallProposals))] private bool _isFindingWalls;

    /// <summary>Accept All past <see cref="ConfirmAcceptAllOver"/> proposals is waiting for Yes or No.</summary>
    [ObservableProperty] private bool _isConfirmingAcceptAll;

    /// <summary>What just happened, for screen readers (a live region in the panel).</summary>
    [ObservableProperty] private string _findWallsStatus = string.Empty;

    public bool HasWallProposals => WallProposals.Count > 0;

    public string WallProposalsText => WallProposals.Count == 0
        ? string.Empty
        : $"{WallProposals.Count(p => !p.IsDoor).Plural("wall")} and {WallProposals.Count(p => p.IsDoor).Plural("door")} to review. Nothing is added until you accept it.";

    public string ConfirmAcceptAllText => $"Add all {WallProposals.Count} proposals to the trace?";

    /// <summary>The proposals and the accepted doors, as the canvas draws them.</summary>
    private IReadOnlyList<FloorMapOverlay> TraceOverlays(SiteFloorMap map)
    {
        var list = new List<FloorMapOverlay>();
        if (ShowsTrace || IsTracing)
            list.AddRange(map.Trace.Doors.Select(d => new FloorMapOverlay([new MapPoint(d.X1, d.Y1), new MapPoint(d.X2, d.Y2)], PinTone.Muted, false, true, null, false)));
        if (IsTracing && _proposalFloorId == map.Id)
            list.AddRange(WallProposals.Select(p => new FloorMapOverlay([new MapPoint(p.Line.X1, p.Line.Y1), new MapPoint(p.Line.X2, p.Line.Y2)],
                p.IsDoor ? PinTone.Success : PinTone.Warning, false, p.IsDoor, p.Tag, false)));
        return list;
    }

    private void ClearProposals()
    {
        WallProposals.Clear();
        _proposalFloorId = null;
        IsConfirmingAcceptAll = false;
        RaiseProposals();
    }

    [RelayCommand]
    private async Task FindWalls()
    {
        if (!CanEdit || Floor is not { Id: { } floorId } || _shown is not { } shown || _transform is not { } t || IsFindingWalls) return;
        ClearProposals();
        IsFindingWalls = true;
        FindWallsStatus = "Looking for walls…";
        try
        {
            var found = await Task.Run(() => WallFinder.TryFind(shown));
            // The person may have moved to another floor meanwhile: this result is not for the floor shown now.
            if (Floor?.Id != floorId || !ReferenceEquals(_transform, t)) return;
            if (found is null)
            {
                FindWallsStatus = "Could not look for walls on this drawing.";
                NotifyUser("Find Walls", "Could not look for walls on this drawing.", false);
                return;
            }

            ShowProposals(Floor, found.Select(c => (Line: ToLine(t, c.A, c.B), c.IsDoor)).ToList());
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

    /// <summary>Lists the proposals of <paramref name="map"/> (in fractions of the original drawing), leaving out those the trace already has.</summary>
    internal void ShowProposals(SiteFloorMap map, IReadOnlyList<(MapLine Line, bool IsDoor)> found)
    {
        const double tolerance = 0.006;
        var traced = map.Trace.Walls.Concat(map.Trace.Doors).ToList();
        var fresh = found.Where(f => !traced.Any(w => Near(w, f.Line, tolerance))).ToList();
        var walls = 0;
        var doors = 0;
        WallProposals.ReplaceAll(fresh.OrderBy(f => f.IsDoor).Select(f =>
        {
            var metres = map.Metres(new MapPoint(f.Line.X1, f.Line.Y1), new MapPoint(f.Line.X2, f.Line.Y2));
            var length = metres is { } m ? $"{m:0.0} m" : "no scale";
            return new WallProposalRow(f.IsDoor ? ++doors : ++walls, f.Line, f.IsDoor, length);
        }).ToList());
        _proposalFloorId = map.Id;
        FindWallsStatus = WallProposals.Count == 0 ? "No new walls found." : WallProposalsText;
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
        if (row is null || !WallProposals.Contains(row)) return;
        Accept([row]);
    }

    [RelayCommand]
    private void RejectProposal(WallProposalRow? row)
    {
        if (row is null || !WallProposals.Remove(row)) return;
        FindWallsStatus = row.Label + " rejected.";
        RaiseProposals();
    }

    /// <summary>Accept All: at once up to <see cref="ConfirmAcceptAllOver"/> proposals, else after Yes.</summary>
    [RelayCommand]
    private void AcceptAllProposals()
    {
        if (WallProposals.Count > ConfirmAcceptAllOver && !IsConfirmingAcceptAll)
        {
            IsConfirmingAcceptAll = true;
            OnPropertyChanged(nameof(ConfirmAcceptAllText));
            FindWallsStatus = ConfirmAcceptAllText;
            return;
        }

        IsConfirmingAcceptAll = false;
        Accept(WallProposals.ToList());
    }

    [RelayCommand]
    private void CancelAcceptAll()
    {
        IsConfirmingAcceptAll = false;
        FindWallsStatus = WallProposalsText;
    }

    [RelayCommand]
    private void RejectAllProposals()
    {
        ClearProposals();
        FindWallsStatus = "All proposals rejected.";
    }

    private void Accept(IReadOnlyList<WallProposalRow> rows)
    {
        if (!CanEdit || Floor is not { Id: { } id } map || rows.Count == 0) return;
        if (_proposalFloorId != id)
        {
            // Found on another floor: never add them here.
            ClearProposals();
            return;
        }

        var trace = map.Trace with
        {
            Walls = map.Trace.Walls.Concat(rows.Where(r => !r.IsDoor).Select(r => r.Line)).ToList(),
            Doors = map.Trace.Doors.Concat(rows.Where(r => r.IsDoor).Select(r => r.Line)).ToList()
        };
        if (!Try("Trace", () => FloorMapManager.SaveTrace(id, trace))) return;
        foreach (var row in rows) WallProposals.Remove(row);
        FindWallsStatus = rows.Count == 1 ? rows[0].Label + " added to the trace." : rows.Count.Plural("proposal") + " added to the trace.";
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
