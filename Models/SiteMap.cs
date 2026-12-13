using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>The colour of a Site Map pin: the theme's error, warning or success colour, or muted when nothing is scheduled.</summary>
public enum PinTone
{
    /// <summary>No unit in use with a test interval (or no units).</summary>
    Muted,
    Success,
    Warning,
    Error
}

/// <summary>A site on the Site Map (glossary: Site Map): where it is, its worst unit state and what its tooltip says.</summary>
public sealed record SiteMapPin(int SiteId, string Name, double Latitude, double Longitude, PinTone Tone, string Tooltip,
    IReadOnlyList<string> Physicists, bool NeedsVisitSoon)
{
    /// <summary>Units in use overdue or due within 30 days (SWS.17: shown with the site when planning a route).</summary>
    public int DueCount { get; init; }
}

/// <summary>A site without coordinates, listed under the map with "Add location".</summary>
public sealed record SiteWithoutLocation(Sites Site, string Name, string AddressText, IReadOnlyList<string> Physicists, bool NeedsVisitSoon);

/// <summary>
/// Builds the Site Map from stored records: a pin per site with coordinates, coloured by the worst work state of its units
/// in use (<see cref="ToneOf(WorkState)"/>), and the sites without coordinates. Filters by primary physicist and "Due
/// within 30 days". Pure.
/// </summary>
public static class SiteMap
{
    /// <summary>The physicist filter's first choice: every site.</summary>
    public const string AllPhysicists = "All physicists";

    /// <summary>
    /// The pin colour of one unit's work state: overdue, awaiting retest or awaiting service is an error; due soon or work
    /// under way (scheduled, being tested, report being finalized) a warning; done or report sent a success.
    /// </summary>
    public static PinTone ToneOf(WorkState state) => state switch
    {
        WorkState.Overdue or WorkState.AwaitingRetest or WorkState.AwaitingService => PinTone.Error,
        WorkState.DueSoon or WorkState.Scheduled or WorkState.BeingTested or WorkState.ReportBeingFinalized => PinTone.Warning,
        WorkState.Done or WorkState.ReportSent => PinTone.Success,
        _ => PinTone.Muted
    };

    /// <summary>The worst tone of a site's units (muted when it has none in use).</summary>
    public static PinTone ToneOf(IEnumerable<WorkState> states) =>
        states.Select(ToneOf).DefaultIfEmpty(PinTone.Muted).Max();

    /// <summary>
    /// The pins and the sites without a location. <paramref name="schedule"/> is the due schedule of the units in use and
    /// <paramref name="work"/> their work states by unit id; a site's physicists are its units' and its own Primary physicist.
    /// </summary>
    public static (List<SiteMapPin> Pins, List<SiteWithoutLocation> Missing) Build(IEnumerable<Sites> sites,
        IReadOnlyList<DueItem> schedule, IReadOnlyDictionary<int, WorkState> work)
    {
        var bySite = schedule.Where(d => d.Unit.SiteID is not null).ToLookup(d => d.Unit.SiteID!.Value);
        var pins = new List<SiteMapPin>();
        var missing = new List<SiteWithoutLocation>();
        foreach (var site in sites.Where(s => s.SiteID is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var items = bySite[site.SiteID!.Value].ToList();
            var physicists = items.Select(d => d.Unit.Owner).Append(site.Owner)
                .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim())
                .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
            var soon = items.Any(d => d.NeedsAttention);
            var name = site.Name ?? "(unnamed site)";
            if (site is { Latitude: { } lat, Longitude: { } lon })
            {
                var states = items.Select(d => d.Unit.id is { } id && work.TryGetValue(id, out var s) ? s : UnitWork.Of(d.State, default, false)).ToList();
                pins.Add(new SiteMapPin(site.SiteID.Value, name, lat, lon, ToneOf(states), Tooltip(site, states, physicists), physicists, soon)
                    { DueCount = items.Count(d => d.NeedsAttention) });
            }
            else
            {
                missing.Add(new SiteWithoutLocation(site, name, SiteLocation.Address(site), physicists, soon));
            }
        }
        return (pins, missing);
    }

    /// <summary>The pin's tooltip: the site, its city, how many units are in each state (worst first) and its physicists.</summary>
    public static string Tooltip(Sites site, IReadOnlyCollection<WorkState> states, IReadOnlyCollection<string> physicists)
    {
        var lines = new List<string> { site.Name ?? "(unnamed site)" };
        var place = string.Join(", ", new[] { site.City, site.State }.Where(p => !string.IsNullOrWhiteSpace(p)));
        if (place.Length > 0) lines.Add(place);
        lines.Add(states.Count == 0
            ? "No units in use"
            : string.Join(" · ", states.GroupBy(s => s).OrderByDescending(g => ToneOf(g.Key))
                .ThenBy(g => UnitWork.Order.ToList().IndexOf(g.Key))
                .Select(g => $"{g.Count()} {UnitWork.Text(g.Key).ToLowerInvariant()}")));
        if (physicists.Count > 0) lines.Add("Physicist: " + string.Join(", ", physicists));
        lines.Add("Click to open in Site Workspace");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The physicist filter's choices: <see cref="AllPhysicists"/>, then every name the sites carry.</summary>
    public static List<string> PhysicistChoices(IEnumerable<SiteMapPin> pins, IEnumerable<SiteWithoutLocation> missing) =>
        new[] { AllPhysicists }.Concat(pins.SelectMany(p => p.Physicists).Concat(missing.SelectMany(m => m.Physicists))
            .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)).ToList();

    /// <summary>True when a site passes the filters: the physicist (or all) and, when asked, a unit due within 30 days or overdue.</summary>
    public static bool Passes(IReadOnlyList<string> physicists, bool needsVisitSoon, string? physicist, bool dueWithin30Days) =>
        (!dueWithin30Days || needsVisitSoon)
        && (string.IsNullOrEmpty(physicist) || physicist == AllPhysicists
            || physicists.Contains(physicist, StringComparer.CurrentCultureIgnoreCase));
}
