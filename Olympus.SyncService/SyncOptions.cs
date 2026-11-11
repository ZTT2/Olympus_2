using Olympus.Sync.Contracts;
namespace Olympus.SyncService;

/// <summary>Settings from the <c>Sync</c> configuration section.</summary>
public sealed class SyncOptions
{
    public const string Section = "Sync";

    /// <summary>Folder that holds the row store file, the blob store and the backups.</summary>
    public string DataFolder { get; set; } = "data";

    /// <summary>Work factor for new password hashes. The tests lower it; the default matches the app.</summary>
    public int PasswordIterations { get; set; } = PasswordHasher.DefaultIterations;

    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Refresh tokens slide: every refresh moves the expiry to now plus this many days.</summary>
    public int RefreshTokenDays { get; set; } = 30;

    /// <summary>Largest accepted file upload. Attachments inside rows have their own 10 MB limit (design §9).</summary>
    public long MaxBlobBytes { get; set; } = 512L * 1024 * 1024;

    /// <summary>Oldest desktop app version that may sync, reported by <c>/sync/hello</c>.</summary>
    public string MinimumAppVersion { get; set; } = "2.0.25";

    /// <summary>Hours between backups of the row store; 0 turns the nightly backup off.</summary>
    public int BackupIntervalHours { get; set; } = 24;

    public int BackupsToKeep { get; set; } = 7;
}
