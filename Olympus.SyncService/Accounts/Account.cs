namespace Olympus.SyncService.Accounts;

/// <summary>
/// A sync account. The synced <c>Users</c> records keep the accounts in step (design §10.3, D147): <see cref="UserUid"/> is
/// that record's Uid, null only for the bootstrap administrator before the founding upload. <see cref="ScopeResetRequired"/>:
/// a client account must pull its whole scope again (§6.5).
/// </summary>
public sealed record Account(
    string AccountUid,
    string Username,
    string PasswordHash,
    string AccessLevel,
    bool PasswordChangeRequired,
    bool Disabled,
    string? UserUid = null,
    bool ScopeResetRequired = false);
