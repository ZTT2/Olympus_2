using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

// The walking route (glossary: Walking route): from the floor's entrance through the units to test, numbered, with metres and
// minutes when the floor has a scale, ending at the lift or stairs for the next floor. Straight legs between points: an honest
// guide, not a path through corridors. The order is computed, never stored; only the entrance and lift points are kept.
public sealed partial class FloorMapsViewModel
{
    [ObservableProperty] private bool _showsRoute;
    [ObservableProperty] private bool _routeMostUrgentFirst;
    [ObservableProperty] private bool _routeIncludesUpToDate;

    private WalkingRoute? _route;

    private void ResetRoute()
    {
        _route = null;
        OnPropertyChanged(nameof(RouteSummary));
        OnPropertyChanged(nameof(RouteSteps));
    }

    partial void OnShowsRouteChanged(bool value) => RouteChanged();
    partial void OnRouteMostUrgentFirstChanged(bool value) => RouteChanged();
    partial void OnRouteIncludesUpToDateChanged(bool value) => RouteChanged();

    public bool RouteShortestWalk
    {
        get => !RouteMostUrgentFirst;
        set => RouteMostUrgentFirst = !value;
    }

    private void RouteChanged()
    {
        _route = null;
        OnPropertyChanged(nameof(RouteShortestWalk));
        RaiseScene();
        OnPropertyChanged(nameof(RouteSummary));
        OnPropertyChanged(nameof(RouteSteps));
    }

    /// <summary>The route on the shown floor (null when it is off or has no stops).</summary>
    public WalkingRoute? Route => ShowsRoute && Floor is { } map ? _route ??= BuildRoute(map) : null;

    private WalkingRoute? BuildRoute(SiteFloorMap map)
    {
        var stops = _data.Markers.Where(m => m.FloorMapId == map.Id)
            .Select(m => (Marker: m, Unit: _units.FirstOrDefault(u => u.UnitId == m.UnitId)))
            .Where(x => x.Unit is not null && (RouteIncludesUpToDate || x.Unit.Tone is PinTone.Error or PinTone.Warning))
            .Select(x => (x.Unit!.UnitId, x.Marker.Point, x.Unit.Tone)).ToList();
        if (stops.Count == 0) return null;
        var start = map.Paths.Entrance ?? stops.OrderBy(s => s.Point.X).ThenBy(s => s.Point.Y).First().Point;
        return FloorMapLayout.Route(start, stops, RouteMostUrgentFirst ? RouteOrder.MostUrgentFirst : RouteOrder.ShortestWalk,
            map.PixelWidth, map.PixelHeight, map.MetresPerPixel, map.Paths.Lift);
    }

    private partial IReadOnlyList<MapPoint> RouteOnFloor(SiteFloorMap map) => Route?.Path ?? (IReadOnlyList<MapPoint>)Array.Empty<MapPoint>();

    private partial bool ShowsEntrance(SiteFloorMap map) => ShowsRoute || Tool is FloorMapTool.Entrance or FloorMapTool.Lift;

    /// <summary>A marker on the route shows its stop number; otherwise the modality's initials.</summary>
    private partial string MarkerInner(MapUnit unit) =>
        Route?.Stops.FirstOrDefault(s => s.UnitId == unit.UnitId) is { } stop ? stop.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : FloorMapLayout.Initials(unit.Modality);

    /// <summary>Units left off the route are faded.</summary>
    private bool IsOffRoute(MapUnit unit) => ShowsRoute && Route is { } route && route.Stops.All(s => s.UnitId != unit.UnitId);

    public string? RouteSummary => !ShowsRoute ? null
        : Route is not { } route ? RouteIncludesUpToDate ? "No units on this floor." : "No units with work due on this floor."
        : string.Join(" · ", new[]
        {
            route.Stops.Count.Plural("stop"),
            route.TotalMetres is { } m ? $"{m:0} m" : null,
            route.Minutes is { } min ? $"about {min} min walking" : null,
            route.TotalMetres is null ? "Set Scale for distances" : null,
            Floor?.Paths.Entrance is null ? "starts at the first unit (no entrance set)" : null
        }.Where(x => x is not null));

    /// <summary>The route as steps: "1  Room 101 · Unit · 12 m", then the lift.</summary>
    public IReadOnlyList<string> RouteSteps => Route is not { } route ? Array.Empty<string>() : route.Stops
        .Select(s => (Stop: s, Unit: _units.FirstOrDefault(u => u.UnitId == s.UnitId)))
        .Select(x => $"{x.Stop.Number}  {x.Unit?.RoomOrName ?? "Unit"}{(x.Unit?.Room is null ? "" : " · " + x.Unit.Name)}{(x.Stop.LegMetres is { } leg ? $" · {leg:0} m" : "")}")
        .Concat(Floor?.Paths.Lift is null ? Array.Empty<string>() : new[] { "Then the lift or stairs for the next floor" })
        .ToList();

    [RelayCommand]
    private void SetEntrance() => Tool = Tool == FloorMapTool.Entrance ? FloorMapTool.Select : FloorMapTool.Entrance;

    [RelayCommand]
    private void SetLift() => Tool = Tool == FloorMapTool.Lift ? FloorMapTool.Select : FloorMapTool.Lift;

    private void PathPointClicked(MapPoint point)
    {
        if (!CanEdit || Floor is not { Id: { } id } map) return;
        var paths = Tool == FloorMapTool.Entrance ? map.Paths with { Entrance = point } : map.Paths with { Lift = point };
        if (!Try("Walking route", () => FloorMapManager.SavePaths(id, paths))) return;
        Tool = FloorMapTool.Select;
        _route = null;
        Reload();
        RouteChanged();
    }

    [RelayCommand]
    private void ClearPathPoints()
    {
        if (!CanEdit || Floor?.Id is not { } id) return;
        if (!Try("Walking route", () => FloorMapManager.SavePaths(id, new FloorMapPaths()))) return;
        Reload();
        RouteChanged();
    }
}
