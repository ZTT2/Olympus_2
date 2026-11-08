namespace Olympus.SyncService.Accounts;

/// <summary>A sync account. Stage 2b derives these from the synced <c>Users</c> rows (design §10.3).</summary>
public sealed record Account(
    string AccountUid,
    string Username,
    string PasswordHash,
    string AccessLevel,
    bool PasswordChangeRequired,
    bool Disabled);
