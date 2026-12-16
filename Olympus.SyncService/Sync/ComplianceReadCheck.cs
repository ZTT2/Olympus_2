using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Who reads a staff badge result (Q45). A worker's dose is confidential personal data of a client: only administrators and the
/// physicist who is the primary physicist of the result's site (<c>Sites.Owner</c>, the display name, compared as the desktop does) pull
/// it. No other physicist, no trainee and no client account gets the row, a delete for it that names nobody, or a push answer that
/// holds it. A site without a primary physicist is read by administrators only.
/// </summary>
public static class ComplianceReadCheck
{
    /// <summary>True when <paramref name="row"/> is a badge result that <paramref name="account"/> may not read.</summary>
    public static bool IsHidden(StoredRow row, Account account, Func<string, StoredRow?> find)
    {
        if (!string.Equals(row.Table, ComplianceWrites.Badges, StringComparison.OrdinalIgnoreCase)) return false;
        return !MayRead(account, row.SiteUid, find);
    }

    public static bool MayRead(Account account, string? siteUid, Func<string, StoredRow?> find)
    {
        if (account.AccessLevel == AccessLevel.Administrator) return true;
        return account.AccessLevel == AccessLevel.Physicist && IsPrimaryPhysicist(account, siteUid, find);
    }

    public static bool IsPrimaryPhysicist(Account account, string? siteUid, Func<string, StoredRow?> find)
    {
        if (siteUid is null || account.UserUid is not { } me) return false;
        if (find(MergedRecords.SiteOf(find, siteUid)) is not { Deleted: false } site || find(me) is not { Deleted: false } user) return false;
        var owner = SyncPayload.Row(JsonNode.Parse(site.Payload)!.AsObject())["Owner"] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
        return ComplianceWrites.SamePerson(owner, ClientWrites.DisplayName(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject())));
    }
}
