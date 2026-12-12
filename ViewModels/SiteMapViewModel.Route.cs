using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;

namespace Olympus_2.ViewModels;

/// <summary>A site with a location offered for the route, with its due-unit count; ticking it adds it to the route.</summary>
public sealed partial class RouteSiteChoice : ObservableObject
{
    private readonly Action _changed;

    public RouteSiteChoice(SiteMapPin pin, Action changed)
    {
        Pin = pin;
        _changed = changed;
    }

    public SiteMapPin Pin { get; }
    public string Name => Pin.Name;

    /// <summary>"3 units due"; "Nothing due".</summary>
    public string DueText => Pin.DueCount == 0 ? "Nothing due" : $"{Pin.DueCount.Plural("unit")} due";

    public string DueTone => Pin.DueCount == 0 ? Controls.StatusBadgeCell.Neutral : Controls.StatusBadgeCell.Warn;

    [ObservableProperty] private bool _isPicked;

    partial void OnIsPickedChanged(bool value) => _changed();
}

/// <summary>One leg of the planned route: "1. Cedar Ridge → North Clinic", "≈ 12 mi (19 km)".</summary>
public sealed record RouteLegRow(string Text, string Distance);

/// <summary>
/// Plan a Route on the Site Map (SWS.17): tick sites (each with its due-unit count), get a suggested driving order and approximate
/// mileage (<see cref="RouteOrder"/>, shared block #15: straight-line × 1.3, no map service), and add each leg's miles to the visit
/// travel of the site it arrives at on the chosen day (Visit Summary's travel fields). Off by default: the map looks as before.
/// </summary>
public sealed partial class SiteMapViewModel
{
    private RoutePlan? _route;

    /// <summary>The route panel is shown (Plan a Route).</summary>
    [ObservableProperty] private bool _isPlanningRoute;

    /// <summary>The sites on the map that pass the filters, most due first.</summary>
    public BulkObservableCollection<RouteSiteChoice> RouteChoices { get; } = new();

    public BulkObservableCollection<RouteLegRow> RouteLegs { get; } = new();

    /// <summary>"Cedar Ridge → North Clinic → Bay Imaging"; empty with fewer than two sites.</summary>
    [ObservableProperty] private string _routeOrderText = string.Empty;

    /// <summary>"Total ≈ 27 mi (43 km)".</summary>
    [ObservableProperty] private string _routeTotalText = string.Empty;

    [ObservableProperty] private string? _routeMessage;

    /// <summary>The day of the visits the miles are recorded on.</summary>
    [ObservableProperty] private DateTime? _routeDay = DateTime.Today;

    public bool HasRoute => _route is { Legs.Count: > 0 };

    public string RouteEstimateNote => RouteTravel.EstimateNote;

    /// <summary>Add Miles to Visit Travel: administrators and physicists (it writes visit travel).</summary>
    public bool CanRecordRouteMiles => _viewer.CanUsePhysicistApplications;

    partial void OnIsPlanningRouteChanged(bool value)
    {
        if (value) RebuildRouteChoices();
    }

    partial void OnPinsChanged(IReadOnlyList<SiteMapPin> value)
    {
        if (IsPlanningRoute) RebuildRouteChoices();
    }

    private void RebuildRouteChoices()
    {
        var picked = RouteChoices.Where(c => c.IsPicked).Select(c => c.Pin.SiteId).ToHashSet();
        RouteChoices.ReplaceAll(Pins.OrderByDescending(p => p.DueCount).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => new RouteSiteChoice(p, UpdateRoute) { IsPicked = picked.Contains(p.SiteId) }).ToList());
        UpdateRoute();
    }

    private void UpdateRoute()
    {
        RouteMessage = null;
        var stops = RouteChoices.Where(c => c.IsPicked).Select(c => new RouteStop(c.Pin.SiteId, c.Pin.Name, c.Pin.Latitude, c.Pin.Longitude)).ToList();
        _route = stops.Count >= 2 ? RouteOrder.Plan(stops) : null;
        RouteLegs.ReplaceAll(_route?.Legs.Select((l, i) => new RouteLegRow($"{i + 1}. {l.From.Name} → {l.To.Name}", RouteTravel.MilesText(l.Kilometres)))
            .ToList() ?? new List<RouteLegRow>());
        RouteOrderText = _route is null ? (stops.Count == 1 ? "Tick at least one more site." : "Tick the sites to visit.")
            : string.Join(" → ", _route.Order.Select(s => s.Name));
        RouteTotalText = _route is null ? string.Empty : $"Total {RouteTravel.MilesText(_route.TotalKilometres)}";
        OnPropertyChanged(nameof(HasRoute));
    }

    /// <summary>Add Miles to Visit Travel: each leg's miles on the arriving site's visit of <see cref="RouteDay"/>.</summary>
    [RelayCommand]
    private void RecordRouteMiles()
    {
        if (!CanRecordRouteMiles || _route is not { Legs.Count: > 0 } route) return;
        if (RouteDay is not { } day)
        {
            RouteMessage = "Choose the day of the visits.";
            return;
        }

        RouteTravelResult? result = null;
        RouteMessage = Attempt(() => result = RouteTravel.Record(route, day.Date), "Could not record the miles.");
        if (result is { } r)
            RouteMessage = $"Approximate miles added to {r.Recorded.Plural("visit")} on {day.ToIsoDay()}"
                           + (r.Skipped > 0 ? $"; {r.Skipped} already had travel recorded and kept it." : ".");
    }
}
