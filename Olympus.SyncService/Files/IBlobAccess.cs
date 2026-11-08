using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Files;

/// <summary>
/// Decides who may download a stored file. Blobs are shared by hash, so the rule is "a record in the account's scope
/// references the hash" (design §9 item 6). Stage 2b replaces <see cref="StaffOnlyBlobAccess"/> with the row-store lookup.
/// </summary>
public interface IBlobAccess
{
    bool CanRead(Account account, string sha256);
}

/// <summary>Stage 2a rule: administrators and physicists read any stored file; client accounts read none.</summary>
public sealed class StaffOnlyBlobAccess : IBlobAccess
{
    public bool CanRead(Account account, string sha256) => AccessLevel.IsStaff(account.AccessLevel);
}
