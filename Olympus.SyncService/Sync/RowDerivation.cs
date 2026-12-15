using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The columns the service derives from a payload on push (§10.1), so that pulls, scopes, delete groups and duplicate checks
/// are plain queries: site, parent, owner, visibility, natural key and the files the record names.
/// </summary>
public static class RowDerivation
{
    /// <summary>
    /// The site a record belongs to, from the catalogue's site path (<c>UnitID&gt;Units.SiteID</c>: the linked unit's site;
    /// <c>SiteID</c>: the linked site; <c>ID</c>: the site itself). Alternatives are separated by <c>|</c>; the first that
    /// resolves wins. Null for a global table or when nothing resolves.
    /// </summary>
    public static string? SiteUid(IRowWriter w, TableDef table, string uid, JsonObject row) => SiteUid(link => w.Find(link)?.SiteUid, table, uid, row);

    /// <param name="siteOf">The site a linked record stands under now: a site merged into another one stands under that one (Q72).</param>
    internal static string? SiteUid(Func<string, string?> siteOf, TableDef table, string uid, JsonObject row)
    {
        if (table.SitePath is null) return null;
        if (MergedRecords.Covers(table.Name) && MergedRecords.TargetOf(row) is { } kept && kept != uid && siteOf(kept) is { } keptSite) return keptSite;
        foreach (var alternative in table.SitePath.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var first = alternative.Split('.')[0];
            if (first == "ID") return uid;
            var arrow = first.IndexOf('>');
            var link = SyncPayload.LinkUid(row, arrow < 0 ? first : first[..arrow]);
            if (link is null) continue;
            if (siteOf(link) is { } site) return site;
            if (arrow < 0) return link;
        }
        return null;
    }

    public static string? ParentUid(TableDef table, JsonObject row) =>
        table.ParentLink is { } link ? SyncPayload.LinkUid(row, link.Name) : null;

    public static string? VisibleVia(TableDef table, JsonObject row) =>
        table.ClientFilter?.LinkTerms is [var (column, _), ..] ? SyncPayload.LinkUid(row, column) : null;

    /// <summary>
    /// The natural key (§8.5) as compared: values without case or surrounding spaces, a link column as the Uid it names (so a key
    /// with <c>SiteID</c> matches within one site only); null when every part is empty.
    /// </summary>
    public static string? NaturalKey(TableDef table, JsonObject row)
    {
        if (table.NaturalKey is not { Count: > 0 } key) return null;
        if (MergedRecords.Covers(table.Name) && MergedRecords.TargetOf(row) is not null) return null;   // a merged duplicate gives up its name (Q72)
        var parts = key.Select(column => row[column] switch
        {
            JsonValue v => v.ToString().Trim().ToLowerInvariant(),
            JsonObject => SyncPayload.LinkUid(row, column)?.ToLowerInvariant() ?? "",
            _ => ""
        }).ToArray();
        return parts.All(p => p.Length == 0) ? null : string.Join('\u001f', parts);
    }

    /// <summary>True when a client account may see the record (the catalogue's client row filter, §10.2).</summary>
    public static bool ClientVisible(IRowWriter w, TableDef table, JsonObject row) =>
        table.ClientFilter is { } filter && filter.Matches(row, (_, linked) => w.Find(linked) is { Deleted: false, ClientVisible: true });

    /// <summary>The SHA-256 of every file reference (<c>{"file": {"sha256": …}}</c>) anywhere in the payload, children included.</summary>
    public static IReadOnlyCollection<string> FileHashes(JsonNode? node)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        Collect(node, found);
        return found;
    }

    private static void Collect(JsonNode? node, HashSet<string> found)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["file"] is JsonObject file && file["sha256"] is JsonValue v && v.TryGetValue<string>(out var hash)) found.Add(hash);
                foreach (var (_, child) in obj) Collect(child, found);
                break;
            case JsonArray array:
                foreach (var child in array) Collect(child, found);
                break;
        }
    }
}
