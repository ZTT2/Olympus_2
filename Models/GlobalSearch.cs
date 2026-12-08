using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>One match from the global search: what it is, a line to show, and where it lives.</summary>
/// <param name="Id">The site, unit or test session id (by <paramref name="Kind"/>).</param>
public sealed record SearchHit(string Kind, string Title, string Subtitle, int Id, int? SiteId = null, int? UnitId = null)
{
    public const string Site = "Site";
    public const string Unit = "Unit";
    public const string Test = "Test";

    /// <summary>A document whose text matches (<see cref="Olympus_2.Services.DocumentIndex"/>): <see cref="FilePath"/> is opened.</summary>
    public const string Document = "Document";

    /// <summary>The caption above the first document in the results.</summary>
    public const string DocumentsCaption = "Documents";

    /// <summary>A search action (<see cref="SearchActions"/>): <see cref="Action"/> says what it does.</summary>
    public const string ActionKind = "Action";

    /// <summary>What a search action does (null for a site, unit or test).</summary>
    public SearchAction? Action { get; init; }

    /// <summary>The group caption shown above this row ("Documents" or "Actions" on the first of its group), or null.</summary>
    public string? GroupHeader { get; init; }

    /// <summary>A document's file (null for anything else).</summary>
    public string? FilePath { get; init; }

    /// <summary>A document's text around the match (null for anything else).</summary>
    public string? Snippet { get; init; }

    public string Icon => Kind switch { Site => "Hospital", Unit => "Monitor", ActionKind => "Play", Document => "FileText", _ => "ClipboardList" };
}

/// <summary>
/// What the search box searches: sites, units and tests the signed-in account may see, read once when the box is
/// used so each keystroke filters in memory instead of querying the database.
/// </summary>
public sealed class SearchIndex
{
    internal readonly List<(SearchHit Hit, string[] Fields)> Entries = new();
    public int Count => Entries.Count;
}

/// <summary>
/// Finds sites, units and tests from one box (Ctrl+K). Clients only see matches at their own sites, using the
/// same rule as the rest of the app. Matching is case-insensitive; every word typed must appear in one of a hit's
/// fields. Sites come first, then units, then tests (newest first).
/// </summary>
public static class GlobalSearch
{
    public const int DefaultLimit = 50;

    /// <summary>Reads everything the signed-in account may search.</summary>
    public static SearchIndex BuildIndex()
    {
        var index = new SearchIndex();
        var visible = ClientAccess.VisibleSiteIds(GlobalConfig.currentUser);
        bool InSite(int? siteId) => visible is null || (siteId is { } id && visible.Contains(id));

        var sites = EquipmentManager.GetSites().Where(s => InSite(s.SiteID)).ToList();
        var siteNames = sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
        foreach (var site in sites)
            index.Entries.Add((new SearchHit(SearchHit.Site, site.Name ?? "(unnamed site)",
                    string.Join(", ", new[] { site.FacilityName, site.City, site.State }.Where(x => !string.IsNullOrWhiteSpace(x))),
                    site.SiteID ?? 0, site.SiteID),
                new[] { site.Name, site.Shortcode, site.FacilityName, site.City, site.State }.Select(Norm).ToArray()));

        var units = EquipmentManager.GetUnits().Where(u => InSite(u.SiteID)).ToList();
        var unitsById = new Dictionary<int, Units>();
        foreach (var unit in units)
        {
            if (unit.id is { } id) unitsById[id] = unit;
            var siteName = unit.SiteID is { } s && siteNames.TryGetValue(s, out var n) ? n : null;
            index.Entries.Add((new SearchHit(SearchHit.Unit, $"{Units.MakeModelLabel(unit)} · {unit.Modality}",
                    string.Join(" · ", new[] { siteName, Prefixed("S/N ", unit.SerialNumber), Prefixed("Room ", unit.Room) }
                        .Where(x => !string.IsNullOrWhiteSpace(x))),
                    unit.id ?? 0, unit.SiteID, unit.id),
                new[] { unit.SerialNumber, unit.Make, unit.Model, unit.Room, unit.LocalID, unit.Modality, unit.Department, siteName }
                    .Select(Norm).ToArray()));
        }

        if (unitsById.Count > 0)
        {
            // One query for every session (not one per unit).
            var sessions = Db.Query("""
                                    SELECT ID, UnitID, TestDate, TestType, Physicist, Status, ProtocolName, OverallResult
                                    FROM TestSessions ORDER BY TestDate DESC, ID DESC
                                    """,
                r => (Id: r.Int(0) ?? 0, UnitId: r.Int(1) ?? 0, Date: r.Date(2), Type: r.Str(3), Physicist: r.Str(4),
                    Status: r.Str(5), Protocol: r.Str(6), Result: r.Str(7)));
            var canSeeDrafts = ClientAccess.CanEdit(GlobalConfig.currentUser) || GlobalConfig.currentUser is null;
            foreach (var s in sessions)
            {
                if (!unitsById.TryGetValue(s.UnitId, out var unit)) continue;
                if (!canSeeDrafts && s.Status != TestSession.Complete) continue;
                var date = s.Date?.ToIsoDay() ?? "";
                index.Entries.Add((new SearchHit(SearchHit.Test, $"{s.Type} · {date}",
                        $"{Units.MakeModelLabel(unit)} · S/N {unit.SerialNumber} · {s.Status}{(s.Result is null ? "" : " · " + s.Result)}",
                        s.Id, unit.SiteID, unit.id),
                    new[] { s.Type, date, s.Physicist, s.Status, s.Protocol, s.Result, unit.SerialNumber, unit.Make, unit.Model }
                        .Select(Norm).ToArray()));
            }
        }

        return index;
    }

    /// <summary>Hits for the query from a prepared index.</summary>
    public static List<SearchHit> Find(SearchIndex index, string? query, int limit = DefaultLimit)
    {
        var words = Words(query);
        if (words.Length == 0) return new List<SearchHit>();
        return index.Entries
            .Where(e => words.All(w => e.Fields.Any(f => f.Contains(w, StringComparison.Ordinal))))
            .Select(e => e.Hit)
            .Take(Math.Max(1, limit))
            .ToList();
    }

    /// <summary>Reads the index and searches it (for one-off searches and tests).</summary>
    public static List<SearchHit> Find(string? query, int limit = DefaultLimit) => Find(BuildIndex(), query, limit);

    /// <summary>The query's words, lower case.</summary>
    internal static string[] Words(string? query) =>
        (query ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(w => w.ToLowerInvariant()).ToArray();

    private static string Norm(string? s) => (s ?? string.Empty).ToLowerInvariant();
    private static string? Prefixed(string prefix, string? s) => string.IsNullOrWhiteSpace(s) ? null : prefix + s;
}
