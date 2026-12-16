using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Judges records against the area of one client account (Q77, <see cref="ClientAreas"/>): a pull, a push, a file, an email and the browser
/// client's endpoints all ask here. One filter lives for one request: it remembers what it judged, so a page of results of the same test reads the
/// test once. A record whose tie can't be worked out is outside the area.
/// </summary>
/// <param name="head">Reads a record's table and parent without its payload.</param>
/// <param name="find">Reads a whole record.</param>
public sealed class ClientAreaFilter(ClientArea area, string? userUid, Func<string, RowHead?> head, Func<string, StoredRow?> find)
{
    /// <summary>Deeper than any chain of the catalogue (receipt, message, conversation, request, follow-up, test, unit).</summary>
    private const int MaxDepth = 16;

    private readonly Dictionary<string, bool?> _known = new(StringComparer.Ordinal);

    /// <summary>The filter of an account, or null when it has no limit (staff and trainees never have one).</summary>
    public static ClientAreaFilter? For(Account account, IRowStore store) =>
        account.AccessLevel == AccessLevel.Client && account.UserUid is { } me ? Of(store.Find(me), me, store.FindHead, store.Find) : null;

    /// <inheritdoc cref="For(Account, IRowStore)"/>
    public static ClientAreaFilter? For(Account account, IRowWriter rows) =>
        account.AccessLevel == AccessLevel.Client && account.UserUid is { } me ? Of(rows.Find(me), me, rows.FindHead, rows.Find) : null;

    /// <summary>The filter of a <c>Users</c> record, or null when it has no limit.</summary>
    public static ClientAreaFilter? Of(StoredRow? user, string userUid, Func<string, RowHead?> head, Func<string, StoredRow?> find) =>
        user is not null && ClientArea.Of(SyncPayload.Row(Parse(user.Payload))) is { } area ? new ClientAreaFilter(area, userUid, head, find) : null;

    /// <summary>True when the stored record (live or deleted) is in the area, or its table is open to every account.</summary>
    public bool Allows(StoredRow row) => ClientAreas.Open.ContainsKey(row.Table) || Judge(row.Uid, row.Table, () => Parse(row.Payload), row.ParentUid, 0) == true;

    /// <summary>The same for a record as a push would write it (it is not stored yet, or stored with other values).</summary>
    public bool Allows(string table, JsonObject payload) =>
        ClientAreas.Open.ContainsKey(table) || (ClientAreas.TieOf(table) is { } tie && Shows(tie, payload, 0));

    /// <summary>
    /// The record without what names something outside the area: a link to another unit or test (<see cref="ClientAreas.TrimmedColumns"/>), and
    /// the site's overall test status, which counts every unit.
    /// </summary>
    public PulledChange Trimmed(PulledChange change)
    {
        if (change.Row is { } row)
            foreach (var column in ClientAreas.TrimmedColumns(change.Table))
                if (!column.IsLink || (SyncPayload.LinkUid(row, column.Name) is { } linked && InArea(linked, 0) != true)) row[column.Name] = null;
        return change;
    }

    /// <summary>True in the area, false outside, null when nothing ties the record to a unit or a modality (or it does not exist).</summary>
    private bool? InArea(string uid, int depth)
    {
        if (_known.TryGetValue(uid, out var known)) return known;
        if (depth > MaxDepth || head(uid) is not { } place) return null;
        return Judge(uid, place.Table, () => find(uid) is { } row ? Parse(row.Payload) : null, place.ParentUid, depth);
    }

    private bool? Judge(string uid, string table, Func<JsonObject?> payload, string? parentUid, int depth)
    {
        if (_known.TryGetValue(uid, out var known)) return known;
        if (ClientAreas.TieOf(table) is not { } tie) return null;
        _known[uid] = false;   // a record that leads back to itself is outside
        var judged = tie.ParentDecides && parentUid is not null ? InArea(parentUid, depth + 1) ?? false
            : payload() is { } p ? (table == "Units" ? OfKeptUnit(p, depth) : null) ?? Shows(tie, p, depth) : false;
        _known[uid] = judged;
        return judged;
    }

    /// <summary>For a unit that was merged into another (Q72): whether the unit that stays is in the area; null when it was not merged, or that unit is not here.</summary>
    private bool? OfKeptUnit(JsonObject payload, int depth) =>
        MergedRecords.TargetOf(SyncPayload.Row(payload)) is { } kept ? InArea(kept, depth + 1) : null;

    private bool Shows(AreaTie tie, JsonObject payload, int depth)
    {
        var row = SyncPayload.Row(payload);
        if (tie.UnitLink is { } unitLink) return SyncPayload.LinkUid(row, unitLink) is { } unit && InArea(unit, depth + 1) == true;

        var units = tie.ChildUnits.SelectMany(c => ClientAreas.UnitsOfChild(payload, c.Child, c.Column)).ToList();
        var evidence = new List<bool>();
        if (tie.AnyUnit)
        {
            units.AddRange(tie.Links.Where(l => l.Target == "Units").Select(l => SyncPayload.LinkUid(row, l.Name)).OfType<string>());
            if (units.Count > 0) evidence.Add(units.Any(u => InArea(u, depth + 1) == true));
        }
        else
        {
            evidence.AddRange(units.Select(u => InArea(u, depth + 1) == true));
        }

        foreach (var link in tie.Links.Where(l => !tie.AnyUnit || l.Target != "Units"))
            if (SyncPayload.LinkUid(row, link.Name) is { } linked && InArea(linked, depth + 1) is { } inside) evidence.Add(inside);

        if (tie.ModalityColumn is { } column && row[column] is JsonValue v && v.ToString().Trim() is { Length: > 0 } modality && modality != ModalityNames.General)
            evidence.Add(area.Includes(modality));

        if (evidence.Count > 0) return evidence.TrueForAll(inside => inside);
        return tie.ShowWhenNone || (tie.OwnColumn is { } own && userUid is not null && SyncPayload.LinkUid(row, own) == userUid);
    }

    private static JsonObject Parse(string payload) => JsonNode.Parse(payload)!.AsObject();
}
