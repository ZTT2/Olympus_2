using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Merged duplicates on the sync service (Q72): a site or unit with <c>MergedIntoID</c> keeps its row and every record that names
/// it, unchanged. Only the derived <c>SiteUid</c> follows the merge, so scopes, the client pages and the client write check see the
/// records of both under the kept record's site.
/// </summary>
internal static class MergedRecords
{
    public const string Column = "MergedIntoID";

    public static bool Covers(string table) => table is "Sites" or "Units";

    public static string? TargetOf(JsonObject row) => SyncPayload.LinkUid(row, Column);

    /// <summary>The links of records merged into one of <paramref name="table"/>; none for a table whose records are never merged.</summary>
    public static IReadOnlyList<RequiredLink> LinksTo(string table) => Covers(table) ? [new RequiredLink(table, null, Column)] : [];

    /// <summary>The record <paramref name="uid"/> was merged into, through every merge; itself when it was not merged or is not here.</summary>
    public static string Resolve(Func<string, StoredRow?> find, string uid)
    {
        var at = uid;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (seen.Add(at) && find(at) is { } row && Covers(row.Table) && TargetOf(RowOf(row)) is { } next && find(next) is not null) at = next;
        return at;
    }

    /// <summary>The site whose records a link to <paramref name="siteUid"/> stands under.</summary>
    public static string SiteOf(Func<string, StoredRow?> find, string siteUid) => find(siteUid)?.SiteUid ?? siteUid;

    /// <summary>
    /// Why the pushed merge can't be taken: the target is another kind of record, the record itself, or one that was merged into this
    /// one (<see cref="ChangeReason.Invalid"/>), or it is not here and not in this push (<see cref="ChangeReason.MissingParent"/>). Null when it can.
    /// </summary>
    public static string? Problem(IRowWriter w, TableDef table, string uid, JsonObject row, Func<string, bool> inThisPush)
    {
        if (!Covers(table.Name) || TargetOf(row) is not { } target) return null;
        if (target == uid) return ChangeReason.Invalid;
        if (w.Find(target) is not { } kept) return inThisPush(target) ? null : ChangeReason.MissingParent;
        if (kept.Table != table.Name) return ChangeReason.Invalid;
        var seen = new HashSet<string>(StringComparer.Ordinal) { uid };
        for (var at = kept; at is not null && TargetOf(RowOf(at)) is { } next; at = w.Find(next))
            if (!seen.Add(next)) return ChangeReason.Invalid;   // it would be merged into itself through the other one
        return null;
    }

    /// <summary>
    /// After a site or unit was written: gives the records under it, and under those merged into it, the site they belong to now.
    /// True when a site changed for any of them, so client accounts pull their scope again.
    /// </summary>
    public static bool Follow(IRowWriter w, StoredRow written, StoredRow? before, Func<string, bool> mergedInThisPush)
    {
        if (!Covers(written.Table)) return false;
        var moved = (before?.SiteUid ?? SiteWithoutMerge(written)) != written.SiteUid;
        if (moved)
        {
            if (written.Table == "Sites") MoveSite(w, before?.SiteUid ?? written.Uid, written.Uid);
            else w.MoveDescendants(written.Uid, written.SiteUid);   // a unit moved to another site takes its records with it (§6.5)
        }

        // Records merged into this one follow it. Looked up only when this one moved or such a merge came in the same push, before it.
        if (!moved && !(before is null && mergedInThisPush(written.Uid))) return false;
        foreach (var merged in w.LiveReferrers(written.Uid, LinksTo(written.Table)))
        {
            if (merged.SiteUid == written.SiteUid) continue;
            var now = merged with { SiteUid = written.SiteUid };
            w.Put(now, null);
            Follow(w, now, merged, mergedInThisPush);
            moved = true;
        }

        return moved;
    }

    private static string? SiteWithoutMerge(StoredRow row) => row.Table == "Sites" ? row.Uid : row.SiteUid;

    /// <summary>
    /// The rows that stood under <paramref name="oldSite"/> where the site <paramref name="siteUid"/> stood are derived again from their own
    /// links: a merge gathers them under the kept site, an undo gives each one back. The site rows themselves are judged by their own merge.
    /// </summary>
    private static void MoveSite(IRowWriter w, string oldSite, string siteUid)
    {
        var sites = new Dictionary<string, string?>(StringComparer.Ordinal);
        string? Derived(string uid, int depth)
        {
            if (sites.TryGetValue(uid, out var known)) return known;
            if (depth > 16 || w.Find(uid) is not { } row || SyncSchema.Find(row.Table) is not { } table) return null;
            return sites[uid] = RowDerivation.SiteUid(link => Derived(link, depth + 1), table, uid, RowOf(row));
        }

        foreach (var uid in w.UidsOfSite(oldSite))
        {
            if (uid == siteUid || w.FindHead(uid) is { Table: "Sites" }) continue;
            if (Derived(uid, 0) is { } site && site != oldSite) w.SetSite(uid, site);
        }
    }

    /// <summary>Where <paramref name="uid"/> leads by a list of merges (duplicate, kept) read in one go.</summary>
    public static string Follow(IReadOnlyDictionary<string, string> merged, string uid)
    {
        var at = uid;
        for (var i = 0; i < 64 && merged.TryGetValue(at, out var next); i++) at = next;
        return at;
    }

    internal static JsonObject RowOf(StoredRow row) => SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject());
}
