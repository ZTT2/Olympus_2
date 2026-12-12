using System.Text.Json.Nodes;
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
/// A private row (<see cref="TableDef.PrivateRows"/>: a private CBT note, D321) goes only to its owner's account; every other
/// account, staff included, gets a delete for it that names nobody.
/// </summary>
public sealed class PullService(IRowStore store, ClientScopes scopes, AccountStore accounts)
{
    public const int DefaultLimit = 500;
    public const int MaxLimit = 500;

    public PullResponse Pull(Account account, long after, int? limit)
    {
        var response = Read(account, after, limit);

        // A client account that pulls from the start has begun its scope reset (§6.5). Staff accounts have no scope (ClientScopes.For).
        if (!AccessLevel.IsStaff(account.AccessLevel) && after <= 0 && account.ScopeResetRequired) accounts.ClearScopeReset(account.AccountUid);
        return response;
    }

    /// <summary>
    /// One page exactly as <see cref="Pull"/> gives it (scope, row filters, private rows, client-hidden columns), with no side
    /// effect: for the service's read endpoints (<see cref="ClientDashboardService"/>), which must show an account what its
    /// pull would and nothing more.
    /// </summary>
    public PullResponse Read(Account account, long after, int? limit)
    {
        var take = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var scope = scopes.For(account);
        var rows = store.ReadAfter(Math.Max(after, 0), take + 1, scope);
        var page = rows.Take(take).ToList();
        var changes = page.Select(row => IsPrivateToAnother(row, account) ? GoneUnnamed(row)
            : !Visible(row, account, scope) ? Gone(row)
            : scope is null || IsOwn(row, account) ? PushService.Pulled(row)
            : WithoutClientHidden(PushService.Pulled(row))).ToList();
        return new PullResponse(changes, rows.Count > take, page.Count > 0 ? page[^1].Seq : Math.Max(after, 0));
    }

    /// <summary>Every live record of <paramref name="tables"/> that <paramref name="account"/> may pull, page by page through <see cref="Read"/>.</summary>
    public IEnumerable<PulledChange> ReadAll(Account account, IReadOnlySet<string> tables)
    {
        long after = 0;
        while (true)
        {
            var page = Read(account, after, MaxLimit);
            foreach (var change in page.Changes)
                if (change.Op == SyncOp.Upsert && change.Row is not null && tables.Contains(change.Table)) yield return change;
            if (!page.More) yield break;
            after = page.LastSeq;
        }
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

    /// <summary>A delete for another account's private row: it does not name who changed or deleted it.</summary>
    private static PulledChange GoneUnnamed(StoredRow row) => new(row.Table, row.Uid, row.Seq, SyncOp.Delete, row.ChangedAt, null);

    /// <summary>
    /// True when <paramref name="row"/> (live or deleted) is a private row (<see cref="TableDef.PrivateFilter"/>) of an account other
    /// than <paramref name="account"/>'s: neither a pull nor a push answer gives it, or who changed it, to that account.
    /// </summary>
    public static bool IsPrivateToAnother(StoredRow row, Account account)
    {
        if (SyncSchema.Find(row.Table)?.PrivateFilter is not { } filter) return false;
        if (row.OwnerUid is not null && row.OwnerUid == account.UserUid) return false;
        return filter.Matches(SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject()));
    }
}
