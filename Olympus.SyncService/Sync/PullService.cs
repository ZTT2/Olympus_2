using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// <c>GET /sync/pull?after=&amp;limit=</c> (design §6.3, §10.2): the latest version of each record changed after the cursor, in
/// <c>Seq</c> order. Staff accounts get everything. A client account gets its scope (<see cref="ClientScopes"/>): records its
/// filters let through, and a delete for a record of its scope that is deleted or no longer passes them (a session taken back
/// to draft), so its copy never keeps what it may no longer see. Patient fields never reach the service (U3), so none leave it.
/// Client-hidden columns and children (the client-dashboard decision) are left out of every record a client gets but does not own.
/// </summary>
public sealed class PullService(IRowStore store, ClientScopes scopes, AccountStore accounts)
{
    public const int DefaultLimit = 500;
    public const int MaxLimit = 500;

    public PullResponse Pull(Account account, long after, int? limit)
    {
        var take = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var scope = scopes.For(account);
        var rows = store.ReadAfter(Math.Max(after, 0), take + 1, scope);
        var page = rows.Take(take).ToList();
        var changes = page.Select(row => !Visible(row, account, scope) ? Gone(row)
            : scope is null || IsOwn(row, account) ? PushService.Pulled(row)
            : WithoutClientHidden(PushService.Pulled(row))).ToList();

        // A client account that pulls from the start has begun its scope reset (§6.5).
        if (scope is not null && after <= 0 && account.ScopeResetRequired) accounts.ClearScopeReset(account.AccountUid);
        return new PullResponse(changes, rows.Count > take, page.Count > 0 ? page[^1].Seq : Math.Max(after, 0));
    }

    private static bool Visible(StoredRow row, Account account, RowScope? scope) =>
        !row.Deleted && (scope is null || row.ClientVisible || (row.OwnerUid is not null && row.OwnerUid == account.UserUid));

    private static bool IsOwn(StoredRow row, Account account) => row.OwnerUid is not null && row.OwnerUid == account.UserUid;

    /// <summary>A record as a client account may have it: without the catalogue's client-hidden columns and children.</summary>
    public static PulledChange WithoutClientHidden(PulledChange change)
    {
        if (SyncSchema.Find(change.Table) is not { } table) return change;
        if (change.Row is { } row)
            foreach (var column in table.Columns.Where(c => c.ClientHidden)) row.Remove(column.Name);
        if (change.Children is { } children)
            foreach (var child in SyncSchema.ChildrenOf(table.Name).Where(c => c.HiddenFromClients)) children.Remove(child.Name);
        return change;
    }

    private static PulledChange Gone(StoredRow row) => new(row.Table, row.Uid, row.Seq, SyncOp.Delete, row.ChangedAt, row.ChangedBy);
}
