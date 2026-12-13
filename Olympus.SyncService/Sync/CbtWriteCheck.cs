using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to the CBT library's per-account and history rows (D321). A saved item (<c>CbtSaved</c>, My
/// Saved) is written by its own account only, a trainee's too (D-NEW-CBTSYNC), and deleted by its account, by an administrator or by
/// staff with its CBT item; a trainee deletes only its own. A text version (<c>CbtTextVersions</c>) is staff only and added only: a
/// stored version is never changed, and it is deleted only with its text, administrators included. Sending back the stored row
/// unchanged is no change.
/// </summary>
public static class CbtWriteCheck
{
    public const string Saved = "CbtSaved";
    public const string TextVersions = "CbtTextVersions";

    /// <summary>The account a saved item belongs to.</summary>
    public const string UserColumn = "UserID";

    public static bool Covers(string table) =>
        string.Equals(table, Saved, StringComparison.OrdinalIgnoreCase) || string.Equals(table, TextVersions, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when <paramref name="account"/> may write rows of the table at all: staff both, a trainee its saved items only.</summary>
    private static bool MayWrite(Account account, TableDef table) =>
        AccessLevel.IsStaff(account.AccessLevel)
        || (account.AccessLevel == AccessLevel.Trainee && string.Equals(table.Name, Saved, StringComparison.OrdinalIgnoreCase));

    public static bool Allows(Account account, TableDef table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (!MayWrite(account, table) || account.UserUid is not { } me) return false;
        var unchanged = stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload);
        if (string.Equals(table.Name, TextVersions, StringComparison.OrdinalIgnoreCase)) return stored is null || unchanged;

        // A saved item: its own account's, before and after. A trainee never gets another account's row back unchanged either.
        if (unchanged) return stored!.OwnerUid == me || AccessLevel.IsStaff(account.AccessLevel);
        if (SyncPayload.LinkUid(SyncPayload.Row(merged), UserColumn) != me) return false;
        return stored is null || stored.OwnerUid == me;
    }

    /// <summary>
    /// True when <paramref name="account"/> may delete the stored row: a text version only with its text (its parent deleted in the
    /// same delete group or already deleted on the service); a saved item by its own account, an administrator, or by staff with its
    /// item. A trainee deletes only its own saved items.
    /// </summary>
    public static bool MayDelete(Account account, TableDef table, StoredRow stored, IRowWriter? rows, IReadOnlySet<string>? deletedWith)
    {
        if (!MayWrite(account, table)) return false;
        if (account.AccessLevel == AccessLevel.Trainee) return account.UserUid is { } own && stored.OwnerUid == own;
        var withItem = stored.ParentUid is { } item && (deletedWith?.Contains(item) == true || rows?.Find(item) is { Deleted: true });
        if (string.Equals(table.Name, TextVersions, StringComparison.OrdinalIgnoreCase)) return withItem;
        return withItem || account.AccessLevel == AccessLevel.Administrator || (account.UserUid is { } me && stored.OwnerUid == me);
    }
}
