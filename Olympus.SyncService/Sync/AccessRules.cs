using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Who may push what (design §10.2, D18): administrators everything; physicists everything except other accounts and, on
/// their own <c>Users</c> record, only the columns everyone may push (not the username, the access level, client sites or
/// release pins); client accounts only their own <c>Users</c> record (as a physicist) and the rows they own of a table client
/// accounts may push. The password never travels (Q20).
/// </summary>
public static class AccessRules
{
    private static readonly string[] AdministratorChildren = ["ClientSites", "UserReleasePins"];

    public static bool CanUpsert(Account account, TableDef table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (account.AccessLevel == AccessLevel.Administrator) return true;
        if (table.Name == "Users") return IsOwnProfileEdit(account, table, uid, merged, stored, storedPayload);
        if (AccessLevel.IsStaff(account.AccessLevel)) return true;
        return OwnsRow(account, table, OwnerOf(table, uid, SyncPayload.Row(merged)), stored);
    }

    public static bool CanDelete(Account account, TableDef table, StoredRow? stored)
    {
        if (account.AccessLevel == AccessLevel.Administrator) return true;
        if (table.Name == "Users") return false;
        if (AccessLevel.IsStaff(account.AccessLevel)) return true;
        return OwnsRow(account, table, stored?.OwnerUid ?? account.UserUid, stored);
    }

    /// <summary>The account a row belongs to (<see cref="TableDef.Owner"/>): the row itself for <c>Users</c>, else its owner link.</summary>
    public static string? OwnerOf(TableDef table, string uid, JsonObject row) =>
        table.Owner switch
        {
            null => null,
            SyncSchema.UidColumn => uid,
            var column => SyncPayload.LinkUid(row, column)
        };

    private static bool OwnsRow(Account account, TableDef table, string? owner, StoredRow? stored) =>
        table is { ClientCanPush: true, HasOwner: true } && account.UserUid is { } me && owner == me && (stored is null || stored.OwnerUid == me);

    private static bool IsOwnProfileEdit(Account account, TableDef table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (stored is null || storedPayload is null || stored.Deleted || account.UserUid != uid) return false;
        var now = SyncPayload.Row(merged);
        var before = SyncPayload.Row(storedPayload);
        foreach (var column in table.Columns.Where(c => c.Push == PushLevel.AdministratorOnly))
            if (SyncPayload.Canonical(now[column.Name]) != SyncPayload.Canonical(before[column.Name])) return false;
        var kidsNow = SyncPayload.Children(merged);
        var kidsBefore = SyncPayload.Children(storedPayload);
        return AdministratorChildren.All(child =>
            SyncPayload.Canonical(kidsNow?[child]) == SyncPayload.Canonical(kidsBefore?[child]));
    }
}
