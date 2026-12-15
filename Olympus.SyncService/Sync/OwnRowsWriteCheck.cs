using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to the per-account tables of the QoL notices (B1): <c>Reminders</c> (Remind me, Q8),
/// <c>Watches</c> (Watch, Q22) and <c>ScheduledSends</c> (Send later, Q34). Every row belongs to one staff account (its
/// <c>UserID</c>); only that account adds, changes or deletes it, administrators included, and no client or trainee account
/// writes any. A row never moves to another account. Sending back the stored row unchanged is no change. The tables are pulled
/// only by their owner (the schema's private rows), so a row of another account is never seen either.
/// </summary>
public static class OwnRowsWriteCheck
{
    public const string Reminders = "Reminders", Watches = "Watches", ScheduledSends = "ScheduledSends";
    public const string UserColumn = "UserID";

    public static bool Covers(string table) =>
        string.Equals(table, Reminders, StringComparison.OrdinalIgnoreCase) || string.Equals(table, Watches, StringComparison.OrdinalIgnoreCase)
        || string.Equals(table, ScheduledSends, StringComparison.OrdinalIgnoreCase);

    private static bool MayWrite(Account account) => AccessLevel.IsStaff(account.AccessLevel);

    public static bool Allows(Account account, JsonObject merged, StoredRow? stored, JsonObject? storedPayload)
    {
        if (!MayWrite(account) || account.UserUid is not { } me) return false;
        if (stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload))
            return stored.OwnerUid == me;
        if (SyncPayload.LinkUid(SyncPayload.Row(merged), UserColumn) != me) return false;
        return stored is null || stored.OwnerUid == me;
    }

    /// <summary>True when <paramref name="account"/> may delete the stored row: its own, or with its account.</summary>
    public static bool MayDelete(Account account, StoredRow stored, IRowWriter? rows, IReadOnlySet<string>? deletedWith)
    {
        if (stored.OwnerUid is { } owner && (deletedWith?.Contains(owner) == true || rows?.Find(owner) is { Deleted: true })) return AccessLevel.IsStaff(account.AccessLevel);
        return MayWrite(account) && account.UserUid is { } me && stored.OwnerUid == me;
    }
}
