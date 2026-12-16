using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Files;

/// <summary>
/// Stage 2 rule (design §9 item 6): administrators and physicists read any stored file; a client account reads a file only
/// when a live record in its scope that it may see names the file's hash. Blobs are shared by hash, so the check is by
/// record, never by who uploaded the file. An account with an area (Q77) needs such a record inside its area.
/// </summary>
public sealed class RowStoreBlobAccess(IRowStore store, ClientScopes scopes) : IBlobAccess
{
    public bool CanRead(Account account, string sha256) =>
        scopes.For(account) is not { } scope
        || (ClientAreaFilter.For(account, store) is { } area ? store.WithFileInScope(sha256, scope).Any(area.Allows) : store.IsFileInScope(sha256, scope));
}
