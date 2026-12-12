using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to <c>AccountPreferences</c> (SET.17 roaming appearance, SET.09 work defaults): one row per
/// account, written only by that account (staff and trainees, administrators too), never moved to another account. It is deleted
/// by its account, an administrator, or with the account's <c>Users</c> record. Sending back the stored row unchanged is no change.
/// </summary>
public static class AccountPreferencesWriteCheck
{
    public const string Table = "AccountPreferences";
    public const string UserColumn = "UserID";

    public static bool Covers(string table) => string.Equals(table, Table, StringComparison.OrdinalIgnoreCase);

    private static bool MayHave(Account account) => AccessLevel.IsStaff(account.AccessLevel) || account.AccessLevel == AccessLevel.Trainee;

    public static bool Allows(Account account, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (!MayHave(account) || account.UserUid is not { } me) return false;
        if (stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)) return true;
        if (SyncPayload.LinkUid(SyncPayload.Row(merged), UserColumn) != me) return false;
        return stored is null || stored.OwnerUid == me;
    }

    /// <summary>True when <paramref name="account"/> may delete the stored row: its own, an administrator, or with its account.</summary>
    public static bool MayDelete(Account account, StoredRow stored, IRowWriter? rows, IReadOnlySet<string>? deletedWith)
    {
        if (account.AccessLevel == AccessLevel.Administrator) return true;
        if (stored.OwnerUid is { } owner && (deletedWith?.Contains(owner) == true || rows?.Find(owner) is { Deleted: true })) return true;
        return MayHave(account) && account.UserUid is { } me && stored.OwnerUid == me;
    }
}

/// <summary>
/// The sync service's check of a test suite version that is published while the practice asks for a second administrator's approval
/// (SUI.13, <see cref="SuiteApprovalRules"/>): the approval holds the hash of the published definition, and the approver is not the
/// publisher, not the account that asked and not the draft's author. With the setting off, nothing changes.
/// </summary>
public static class SuiteApprovalCheck
{
    public static bool Covers(string table) => string.Equals(table, SuiteApprovalRules.Table, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the setting is on in the service's stored settings.</summary>
    public static bool IsRequired(IRowWriter rows) =>
        rows.Find(SyncUid.Deterministic("AppSettings", SuiteApprovalRules.SettingKey)) is { Deleted: false } setting
        && SyncPayload.Row(JsonNode.Parse(setting.Payload)!.AsObject())["Value"] is JsonValue v && v.TryGetValue<string>(out var s) && s == "1";

    public static bool Allows(Account account, JsonObject merged, JsonObject? storedPayload, IRowWriter? rows)
    {
        var row = SyncPayload.Row(merged);
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        if (!SuiteApprovalRules.Publishes(row, before)) return true;
        if (rows is null) return false;
        if (!IsRequired(rows)) return true;
        var definition = row[SuiteApprovalRules.DefinitionColumn] is JsonValue d && d.TryGetValue<string>(out var text) ? text : null;
        var hash = row[SuiteApprovalRules.ApprovedHashColumn] is JsonValue h && h.TryGetValue<string>(out var approved) ? approved : null;
        return SuiteApprovalRules.PublishProblem(definition, hash, account.UserUid,
            SyncPayload.LinkUid(row, SuiteApprovalRules.RequesterColumn), SyncPayload.LinkUid(row, SuiteApprovalRules.ApproverColumn),
            SyncPayload.LinkUid(row, SuiteApprovalRules.AuthorColumn)) is null;
    }
}
