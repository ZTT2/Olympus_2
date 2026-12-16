using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>
/// One account's record tabs on this computer (Q32): the sites, units and tests it keeps along the top of the window, left to right.
/// A tab is a place, not a page: the Site Workspace stays the one live page, so twelve tabs cost no more memory than one.
/// </summary>
public sealed class RecordTabsState
{
    /// <summary>The most tabs; one more takes the place of the tab that was not used for the longest time.</summary>
    public const int Limit = 12;

    public List<ShellPlace> Tabs { get; set; } = new();

    /// <summary>Adds <paramref name="place"/> at the end, or gives its tab the newest name. <see cref="ShellPlace.At"/> is when it was last shown.</summary>
    public void Keep(ShellPlace place)
    {
        if (Tabs.FirstOrDefault(t => t.IsSameAs(place)) is { } here)
        {
            (here.SiteId, here.UnitId, here.Title, here.Subtitle, here.At) = (place.SiteId, place.UnitId, place.Title, place.Subtitle, place.At);
            return;
        }
        if (Tabs.Count >= Limit && Tabs.MinBy(t => t.At) is { } oldest) Tabs.Remove(oldest);
        Tabs.Add(place);
    }
}

/// <summary>
/// Keeps each account's <see cref="RecordTabsState"/> in <c>record-tabs.json</c> in the data folder (local to this computer, never
/// synced; <see cref="AccountStateStore{T}"/>).
/// </summary>
public sealed class RecordTabsStore(Func<string> path) : AccountStateStore<RecordTabsState>(path, FileName)
{
    public const string FileName = "record-tabs.json";

    public static RecordTabsStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}

/// <summary>Which kept places still exist and may be shown to an account, with their names as they are now.</summary>
public static class RecordTabCheck
{
    /// <summary>
    /// The places that are still there for <paramref name="user"/>, in their order. A deleted or merged record, and one at a site the
    /// account may not see, is left out without a message. Reads the database; a read that fails throws (then nothing is known).
    /// </summary>
    public static List<ShellPlace> StillThere(IEnumerable<ShellPlace> places, User? user)
    {
        if (user is not { CanUsePhysicistApplications: true }) return [];
        var visible = ClientAccess.VisibleSiteIds(user);
        return places.Select(Current).OfType<ShellPlace>().Where(p => visible is null || visible.Contains(p.SiteId)).ToList();
    }

    private static ShellPlace? Current(ShellPlace place)
    {
        switch (place.Kind)
        {
            case SearchHit.Site:
                return EquipmentManager.GetSite(place.Id) is { } site ? Place(SearchHit.Site, place.Id, place.Id, null, site.Name ?? "Site", "", place.At) : null;
            case SearchHit.Unit:
                return Unit(place.Id) is { } unit
                    ? Place(SearchHit.Unit, place.Id, unit.SiteId, place.Id, Units.MakeModelLabel(unit.Unit), unit.SiteName, place.At)
                    : null;
            case SearchHit.Test:
                return TestManager.GetSession(place.Id) is { } test && Unit(test.UnitId) is { } of
                    ? OfTest(place.Id, test.TestDate, test.TestType, of.Unit, of.SiteId, of.SiteName, place.At)
                    : null;
            default:
                return null;
        }
    }

    private static (Units Unit, int SiteId, string SiteName)? Unit(int unitId) =>
        EquipmentManager.GetUnit(unitId) is { SiteID: { } siteId } unit && EquipmentManager.GetSite(siteId) is { } site ? (unit, siteId, site.Name ?? "Site") : null;

    /// <summary>The place of a test: "Revolution EVO · 2026-12-15", with its type and site below.</summary>
    public static ShellPlace OfTest(int sessionId, DateTime? date, string? type, Units unit, int siteId, string siteName, DateTime at) =>
        Place(SearchHit.Test, sessionId, siteId, unit.id, date is { } day ? $"{Units.MakeModelLabel(unit)} · {day:yyyy-MM-dd}" : Units.MakeModelLabel(unit),
            $"{type} · {siteName}", at);

    private static ShellPlace Place(string kind, int id, int siteId, int? unitId, string title, string subtitle, DateTime at) =>
        new() { Kind = kind, Id = id, SiteId = siteId, UnitId = unitId, Title = title, Subtitle = subtitle, At = at };
}
