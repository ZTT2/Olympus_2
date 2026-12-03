using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Builds the app's sync runs (OLY-19 §10.3, §11.1; D167): <see cref="AppSync.ContextFactory"/> answers a context only while the
/// installation has a server address, someone is signed in, and that account holds a refresh token here. Nobody signed in, no
/// address or no token: no context, so nothing runs. Everything else in the context comes from the app's own state at the moment
/// the run starts (the database's connection string with its key, <see cref="DatabaseEncryption.IsEncrypted"/>, the asset root).
/// </summary>
public static class AppSyncSetup
{
    private static readonly ConcurrentDictionary<Uri, HttpClient> Clients = new();

    /// <summary>Sets <see cref="AppSync.ContextFactory"/> from the signed-in account; called once at start-up.</summary>
    public static void Install() =>
        AppSync.ContextFactory = () => ScheduledContextFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot);

    /// <summary>
    /// The context of a scheduled run: as <see cref="ContextFor"/>, and only once the database has joined the service (the
    /// founding upload or joining from empty has finished, §14). A connected installation that has done neither holds data the
    /// service has never seen; syncing it would merge two databases (§14.3), so it waits for Admin › Multi-user sync.
    /// </summary>
    public static SyncContext? ScheduledContextFor(User? user, string connectionString, string assetsRoot) =>
        ContextFor(user, connectionString, assetsRoot) is { } context && IsJoined(connectionString) ? context : null;

    /// <summary>True when this database has founded or joined a sync service (<see cref="SyncStore.IsJoined"/>).</summary>
    public static bool IsJoined(string connectionString)
    {
        try
        {
            using var connection = Db.Open(connectionString);
            return SyncStore.IsJoined(connection);
        }
        catch (SqliteException e)
        {
            LogService.Warn("Sync: could not read the joined state", e);
            return false;
        }
    }

    /// <summary>
    /// True when <paramref name="user"/> syncs on this installation: an address is saved, the account holds a token here and the
    /// database has joined (the same conditions as <see cref="ScheduledContextFor"/>). False when anything can't be read now.
    /// </summary>
    public static bool IsSetUpFor(User? user, string connectionString)
    {
        if (user is null || DatabaseEncryption.IsLocked) return false;
        try
        {
            return SyncSettings.ServerAddress(connectionString) is not null && TokensFor(user)?.HasToken == true && IsJoined(connectionString);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            LogService.Warn("Sync: could not read the sync set-up", e);
            return false;
        }
    }

    /// <summary>This build's version as the service checks it (§6.6).</summary>
    public static string AppVersion => typeof(AppSyncSetup).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>One shared client per service address (a client per run would leak sockets).</summary>
    public static HttpClient HttpFor(Uri address) =>
        HttpForTests.Value is { } test ? test(address)
        : Clients.GetOrAdd(address, a => new HttpClient { BaseAddress = a, Timeout = TimeSpan.FromSeconds(60) });

    /// <summary>The account's refresh token store on this installation, or null before the device key is prepared.</summary>
    public static DeviceTokenStore? TokensFor(User? user) => TokensFor(user?.Username);

    /// <summary>The refresh token store of the account with this username on this installation.</summary>
    public static DeviceTokenStore? TokensFor(string? username) =>
        !string.IsNullOrWhiteSpace(username) && (DeviceForTests.Value?.Invoke() ?? DatabaseEncryption.Device) is { } device
            ? new DeviceTokenStore(device.Secrets, device.InstallationId, username)
            : null;

    /// <summary>
    /// The accounts on this installation that hold a refresh token here: what an administrator's <i>Disconnect</i> signs out and
    /// forgets (security review of 3 Dec, finding 3), so no account keeps a token for an address that is no longer saved.
    /// </summary>
    public static IReadOnlyList<User> AccountsWithTokens(string connectionString)
    {
        try
        {
            using var connection = Db.Open(connectionString);
            return Db.Query(connection, "SELECT ID, Username, AccessLevel FROM Users WHERE Username IS NOT NULL AND Username <> ''",
                    r => new User { UserId = r.GetInt32(0), Username = r.GetString(1), AccessLevel = r.IsDBNull(2) ? null : r.GetInt32(2) })
                .Where(u => TokensFor(u)?.HasToken == true)
                .ToList();
        }
        catch (Exception e) when (e is SqliteException or CryptographicException or IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Sync: could not list the accounts that sync here", e);
            return [];
        }
    }

    /// <summary>Tests: the client for an address (the harness's in-process service), in place of a real one.</summary>
    internal static readonly System.Threading.AsyncLocal<Func<Uri, HttpClient>?> HttpForTests = new();

    /// <summary>Tests: the installation id and secret store, in place of the ones the device key was prepared with.</summary>
    internal static readonly System.Threading.AsyncLocal<Func<(string InstallationId, IDeviceSecrets Secrets)?>?> DeviceForTests = new();

    /// <summary>
    /// A context for <paramref name="user"/> against the saved service, with <paramref name="tokens"/> (else the account's stored
    /// ones); null when sync is not set up for them. <paramref name="requireToken"/> false builds one for signing in.
    /// </summary>
    public static SyncContext? ContextFor(User? user, string connectionString, string assetsRoot, ISyncTokenStore? tokens = null,
        bool requireToken = true, Uri? address = null)
    {
        if (user?.UserId is null || DatabaseEncryption.IsLocked) return null;
        try
        {
            address ??= SyncSettings.ServerAddress(connectionString);
            if (address is null) return null;
            tokens ??= TokensFor(user);
            if (tokens is null || (requireToken && tokens.RefreshToken is null)) return null;
            return new SyncContext(connectionString, assetsRoot, HttpFor(address), tokens, DatabaseEncryption.IsEncrypted, user.AccessLevel ?? 0,
                AppVersion, AppSyncNotifier.Instance, TimeProvider.System, AppSyncLog.Instance, SyncContext.DefaultApplyPause)
            {
                Account = user.Username
            };
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException)
        {
            // The database or the key store can't be read right now (a restore, a locked file): no run this time.
            LogService.Warn("Sync: could not prepare a run", e);
            return null;
        }
    }
}

/// <summary>
/// Passes the engine's "these records changed" (§11.3) on to the app: the status indicator and the editors' reload banners
/// listen. Raised on the sync thread; listeners post to the UI thread themselves.
/// </summary>
public sealed class AppSyncNotifier : ISyncNotifier
{
    public static readonly AppSyncNotifier Instance = new();

    public static event Action<IReadOnlyCollection<string>, IReadOnlyCollection<string>>? Changed;

    public void RecordsChanged(IReadOnlyCollection<string> tables, IReadOnlyCollection<string> uids) => Changed?.Invoke(tables, uids);
}

/// <summary>The engine's log is the app's log.</summary>
public sealed class AppSyncLog : ISyncLog
{
    public static readonly AppSyncLog Instance = new();

    public void Info(string message) => LogService.Info("Sync: " + message);

    public void Warn(string message, Exception? error = null) => LogService.Warn("Sync: " + message, error);
}
