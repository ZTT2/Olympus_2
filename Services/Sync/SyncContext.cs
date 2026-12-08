using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Everything one sync run needs, fixed at its start (design OLY-19 §11.1). The engine reads nothing else: never
/// <c>GlobalConfig</c>, so a run cannot follow the UI to another data folder or account half-way, and the two-installation
/// harness can run it while the statics point at another installation.
/// </summary>
/// <param name="ConnectionString">The installation's database, with its key (<c>Db.ConnectionStringFor</c>). Never logged.</param>
/// <param name="AssetsRoot">The installation's <c>Assets</c> folder: folder rules build local paths under it (§7).</param>
/// <param name="Http">A client whose base address is the sync service.</param>
/// <param name="Tokens">Where the device's refresh token is kept (the device secret store in the app, D148).</param>
/// <param name="DatabaseEncrypted">
/// Whether the installation's database is encrypted, sent at sign-in (the service refuses a plain one, D147). The app
/// fills it from <c>DatabaseEncryption.IsEncrypted</c> when it builds the context.
/// </param>
/// <param name="LocalAccessLevel">The signed-in account's access level on this installation (a scope reset runs only for a client, §6.5).</param>
/// <param name="AppVersion">This build's version, sent with every request (§6.6).</param>
/// <param name="Notifier">Told which records a pull changed (§11.3); the app posts to the UI thread.</param>
/// <param name="Time">The clock for change times and the server clock offset (§8.1); tests move it by hand.</param>
/// <param name="Log">Where the engine logs (the app's <c>LogService</c>); never patient values or keys.</param>
/// <param name="ApplyPause">
/// The pause between two apply transactions (architecture §12 "applier starves manager saves", D154): SQLite's busy wait is
/// not fair, so a writer in a tight loop would keep a physicist's save waiting; the pause lets it in.
/// </param>
public sealed record SyncContext(
    string ConnectionString,
    string AssetsRoot,
    HttpClient Http,
    ISyncTokenStore Tokens,
    bool DatabaseEncrypted,
    int LocalAccessLevel,
    string AppVersion,
    ISyncNotifier Notifier,
    TimeProvider Time,
    ISyncLog Log,
    TimeSpan ApplyPause)
{
    /// <summary>Default <see cref="ApplyPause"/>: long enough for a waiting save's busy-wait step to win, short against a 1 s apply cap.</summary>
    public static readonly TimeSpan DefaultApplyPause = TimeSpan.FromMilliseconds(30);

    /// <summary>Changes per pull page (§6.3: 500); a test lowers it to put a parent and its child on different pages.</summary>
    public int PullPageSize { get; init; } = SyncEngine.PullLimit;

    /// <summary>The catalogue version this build pushes with (§6.6): <c>SyncSchema.Version</c>; a test lowers it to act as an older app.</summary>
    public int CatalogueVersion { get; init; } = Olympus.Sync.Contracts.SyncSchema.Version;

    /// <summary>
    /// The username of the account this run syncs as (the signed-in one, D190), stamped on the conflicts the run records
    /// (<c>SyncConflicts.Account</c>) so a physicist's conflicts list shows their own; null in tests that don't care.
    /// </summary>
    public string? Account { get; init; }

    // The record's own ToString would print the connection string, which holds the key.
    public override string ToString() => $"{nameof(SyncContext)}({Http.BaseAddress})";
}

/// <summary>Keeps the device's refresh token between runs (§10.3), and its resume key for resuming after a service restore (D299).</summary>
public interface ISyncTokenStore
{
    string? RefreshToken { get; }

    /// <summary>Keeps the refresh token; null forgets it and the resume key (signed out).</summary>
    void Save(string? refreshToken);

    /// <summary>The private half of the resume key (PKCS#8), or null when this store keeps none.</summary>
    byte[]? ResumeKey => null;

    void SaveResumeKey(byte[] privateKey) { }
}

/// <summary>Told after each committed pull batch which tables and records changed (§11.3).</summary>
public interface ISyncNotifier
{
    void RecordsChanged(IReadOnlyCollection<string> tables, IReadOnlyCollection<string> uids);
}

/// <summary>The engine's log.</summary>
public interface ISyncLog
{
    void Info(string message);
    void Warn(string message, Exception? error = null);
}

/// <summary>A token store in memory (tests, and a run that must not keep a token).</summary>
public sealed class MemoryTokenStore(string? refreshToken = null) : ISyncTokenStore
{
    public string? RefreshToken { get; private set; } = refreshToken;
    public byte[]? ResumeKey { get; private set; }

    public void Save(string? refreshToken)
    {
        RefreshToken = refreshToken;
        if (refreshToken is null) ResumeKey = null;
    }

    public void SaveResumeKey(byte[] privateKey) => ResumeKey = privateKey;
}

/// <summary>A notifier that tells nobody.</summary>
public sealed class NoSyncNotifier : ISyncNotifier
{
    public static readonly NoSyncNotifier Instance = new();
    public void RecordsChanged(IReadOnlyCollection<string> tables, IReadOnlyCollection<string> uids) { }
}
