using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's reading of permission overrides (ADM.16, <see cref="PermissionOverrides"/>): what an account's live synced
/// <c>Users</c> record takes away. Only a physicist's record counts (an administrator keeps every permission, and nothing grants
/// a trainee or client account more on the service). The facts come from the service's own records, never from the pushed row.
/// </summary>
public static class PermissionCheck
{
    /// <summary>True when the account's live synced <c>Users</c> record is a physicist's and takes <paramref name="key"/> away.</summary>
    public static bool Denies(IRowWriter rows, string? userUid, string key)
    {
        if (userUid is null || rows.Find(userUid) is not { Deleted: false } user
                            || !string.Equals(user.Table, "Users", StringComparison.OrdinalIgnoreCase)) return false;
        var row = SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject());
        return AccessLevel.FromPayload(row["AccessLevel"]) == AccessLevel.Physicist && PermissionOverrides.Denies(row, key);
    }

    /// <summary>
    /// True when a test session write signs it, changes its signature, or changes a signed session (an amendment): what Sign Tests
    /// covers. Sending back a signed session unchanged is no change.
    /// </summary>
    public static bool Signs(JsonObject merged, JsonObject? storedPayload)
    {
        var written = SyncPayload.Row(merged);
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        if (TraineeWrites.SignatureColumns.Any(c => SyncPayload.Canonical(written[c]) != SyncPayload.Canonical(before?[c]))
            && TraineeWrites.SignatureColumns.Any(c => IsSet(written[c]) || IsSet(before?[c])))
            return true;
        return before is not null && TraineeWrites.SignatureColumns.Any(c => IsSet(before[c]))
                                  && SyncPayload.Canonical(merged) != SyncPayload.Canonical(storedPayload);
    }

    private static bool IsSet(JsonNode? value) =>
        value is JsonValue v && !(v.TryGetValue<string>(out var s) && string.IsNullOrWhiteSpace(s));
}
