using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>A site, unit or test the account opened (the Recent group, the site switcher) or pinned (SHL-01, SHL-04).</summary>
public sealed class ShellPlace
{
    /// <summary><see cref="SearchHit.Site"/>, <see cref="SearchHit.Unit"/> or <see cref="SearchHit.Test"/>.</summary>
    public string Kind { get; set; } = SearchHit.Site;

    /// <summary>The site, unit or test session id (by <see cref="Kind"/>).</summary>
    public int Id { get; set; }

    public int SiteId { get; set; }

    public int? UnitId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Subtitle { get; set; } = string.Empty;

    /// <summary>When it was last opened (local time).</summary>
    public DateTime At { get; set; }

    public bool IsSameAs(ShellPlace other) => Kind == other.Kind && Id == other.Id;

    /// <summary>The place as a search result, opened the way a search result is.</summary>
    public SearchHit ToHit() => new(Kind, Title, Subtitle, Id, SiteId, UnitId);

    /// <summary>A site, unit or test search result as a place; null for anything else (documents, actions).</summary>
    public static ShellPlace? From(SearchHit hit, DateTime at) =>
        hit is { Action: null, SiteId: { } siteId } && hit.Kind is SearchHit.Site or SearchHit.Unit or SearchHit.Test
            ? new ShellPlace { Kind = hit.Kind, Id = hit.Id, SiteId = siteId, UnitId = hit.UnitId, Title = hit.Title, Subtitle = hit.Subtitle, At = at }
            : null;
}

/// <summary>One account's places on this computer: the recently opened ones (newest first) and the pinned ones (in pin order).</summary>
public sealed class ShellPlacesState
{
    public List<ShellPlace> Recent { get; set; } = new();

    public List<ShellPlace> Pinned { get; set; } = new();

    /// <summary>How many recently opened places are kept.</summary>
    public const int RecentKept = 20;

    /// <summary><paramref name="place"/> first, any earlier entry of it dropped, at most <see cref="RecentKept"/>.</summary>
    public void Remember(ShellPlace place)
    {
        Recent = new[] { place }.Concat(Recent.Where(p => !p.IsSameAs(place))).Take(RecentKept).ToList();
        // A pinned place keeps its pin but shows its newest name.
        foreach (var pin in Pinned.Where(p => p.IsSameAs(place)))
        {
            pin.Title = place.Title;
            pin.Subtitle = place.Subtitle;
        }
    }

    public bool IsPinned(ShellPlace place) => Pinned.Any(p => p.IsSameAs(place));

    /// <summary>Pins a place at the end, or takes its pin away; true when it is pinned afterwards.</summary>
    public bool TogglePin(ShellPlace place)
    {
        if (IsPinned(place))
        {
            Pinned.RemoveAll(p => p.IsSameAs(place));
            return false;
        }
        Pinned.Add(place);
        return true;
    }
}

/// <summary>
/// Keeps each account's <see cref="ShellPlacesState"/> in <c>shell-places.json</c> in the data folder (local to this computer,
/// never synced; <see cref="AccountStateStore{T}"/>). Settings (SET-08) manages the same pins.
/// </summary>
public sealed class ShellPlacesStore(Func<string> path) : AccountStateStore<ShellPlacesState>(path, FileName)
{
    public const string FileName = "shell-places.json";

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static ShellPlacesStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
