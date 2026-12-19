using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Legal holds on the service (B3.28): a record that an active hold covers is never deleted through a push, by any account,
/// administrators included (<see cref="AccessRules.CanDelete"/>). A hold names a site, a unit or one record by its Uid; it covers
/// the site's or unit's records and, for an unsigned test, the image series of that test. Released holds
/// (<c>ReleasedDate</c> set) and deleted holds cover nothing. The desktop checks the same before its own deletes.
/// </summary>
internal static class LegalHoldCheck
{
    public const string Table = "LegalHolds";

    /// <summary>The record type a hold names for each table the retention schedule covers.</summary>
    private static readonly Dictionary<string, string> RecordTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DoseReports"] = "DoseReport", ["TestSessions"] = "UnsignedTest", ["ImageSeries"] = "ImageSeries"
    };

    /// <summary>True when an active hold covers the stored record.</summary>
    public static bool Holds(IRowWriter rows, StoredRow stored)
    {
        var isSite = string.Equals(stored.Table, "Sites", StringComparison.OrdinalIgnoreCase);
        var isUnit = string.Equals(stored.Table, "Units", StringComparison.OrdinalIgnoreCase);
        if (!isSite && !isUnit && !RecordTypes.ContainsKey(stored.Table)) return false;
        if (JsonNode.Parse(stored.Payload) is not JsonObject payload) return false;
        var row = SyncPayload.Row(payload);
        var sites = new HashSet<string>(StringComparer.Ordinal);
        var units = new HashSet<string>(StringComparer.Ordinal);
        var records = new List<(string Type, string Uid)>();

        void AddSite(string? uid)
        {
            if (uid is not null) sites.Add(uid);
        }

        void AddUnit(string? uid)
        {
            if (uid is null || !units.Add(uid)) return;
            if (rows.Find(uid) is { Deleted: false } unit && JsonNode.Parse(unit.Payload) is JsonObject unitPayload)
                AddSite(SyncPayload.LinkUid(SyncPayload.Row(unitPayload), "SiteID"));
        }

        if (isSite) sites.Add(stored.Uid);
        else if (isUnit)
        {
            units.Add(stored.Uid);
            AddSite(SyncPayload.LinkUid(row, "SiteID"));
        }
        else
        {
            records.Add((RecordTypes[stored.Table], stored.Uid));
            switch (RecordTypes[stored.Table])
            {
                case "DoseReport":
                    AddSite(SyncPayload.LinkUid(row, "SiteID"));
                    if (SyncPayload.Children(payload)?["DoseReportUnits"] is JsonArray reportUnits)
                        foreach (var unit in reportUnits.OfType<JsonObject>())
                            AddUnit(SyncPayload.LinkUid(unit, "UnitID"));
                    break;
                case "UnsignedTest":
                    AddUnit(SyncPayload.LinkUid(row, "UnitID"));
                    break;
                default:
                    AddUnit(SyncPayload.LinkUid(row, "UnitID"));
                    // A hold on an unsigned test covers its image series too.
                    if (SyncPayload.LinkUid(row, "TestSessionID") is { } session) records.Add(("UnsignedTest", session));
                    break;
            }
        }

        var candidates = new HashSet<string>(StringComparer.Ordinal);
        if (sites.Count > 0) candidates.UnionWith(rows.LiveNaming(Table, null, "SiteID", sites));
        if (units.Count > 0) candidates.UnionWith(rows.LiveNaming(Table, null, "UnitID", units));
        candidates.UnionWith(rows.LiveNaming(Table, null, "RecordUid", records.Select(r => r.Uid).ToList()));
        foreach (var uid in candidates)
        {
            if (rows.Find(uid) is not { Deleted: false } found || JsonNode.Parse(found.Payload) is not JsonObject holdPayload) continue;
            var hold = SyncPayload.Row(holdPayload);
            if (Text(hold, "ReleasedDate") is not null) continue;
            if (SyncPayload.LinkUid(hold, "SiteID") is { } site && sites.Contains(site)) return true;
            if (SyncPayload.LinkUid(hold, "UnitID") is { } unit && units.Contains(unit)) return true;
            if (Text(hold, "RecordUid") is { } record && records.Contains((Text(hold, "RecordType") ?? "", record))) return true;
        }

        return false;
    }

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;
}
