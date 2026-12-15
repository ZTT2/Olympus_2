using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Nested site groups on the sync service (table HealthSystems, <c>ParentID</c>; <c>Sites.HealthSystemID</c>). Two computers can each make
/// half of a loop offline, so the service judges the tree as it holds it: it refuses a loop, a parent that is not here or is deleted, and
/// more than <see cref="SiteGroupLimits.MaxLevels"/> levels. An app sends a whole row, so the place of a group or site in an edit made on
/// an older version is compared with that version: only a real move counts.
/// </summary>
internal static class SiteGroupNesting
{
    public const string Groups = "HealthSystems";
    public const string Parent = "ParentID";
    public const string GroupOfSite = "HealthSystemID";

    private static readonly RequiredLink[] ChildGroups = [new(Groups, null, Parent)];
    private static readonly RequiredLink[] Members = [new(Groups, null, Parent), new("Sites", null, GroupOfSite)];

    private static string? PlaceColumn(string table) => table switch { Groups => Parent, "Sites" => GroupOfSite, _ => null };

    private static string? ParentOf(StoredRow group) => SyncPayload.LinkUid(MergedRecords.RowOf(group), Parent);

    /// <summary>
    /// For a change made on version <paramref name="baseSeq"/> while the service holds a newer one: a place the change did not move stays the
    /// stored one, so a rename made offline never undoes a move. A place moved in the change counts. When the older version is not known any
    /// more, the stored place stays. True when the row was changed here.
    /// </summary>
    public static bool KeepPlace(IRowWriter w, string table, string uid, JsonObject row, JsonObject stored, long? baseSeq)
    {
        if (PlaceColumn(table) is not { } column) return false;
        var (pushed, held) = (SyncPayload.LinkUid(row, column), SyncPayload.LinkUid(stored, column));
        if (pushed == held) return false;
        if (baseSeq is { } seq && w.PayloadAt(uid, seq) is { } before && SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(before)!.AsObject()), column) != pushed) return false;
        row[column] = stored[column]?.DeepClone();
        return true;
    }

    /// <summary>A site saved in a group that is deleted goes to the nearest group above it that is still here, or to none. True when the row was changed.</summary>
    public static bool LeaveDeletedGroup(IRowWriter w, string table, JsonObject row)
    {
        if (table != "Sites" || SyncPayload.LinkUid(row, GroupOfSite) is not { } group || w.Find(group) is not { Deleted: true }) return false;
        row[GroupOfSite] = LinkTo(LiveAbove(w, group));
        return true;
    }

    /// <summary>
    /// Why the group can't stand where the change puts it: <see cref="ChangeReason.MissingParent"/> (the parent is not here yet, or the move is
    /// only a problem until another change of this push is taken: it is sent again), <see cref="ChangeReason.ParentDeleted"/>, or
    /// <see cref="ChangeReason.Invalid"/> for a loop or too many levels. Null when it can.
    /// </summary>
    /// <param name="inThisPush">The row this push has for a group.</param>
    public static string? Problem(IRowWriter w, string table, string uid, JsonObject row, Func<string, JsonObject?> inThisPush)
    {
        if (table != Groups || SyncPayload.LinkUid(row, Parent) is not { } parent) return null;
        if (parent == uid) return ChangeReason.Invalid;
        if (w.Find(parent) is not { } above) return ChangeReason.MissingParent;
        if (above.Table != Groups) return ChangeReason.Invalid;
        if (above.Deleted) return ChangeReason.ParentDeleted;
        string? Held(string at) => w.Find(at) is { Deleted: false } group ? ParentOf(group) : null;
        if (Fits(w, uid, parent, Held)) return null;
        // Another group of this push may be on its way out: A goes from B to the top and B goes into A, and B is judged first.
        return Fits(w, uid, parent, at => inThisPush(at) is { } next && next.ContainsKey(Parent) ? SyncPayload.LinkUid(next, Parent) : Held(at)) ? ChangeReason.MissingParent : ChangeReason.Invalid;
    }

    /// <summary>No loop, and no more levels than allowed, with <paramref name="uid"/> in <paramref name="parent"/> and every other group where <paramref name="parentOf"/> says.</summary>
    private static bool Fits(IRowWriter w, string uid, string parent, Func<string, string?> parentOf)
    {
        var above = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var at = parent; at is not null; at = parentOf(at))
        {
            if (at == uid || !seen.Add(at)) return false;
            above++;
        }

        seen.Add(uid);
        var below = 0;
        for (List<string> level = [uid]; level.Count > 0 && above + below <= SiteGroupLimits.MaxLevels; below++)
            level = level.SelectMany(g => w.LiveReferrers(g, ChildGroups)).Where(c => parentOf(c.Uid) is { } p && level.Contains(p) && seen.Add(c.Uid)).Select(c => c.Uid).ToList();
        return above + below <= SiteGroupLimits.MaxLevels;
    }

    /// <summary>The live sites and groups directly in a group.</summary>
    public static IReadOnlyList<StoredRow> MembersOf(IRowWriter w, string group) => w.LiveReferrers(group, Members);

    /// <summary>A member's payload with the nearest live group above the deleted <paramref name="group"/> as its place.</summary>
    public static JsonObject MovedUp(IRowWriter w, StoredRow member, string group)
    {
        var payload = JsonNode.Parse(member.Payload)!.AsObject();
        var above = LiveAbove(w, group);
        SyncPayload.Row(payload)[PlaceColumn(member.Table)!] = LinkTo(above == member.Uid ? null : above);
        return payload;
    }

    private static string? LiveAbove(IRowWriter w, string group)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { group };
        var at = group;
        while (w.Find(at) is { } row && ParentOf(row) is { } next && seen.Add(next))
        {
            if (w.Find(next) is { Deleted: false, Table: Groups }) return next;
            at = next;
        }

        return null;
    }

    private static JsonObject? LinkTo(string? uid) => uid is null ? null : new JsonObject { ["uid"] = uid };
}
