using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to <c>SiteGroupImages</c> (D378): a staff account, a picture that keeps <see cref="SiteGroupImageRules"/>, for the
/// group it was made for. Whether that group is here and not deleted is checked with the other required links (<see cref="PushService"/>).
/// </summary>
public static class SiteGroupImageCheck
{
    private static readonly IReadOnlySet<string> Columns = new HashSet<string>(StringComparer.Ordinal)
    {
        SiteGroupImageRules.GroupColumn, SiteGroupImageRules.ImageColumn, SiteGroupImageRules.DateColumn, SiteGroupImageRules.ByColumn
    };

    public static bool Covers(string table) => string.Equals(table, SiteGroupImageRules.Table, StringComparison.OrdinalIgnoreCase);

    public static bool Allows(Account account, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel)) return false;
        var row = SyncPayload.Row(merged);
        if (row.Any(p => !Columns.Contains(p.Key)) || SyncPayload.Children(merged) is { Count: > 0 }) return false;   // nothing unknown is stored or given to others
        if (SyncPayload.LinkUid(row, SiteGroupImageRules.GroupColumn) is not { } group) return false;
        if (stored is not null && storedPayload is not null && SyncPayload.LinkUid(SyncPayload.Row(storedPayload), SiteGroupImageRules.GroupColumn) != group) return false;
        return IsShortText(row[SiteGroupImageRules.DateColumn]) && IsShortText(row[SiteGroupImageRules.ByColumn]) && IsSound(row[SiteGroupImageRules.ImageColumn]);
    }

    /// <summary>The picture goes with its group, also one that was set or changed on another computer since: it never keeps a group (the app that deletes the group can't name it).</summary>
    public static bool GoesWith(StoredRow? row, IReadOnlySet<string> deleted) => row is { Deleted: false, ParentUid: { } group } && Covers(row.Table) && deleted.Contains(group);

    private static bool IsShortText(JsonNode? value) => value is null || (value is JsonValue v && v.TryGetValue<string>(out var text) && text.Length <= SiteGroupImageRules.MaxText);

    private static bool IsSound(JsonNode? value)
    {
        if (value is not JsonObject { Count: 1 } file || file["blob"] is not JsonValue blob || !blob.TryGetValue<string>(out var text) || text.Length > SiteGroupImageRules.MaxBytes / 3 * 4 + 8) return false;
        var bytes = new byte[text.Length];
        return Convert.TryFromBase64String(text, bytes, out var length) && SiteGroupImageRules.Problem(bytes.AsSpan(0, length)) is null;
    }
}
