using System.Net;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Olympus.SyncService;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Endpoints;
using Olympus.SyncService.Files;
using Olympus.SyncService.Mail;
using Olympus.SyncService.Sync;

// "evidence <folder>": the pilot's evidence from the row store (D236), then exit; the service itself does not start.
if (args.Length > 0 && args[0] == EvidenceExport.CommandName)
    return EvidenceExport.Run(args, Environment.GetEnvironmentVariable("Sync__DataFolder") ?? "data", Console.Out, DateTimeOffset.UtcNow);

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<SyncOptions>(builder.Configuration.GetSection(SyncOptions.Section));
// The host's own request lines name the full path, and a calendar feed's path is its secret (BRD.19): they stay out of the log.
// The service's access log records every request without it.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new DataPaths(sp.GetRequiredService<IOptions<SyncOptions>>().Value.DataFolder));
builder.Services.AddSingleton(sp =>
{
    var paths = sp.GetRequiredService<DataPaths>();
    Directory.CreateDirectory(paths.Root);
    var db = new SqliteDatabase(paths.RowStore);
    db.EnsureCreated();
    return db;
});
builder.Services.AddSingleton(sp =>
{
    var db = sp.GetRequiredService<SqliteDatabase>();
    var seq = new SqliteRowStore(db).CurrentSeq();
    return ServiceMarker.Load(sp.GetRequiredService<DataPaths>().RestoreMarker, seq, sp.GetRequiredService<ILoggerFactory>().CreateLogger<ServiceMarker>(),
        sp.GetRequiredService<TimeProvider>().GetUtcNow());
});
builder.Services.AddSingleton(sp =>
{
    var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger<RevocationJournal>();
    return new RevocationJournal(sp.GetRequiredService<DataPaths>().Revocations)
    {
        WriteFailed = e => log.LogError(e, "A sign-out could not be written to the revocations file; revoke it again after a restore")
    };
});
builder.Services.AddSingleton<IRowStore>(sp => new SqliteRowStore(sp.GetRequiredService<SqliteDatabase>(), sp.GetRequiredService<ServiceMarker>().Committed,
    sp.GetRequiredService<RevocationJournal>()));
builder.Services.AddSingleton<AccountStore>();
builder.Services.AddSingleton<Olympus.SyncService.Commons.CommonsStore>();
builder.Services.AddSingleton<Olympus.SyncService.Commons.CommonsThrottle>();
builder.Services.AddSingleton<Olympus.SyncService.Commons.RoomThrottle>();
builder.Services.AddSingleton<Olympus.SyncService.Calendar.CalendarFeedStore>();
builder.Services.AddSingleton(sp => new RefreshKey(sp.GetRequiredService<DataPaths>().RefreshKey));
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton(sp => new LoginThrottle(sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton(sp => new ResumeChallenges(sp.GetRequiredService<TimeProvider>()));
builder.Services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<SyncOptions>>((forwarded, sync) =>
{
    // Believe X-Forwarded-For only from the configured proxies; the framework's default (any loopback address) is removed.
    // No hop limit: the header is read from the right through every listed proxy and stops at the first address that is
    // not listed, which is the client. Entries to the left of that (anything a client invented) are never believed.
    forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    forwarded.ForwardLimit = null;
    forwarded.KnownProxies.Clear();
    forwarded.KnownIPNetworks.Clear();
    foreach (var proxy in sync.Value.TrustedProxies)
        if (IPAddress.TryParse(proxy?.Trim(), out var address)) forwarded.KnownProxies.Add(address);
});
builder.Services.AddSingleton<AccessLogStore>();
builder.Services.AddSingleton(sp => new BlobStore(sp.GetRequiredService<SqliteDatabase>(), sp.GetRequiredService<DataPaths>().Blobs, sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<Olympus.SyncService.Links.LinkService>();
builder.Services.AddSingleton<Olympus.SyncService.Links.LinkThrottle>();
builder.Services.AddSingleton<ClientScopes>();
builder.Services.AddSingleton<PushService>();
builder.Services.AddSingleton<PullService>();
builder.Services.AddSingleton<ClientReadService>();
builder.Services.AddSingleton<ClientRoomService>();
builder.Services.AddSingleton<ClientMessagesService>();
// The browser client (a page on another origin) may call the service only from the origins listed in Sync:BrowserOrigins; none by default.
// Bearer tokens only, never cookies, so credentials are not allowed.
builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>().Configure<IOptions<SyncOptions>>((cors, sync) =>
    cors.AddDefaultPolicy(policy => policy.WithOrigins(sync.Value.BrowserOrigins.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim()).ToArray())
        .WithHeaders("Authorization", "Content-Type").WithMethods("GET", "POST")));
builder.Services.AddSingleton<IBlobAccess, RowStoreBlobAccess>();
builder.Services.AddSingleton<BackupJob>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BackupJob>());
builder.Services.AddSingleton<BlobCleanupJob>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BlobCleanupJob>());
builder.Services.AddSingleton<AccessLogArchiveJob>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AccessLogArchiveJob>());

// The email bridge (MSG.20, D330): the mail passwords are encrypted with keys kept in the data folder's keys/ folder
// (owner-only; not in the backups, so the passwords are typed again after a restore on a new server).
var mailKeys = Path.Combine(Path.GetFullPath(builder.Configuration[$"{SyncOptions.Section}:DataFolder"] ?? "data"), "keys");
if (OperatingSystem.IsWindows()) Directory.CreateDirectory(mailKeys);
else
{
    // Set on every start too: a keys/ folder made before this rule keeps its old mode otherwise.
    Directory.CreateDirectory(mailKeys, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    File.SetUnixFileMode(mailKeys, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
}
builder.Services.AddDataProtection()
    .SetApplicationName("Olympus.SyncService")
    .PersistKeysToFileSystem(new DirectoryInfo(mailKeys));
builder.Services.AddSingleton<MailSettingsStore>();
builder.Services.AddSingleton<MailStore>();
builder.Services.AddSingleton<IMailTransport, MailKitTransport>();
builder.Services.AddSingleton<MailBridgeService>();
builder.Services.AddSingleton<ScheduledSendService>();
builder.Services.AddSingleton<MailJob>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MailJob>());

// The practice API and the webhooks (B3.30): tokens and hooks are kept in service-only tables; webhooks are off unless Sync:Webhooks is set.
builder.Services.AddSingleton<Olympus.SyncService.PracticeApi.ApiTokenStore>();
builder.Services.AddSingleton<Olympus.SyncService.PracticeApi.ApiRateLimit>();
builder.Services.AddSingleton<Olympus.SyncService.PracticeApi.PracticeApiReader>();
builder.Services.AddSingleton<Olympus.SyncService.Webhooks.WebhookStore>();
builder.Services.AddSingleton<Olympus.SyncService.Webhooks.IWebhookTransport, Olympus.SyncService.Webhooks.HttpWebhookTransport>();
builder.Services.AddSingleton<Olympus.SyncService.Webhooks.WebhookService>();
builder.Services.AddHostedService<Olympus.SyncService.Webhooks.WebhookJob>();

var app = builder.Build();

// Create the row store file and tables at start-up, not on the first request.
app.Services.GetRequiredService<SqliteDatabase>();

// The restore marker is checked against the row store now (D213), before any request can number a change.
app.Services.GetRequiredService<ServiceMarker>();

// The key for refresh-token chains is created or loaded now, not on the first refresh.
app.Services.GetRequiredService<RefreshKey>();

var syncOptions = app.Services.GetRequiredService<IOptions<SyncOptions>>().Value;
if (string.IsNullOrWhiteSpace(syncOptions.SetupSecret))
    app.Logger.LogInformation("Sync:SetupSecret is not set: /admin/bootstrap is disabled.");
else if (syncOptions.SetupSecret.Length < SyncOptions.MinSetupSecretLength)
    app.Logger.LogWarning("Sync:SetupSecret is shorter than {Length} characters and is treated as unset: /admin/bootstrap is disabled.", SyncOptions.MinSetupSecretLength);

// With no trusted proxy configured the middleware would believe every client (it trusts anyone when its lists are empty),
// so it is only added when at least one valid proxy address is set.
var givenProxies = syncOptions.TrustedProxies.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();
var validProxies = givenProxies.Where(p => IPAddress.TryParse(p, out _)).ToList();
foreach (var bad in givenProxies.Except(validProxies))
    app.Logger.LogWarning("Sync:TrustedProxies entry \"{Entry}\" is not an IP address and is ignored.", bad);
if (givenProxies.Count > 0 && validProxies.Count == 0)
    throw new InvalidOperationException("Sync:TrustedProxies has entries but none is a valid IP address; fix or remove it.");
if (validProxies.Count > 0)
{
    app.UseForwardedHeaders();
    app.Logger.LogInformation("Client address: X-Forwarded-For, believed only through the proxies {Proxies}.", string.Join(", ", validProxies));
}
else
{
    app.Logger.LogInformation("Client address: the connection's own address (no trusted proxy configured; X-Forwarded-For is ignored).");
}

// Before the access log and sign-in, so a browser's preflight request is answered without a token.
if (syncOptions.BrowserOrigins.Length > 0)
{
    app.UseCors();
    app.Logger.LogInformation("Browser clients allowed from {Origins}.", string.Join(", ", syncOptions.BrowserOrigins));
}

// The browser client's static files, before the access log: a page load is some 60 files and no API call.
app.UseBrowserApp();

app.UseMiddleware<AccessLogMiddleware>();
app.UseMiddleware<PushSizeLimitMiddleware>();
app.MapSyncEndpoints();

app.Run();
return 0;

/// <summary>Entry point type, public so the tests can host the service with <c>WebApplicationFactory</c>.</summary>
public partial class Program
{
}
