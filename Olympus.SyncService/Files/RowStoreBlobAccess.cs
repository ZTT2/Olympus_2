using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Files;

/// <summary>
/// Stage 2 rule (design §9 item 6): administrators and physicists read any stored file; a client account reads a file only
/// when a live record in its scope that it may see names the file's hash. Blobs are shared by hash, so the check is by
/// record, never by who uploaded the file.
/// </summary>
public sealed class RowStoreBlobAccess(IRowStore store, ClientScopes scopes) : IBlobAccess
{
    public bool CanRead(Account account, string sha256) =>
        scopes.For(account) is not { } scope || store.IsFileInScope(sha256, scope);
}
