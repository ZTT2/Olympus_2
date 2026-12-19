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

    /// <summary>
    /// Largest accepted <c>/sync/push</c> body (Stage 5, D211). The app packs batches under
    /// <see cref="Olympus.Sync.Contracts.PushRequest.MaxBatchBytes"/>; keep this above it. Key: <c>Sync:MaxPushBytes</c>.
    /// </summary>
    public long MaxPushBytes { get; set; } = 32L * 1024 * 1024;

    /// <summary>Oldest desktop app version that may sync, reported by <c>/sync/hello</c>.</summary>
    public string MinimumAppVersion { get; set; } = "2.76.0";

    /// <summary>Hours between backups of the row store; 0 turns the nightly backup off.</summary>
    public int BackupIntervalHours { get; set; } = 24;

    public int BackupsToKeep { get; set; } = 7;

    /// <summary>
    /// Days a stored file must go unnamed by any live record before the daily clean-up removes it (design §9 item 5,
    /// D203); 0 turns the clean-up off. Key: <c>Sync:UnreferencedFileDays</c>.
    /// </summary>
    public int UnreferencedFileDays { get; set; } = 90;

    /// <summary>
    /// Export whole months of the access log to <c>access-log/</c> and, once the backup sidecar has copied them to the bucket,
    /// remove them from the row store (HIPAA row 13, D228). On by default. Key: <c>Sync:AccessLogArchive</c>.
    /// </summary>
    public bool AccessLogArchive { get; set; } = true;

    /// <summary>
    /// Days the access log stays in the row store: a calendar month is exported once every row of it is older than this.
    /// The bucket keeps the exports six years. Key: <c>Sync:AccessLogServerDays</c>.
    /// </summary>
    public int AccessLogServerDays { get; set; } = 90;

    /// <summary>
    /// Days after its month that an export stays on the server once the bucket has it; then only the bucket's copy remains.
    /// Key: <c>Sync:AccessLogLocalDays</c>.
    /// </summary>
    public int AccessLogLocalDays { get; set; } = 400;

    /// <summary>
    /// Refuse to register a device whose installation does not say its database is encrypted (rev. 2 §4.2, U5). Off by
    /// default since the browser sign-in decision (a browser has no local database to encrypt); a service that sets it to
    /// true refuses such sign-ins. Key: <c>Sync:RequireEncryptedInstallations</c>.
    /// </summary>
    public bool RequireEncryptedInstallations { get; set; }

    /// <summary>
    /// Seconds between passes of the email bridge (MSG.20, D330): queued practice messages go out and the reply mailbox is
    /// read. 0 turns the timer off (the tests run passes by hand). The mail server itself is set in Administration. Key:
    /// <c>Sync:MailPollSeconds</c>.
    /// </summary>
    public int MailPollSeconds { get; set; } = 120;

    /// <summary>
    /// The browser client's files (its WebAssembly publish output), served at <c>/app/</c> on the API's own origin. Unset: the
    /// <c>browser</c> folder beside the service's files, where the image puts them. No <c>index.html</c> there: <c>/app</c> is not
    /// served. Key: <c>Sync:BrowserAppFolder</c>.
    /// </summary>
    public string? BrowserAppFolder { get; set; }

    public const int MinSetupSecretLength = 32;

    /// <summary>
    /// Secret that <c>POST /admin/bootstrap</c> must present in the <c>X-Setup-Secret</c> header. Unset, blank or shorter
    /// than <see cref="MinSetupSecretLength"/> characters: bootstrap is refused. Key: <c>Sync:SetupSecret</c> (environment variable <c>Sync__SetupSecret</c>).
    /// </summary>
    public string? SetupSecret { get; set; }

    /// <summary>
    /// Addresses of the reverse proxies whose <c>X-Forwarded-For</c> header is believed (the only trusted source of the
    /// client address); list every hop. Empty: the header is ignored and the connection's own address is used. Entries
    /// given but none valid: the service refuses to start. Key:
    /// <c>Sync:TrustedProxies</c> (list; environment variables <c>Sync__TrustedProxies__0</c>, <c>__1</c> ...).
    /// </summary>
    public string[] TrustedProxies { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Origins of the browser client's pages (for example <c>https://portal.example.org</c>) allowed to call the service
    /// across origins (CORS). Empty: no cross-origin call is allowed. Key: <c>Sync:BrowserOrigins</c> (list; environment
    /// variables <c>Sync__BrowserOrigins__0</c>, <c>__1</c> ...).
    /// </summary>
    public string[] BrowserOrigins { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Requests a practice API token may make in a minute (B3.30); past it the answer is 429 with Retry-After. Key:
    /// <c>Sync:ApiRequestsPerMinute</c>.
    /// </summary>
    public int ApiRequestsPerMinute { get; set; } = 60;

    /// <summary>
    /// Requests the practice API answers in a minute across every token together (B3.30), so many tokens can't load the service
    /// either. Key: <c>Sync:ApiRequestsPerMinuteTotal</c>.
    /// </summary>
    public int ApiRequestsPerMinuteTotal { get; set; } = 600;

    /// <summary>
    /// Webhooks (B3.30): off by default. While off, no hook can be added and nothing is sent; the service's operator turns them
    /// on. Key: <c>Sync:Webhooks</c>.
    /// </summary>
    public bool Webhooks { get; set; }

    /// <summary>Seconds between webhook passes (read the changes, send what is due); 0 turns the timer off (the tests run passes by hand). Key: <c>Sync:WebhookPollSeconds</c>.</summary>
    public int WebhookPollSeconds { get; set; } = 60;

    /// <summary>
    /// The benchmark commons (B3.34): the operator's key, sent in <c>X-Commons-Admin-Key</c> to enrol and revoke practices only (each practice
    /// signs its own requests with the key it was given). Unset, blank or shorter than <see cref="MinSetupSecretLength"/> characters: the commons is
    /// off and every commons path answers 404. Key: <c>Sync:CommonsKey</c>.
    /// </summary>
    public string? CommonsKey { get; set; }
}
