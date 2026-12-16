using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Archived clients on the sync service (Q75): a site whose row has an <c>ArchivedDate</c>. Client accounts keep what they can read,
/// but write nothing for it, and the service sends nothing about it: no message email, no scheduled message, no calendar entry and no
/// due date. Everything is as before once the site is restored.
/// </summary>
internal static class ArchivedSites
{
    public const string Column = "ArchivedDate";

    public static bool IsArchived(JsonObject siteRow) =>
        siteRow[Column] is JsonValue value && value.TryGetValue<string>(out var day) && !string.IsNullOrWhiteSpace(day);

    /// <summary>True when the site (or the one it was merged into) is archived.</summary>
    public static bool Is(Func<string, StoredRow?> find, string? siteUid) =>
        siteUid is not null && find(MergedRecords.Resolve(find, siteUid)) is { Deleted: false, Table: "Sites" } site
                            && IsArchived(SyncPayload.Row(JsonNode.Parse(site.Payload)!.AsObject()));
}
