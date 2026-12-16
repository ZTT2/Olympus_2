using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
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
    /// For a change made on an older version than the stored one: the stored merge and the stored archive stay when the change has none,
    /// and when it has one that the service held before and that is undone since. A merge or archive the service never held is a new one,
    /// and the stored one goes when <paramref name="ended"/> says that a person undid it. Returns the column lists of those that go.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> KeepStates(IRowWriter w, string uid, JsonObject row, JsonObject stored, IReadOnlyList<EndedState>? ended)
    {
        var undone = new List<IReadOnlyList<string>>();
        foreach (var (when, columns) in RecordStates.All)
        {
            if (Text(row[when]) is { } at)
            {
                if (row[columns[0]] is not null && at != Text(stored[when]) && !w.HadValue(uid, when, at)) continue;
            }
            else if (Text(stored[when]) is { } held && ended?.Any(e => e.Column == when && e.Value == held) == true)
            {
                foreach (var column in columns.Where(row.ContainsKey)) row[column] = null;
                undone.Add(columns);
                continue;
            }

            RecordStates.Copy(columns, stored, row);
        }

        return undone;
    }

    private static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;

    /// <summary>
    /// True when the change sets, changes or undoes the merge of a site while a client account (or a trainee's) is assigned to one of the
    /// sites: it changes what that account sees, so only an administrator does it (D361).
    /// </summary>
    public static bool IsForAdministrators(IRowWriter w, TableDef table, string uid, JsonObject row, JsonObject? stored)
    {
        if (table.Name != "Sites") return false;
        var (before, after) = (stored is null ? null : TargetOf(stored), TargetOf(row));
        if (before == after) return false;
        var sites = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(new[] { uid, before, after }.OfType<string>());
        while (queue.TryDequeue(out var at))   // with the sites merged into them, and those they are merged into
        {
            if (!sites.Add(at)) continue;
            if (w.Find(at) is { } site && TargetOf(RowOf(site)) is { } next) queue.Enqueue(next);
            foreach (var merged in w.LiveReferrers(at, LinksTo("Sites"))) queue.Enqueue(merged.Uid);
        }

        // Badge doses (Q45): a merge puts the doses of one site under the site that stays, so a physicist with the right on that one would read the others'.
        if (w.LiveNaming(ComplianceWrites.Badges, null, "SiteID", sites).Count > 0 || w.LiveNaming(ComplianceWrites.Readers, null, "SiteID", sites).Count > 0) return true;

        return w.LiveNaming("Users", "ClientSites", "SiteID", sites).Any(u => w.Find(u) is { } user && !AccessLevel.IsStaff(AccessLevel.FromPayload(RowOf(user)["AccessLevel"]) ?? AccessLevel.Client));
    }

    /// <summary>
    /// Why the pushed merge can't be taken: the target is another kind of record, the record itself, one that was merged into this one, or a
    /// unit at another site (<see cref="ChangeReason.Invalid"/>), or it is not here and not in this push (<see cref="ChangeReason.MissingParent"/>).
    /// Null when it can. <paramref name="inThisPush"/> gives the row this push has for a record of the same table. The site is judged
    /// when the merge is made: a kept unit that moves later takes the records of both with it.
    /// </summary>
    public static string? Problem(IRowWriter w, TableDef table, string uid, JsonObject row, JsonObject? stored, Func<string, JsonObject?> inThisPush)
    {
        if (!Covers(table.Name) || TargetOf(row) is not { } target) return null;
        if (target == uid) return ChangeReason.Invalid;
        var (kept, pushed) = (w.Find(target), inThisPush(target));
        if (kept is null && pushed is null) return ChangeReason.MissingParent;
        if (kept is not null && kept.Table != table.Name) return ChangeReason.Invalid;
        if (table.Name == "Units" && (stored is null ? null : TargetOf(stored)) != target
            && SiteNamed(w, row) is { } mine && SiteNamed(w, pushed) is var moved && (moved ?? (kept is null ? null : SiteNamed(w, RowOf(kept)))) is { } theirs && mine != theirs)
            return ChangeReason.Invalid;   // the clients of one site would see the tests of the other (D361)
        if (kept is null) return null;
        var seen = new HashSet<string>(StringComparer.Ordinal) { uid };
        for (var at = kept; at is not null && TargetOf(RowOf(at)) is { } next; at = w.Find(next))
            if (!seen.Add(next)) return ChangeReason.Invalid;   // it would be merged into itself through the other one
        return null;
    }

    private static string? SiteNamed(IRowWriter w, JsonObject? unit) => unit is not null && SyncPayload.LinkUid(unit, "SiteID") is { } site ? SiteOf(w.Find, site) : null;

    /// <summary>
    /// After a site or unit was written: gives the records under it, and under those merged into it, the site they belong to now.
    /// True when a site changed for any of them, so client accounts pull their scope again.
    /// </summary>
    public static bool Follow(IRowWriter w, StoredRow written, StoredRow? before)
    {
        if (!Covers(written.Table)) return false;
        var moved = (before?.SiteUid ?? SiteWithoutMerge(written)) != written.SiteUid;
        if (moved)
        {
            if (written.Table == "Sites") MoveSite(w, before?.SiteUid ?? written.Uid, written.Uid);
            else w.MoveDescendants(written.Uid, written.SiteUid);   // a unit moved to another site takes its records with it (§6.5)
        }

        // Records merged into this one follow it. Looked up only when this one moved or is new: its duplicate may have come before it, in
        // this push or an earlier one.
        if (!moved && before is not null) return false;
        foreach (var merged in w.LiveReferrers(written.Uid, LinksTo(written.Table)))
        {
            if (merged.SiteUid == written.SiteUid) continue;
            var now = merged with { SiteUid = written.SiteUid };
            w.Put(now, null);
            Follow(w, now, merged);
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
