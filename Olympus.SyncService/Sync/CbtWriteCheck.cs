using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to the CBT library's per-account and history rows (D321), staff only. A saved item
/// (<c>CbtSaved</c>, My Saved) is written by its own account only and deleted by its account, an administrator or with its CBT item.
/// A text version (<c>CbtTextVersions</c>) is added only: a stored version is never changed, and it is deleted only with its text,
/// administrators included. Sending back the stored row unchanged is no change.
/// </summary>
public static class CbtWriteCheck
{
    public const string Saved = "CbtSaved";
    public const string TextVersions = "CbtTextVersions";

    /// <summary>The account a saved item belongs to.</summary>
    public const string UserColumn = "UserID";

    public static bool Covers(string table) =>
        string.Equals(table, Saved, StringComparison.OrdinalIgnoreCase) || string.Equals(table, TextVersions, StringComparison.OrdinalIgnoreCase);

    public static bool Allows(Account account, TableDef table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel) || account.UserUid is not { } me) return false;
        var unchanged = stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload);
        if (string.Equals(table.Name, TextVersions, StringComparison.OrdinalIgnoreCase)) return stored is null || unchanged;

        // A saved item: its own account's, before and after.
        if (unchanged) return true;
        if (SyncPayload.LinkUid(SyncPayload.Row(merged), UserColumn) != me) return false;
        return stored is null || stored.OwnerUid == me;
    }

    /// <summary>
    /// True when <paramref name="account"/> may delete the stored row: a text version only with its text (its parent deleted in the
    /// same delete group or already deleted on the service); a saved item by its own account, an administrator, or with its item.
    /// </summary>
    public static bool MayDelete(Account account, TableDef table, StoredRow stored, IRowWriter? rows, IReadOnlySet<string>? deletedWith)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel)) return false;
        var withItem = stored.ParentUid is { } item && (deletedWith?.Contains(item) == true || rows?.Find(item) is { Deleted: true });
        if (string.Equals(table.Name, TextVersions, StringComparison.OrdinalIgnoreCase)) return withItem;
        return withItem || account.AccessLevel == AccessLevel.Administrator || (account.UserUid is { } me && stored.OwnerUid == me);
    }
}
