using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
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
        AppSync.ContextFactory = () => ContextFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot);

    /// <summary>This build's version as the service checks it (§6.6).</summary>
    public static string AppVersion => typeof(AppSyncSetup).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>One shared client per service address (a client per run would leak sockets).</summary>
    public static HttpClient HttpFor(Uri address) =>
        Clients.GetOrAdd(address, a => new HttpClient { BaseAddress = a, Timeout = TimeSpan.FromSeconds(60) });

    /// <summary>The account's refresh token store on this installation, or null before the device key is prepared.</summary>
    public static DeviceTokenStore? TokensFor(User? user) =>
        user?.UserId is { } id && DatabaseEncryption.Device is { } device ? new DeviceTokenStore(device.Secrets, device.InstallationId, id) : null;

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
                AppVersion, AppSyncNotifier.Instance, TimeProvider.System, AppSyncLog.Instance, SyncContext.DefaultApplyPause);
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
