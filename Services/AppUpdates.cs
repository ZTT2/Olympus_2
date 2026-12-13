using System;
using System.Threading;
using System.Threading.Tasks;
using Velopack;

namespace Olympus_2.Services;

/// <summary>A newer app version on the update feed. <see cref="Handle"/> is the backend's own object (Velopack's).</summary>
public sealed record AppUpdateOffer(string Version, object Handle);

/// <summary>
/// What <see cref="AppUpdater"/> talks to: Velopack on an installed copy (<see cref="VelopackUpdateBackend"/>), a fake in
/// tests.
/// </summary>
public interface IAppUpdateBackend
{
    /// <summary>False for a dev build or an unzipped copy: those never update themselves.</summary>
    bool IsInstalled { get; }

    /// <summary>An app update downloaded by an earlier run and not applied yet, or null.</summary>
    AppUpdateOffer? Downloaded { get; }

    /// <summary>A newer app version on the update feed, or null when this one is the newest.</summary>
    Task<AppUpdateOffer?> CheckAsync(CancellationToken cancel);

    Task DownloadAsync(AppUpdateOffer offer, CancellationToken cancel);

    /// <summary>Starts the helper that waits for Olympus to close, installs the app update and, with <paramref name="restart"/>, starts Olympus again.</summary>
    void ApplyAfterExit(AppUpdateOffer offer, bool restart);
}

public enum AppUpdateState
{
    /// <summary>Not an installed copy (dev build, unzipped copy): no checks.</summary>
    NotInstalled,
    /// <summary>Up to date, or not checked yet.</summary>
    Idle,
    Checking,
    Downloading,
    /// <summary>An app update is downloaded: it installs on the next exit (or Restart Now).</summary>
    Ready,
    /// <summary>The last check or download failed; the next check tries again.</summary>
    Failed,
}

/// <summary>
/// In-app updates (D340, <c>docs/updater-plan.md</c>): checks the update feed shortly after start and then every few
/// hours, downloads a newer app version in the background and says when it is ready. The app update installs when
/// Olympus exits (<see cref="ApplyOnExit"/>, called last in the exit path), with a restart after Restart Now.
/// Thread-safe; <see cref="Changed"/> and <see cref="Ready"/> may be raised on a worker thread.
/// </summary>
public sealed class AppUpdater
{
    private readonly IAppUpdateBackend _backend;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private int _running;
    private ITimer? _timer;
    private AppUpdateOffer? _ready;
    private bool _applied;

    public AppUpdater(IAppUpdateBackend backend, TimeProvider clock)
    {
        _backend = backend;
        _clock = clock;
        if (!backend.IsInstalled)
        {
            State = AppUpdateState.NotInstalled;
            return;
        }

        _ready = backend.Downloaded;
        State = _ready is null ? AppUpdateState.Idle : AppUpdateState.Ready;
    }

    public AppUpdateState State { get; private set; }

    /// <summary>The app version that is downloaded and waiting for an exit; null when there is none.</summary>
    public string? ReadyVersion => _ready?.Version;

    /// <summary>The version being downloaded (Downloading only).</summary>
    public string? DownloadingVersion { get; private set; }

    /// <summary>When the last check finished (any outcome); null before the first.</summary>
    public DateTimeOffset? LastChecked { get; private set; }

    /// <summary>True when Restart Now asked for it: the exit path then starts Olympus again after the install.</summary>
    public bool RestartAfterExit { get; set; }

    /// <summary>Any change of <see cref="State"/> or <see cref="LastChecked"/>.</summary>
    public event Action? Changed;

    /// <summary>An app update finished downloading (its version); raised once per version.</summary>
    public event Action<string>? Ready;

    /// <summary>Starts the schedule: a check after <paramref name="firstDelay"/>, then one every <paramref name="interval"/>.</summary>
    public void Start(TimeSpan firstDelay, TimeSpan interval)
    {
        if (State == AppUpdateState.NotInstalled)
        {
            LogService.Info("App updates: this copy is not installed with the Olympus installer; it does not update itself");
            return;
        }

        lock (_gate)
        {
            _timer?.Dispose();
            _timer = _clock.CreateTimer(_ => _ = CheckNowAsync(), null, firstDelay, interval);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    /// <summary>
    /// Checks the update feed and downloads a newer app version. A check while one runs does nothing. Never throws: a
    /// failure is logged and the state is <see cref="AppUpdateState.Failed"/> until the next check.
    /// </summary>
    public async Task CheckNowAsync(CancellationToken cancel = default)
    {
        if (State == AppUpdateState.NotInstalled || _applied) return;
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            SetState(AppUpdateState.Checking);
            var offer = await _backend.CheckAsync(cancel).ConfigureAwait(false);
            if (offer is null || offer.Version == _ready?.Version)
            {
                LastChecked = _clock.GetUtcNow();
                SetState(_ready is null ? AppUpdateState.Idle : AppUpdateState.Ready);
                return;
            }

            DownloadingVersion = offer.Version;
            SetState(AppUpdateState.Downloading);
            LogService.Info($"App updates: downloading Olympus {offer.Version}");
            await _backend.DownloadAsync(offer, cancel).ConfigureAwait(false);
            _ready = offer;
            DownloadingVersion = null;
            LastChecked = _clock.GetUtcNow();
            LogService.Info($"App updates: Olympus {offer.Version} is ready; it installs when Olympus exits");
            SetState(AppUpdateState.Ready);
            Ready?.Invoke(offer.Version);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            DownloadingVersion = null;
            SetState(_ready is null ? AppUpdateState.Idle : AppUpdateState.Ready);
        }
        catch (Exception e)
        {
            LogService.Warn("App updates: the check or download failed; the next check tries again", e);
            DownloadingVersion = null;
            LastChecked = _clock.GetUtcNow();
            SetState(_ready is null ? AppUpdateState.Failed : AppUpdateState.Ready);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    /// <summary>
    /// Called last when Olympus exits: with an app update ready, starts the helper that installs it once this process
    /// has ended (and starts Olympus again after Restart Now). True when it did. Never throws.
    /// </summary>
    public bool ApplyOnExit()
    {
        Stop();
        if (_ready is null || _applied) return false;
        try
        {
            _backend.ApplyAfterExit(_ready, RestartAfterExit);
            _applied = true;
            LogService.Info($"App updates: Olympus {_ready.Version} installs now that Olympus is closing" +
                            (RestartAfterExit ? "; Olympus starts again after it" : string.Empty));
            return true;
        }
        catch (Exception e)
        {
            LogService.Error("App updates: could not start the install on exit", e);
            return false;
        }
    }

    /// <summary>One sentence about the updater for Settings › About Olympus.</summary>
    public string StatusText => State switch
    {
        AppUpdateState.NotInstalled => "This copy of Olympus was not installed with the Olympus installer, so it does not update itself.",
        AppUpdateState.Checking => "Checking for updates…",
        AppUpdateState.Downloading => $"Downloading Olympus {DownloadingVersion}…",
        AppUpdateState.Ready => $"Olympus {ReadyVersion} is ready. Restart Olympus to use it, or it installs when you exit.",
        AppUpdateState.Failed => "Could not reach the update server. Olympus tries again later.",
        _ => LastChecked is { } at
            ? $"Olympus is up to date. Last checked at {at.ToLocalTime():t}."
            : "Olympus checks for updates shortly after it starts and every 4 hours.",
    };

    private void SetState(AppUpdateState state)
    {
        State = state;
        Changed?.Invoke();
    }
}

/// <summary>The app's one <see cref="AppUpdater"/>, on Velopack and the update feed (<see cref="FeedUrl"/>).</summary>
public static class AppUpdates
{
    /// <summary>The update feed (D340): the files <c>Packaging/release.ps1</c> uploads. <c>OLYMPUS_UPDATE_FEED</c> overrides it.</summary>
    public const string FeedUrl = "https://olympus-updates-369523796343.s3.us-east-2.amazonaws.com";

    /// <summary>First check after start: late enough not to slow the start-up work.</summary>
    public static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(4);

    private static readonly Lazy<AppUpdater> current = new(() =>
        new AppUpdater(new VelopackUpdateBackend(Environment.GetEnvironmentVariable("OLYMPUS_UPDATE_FEED") is { Length: > 0 } feed ? feed : FeedUrl),
            TimeProvider.System));

    public static AppUpdater Current => current.Value;

    private static int started;

    /// <summary>What Restart Now does: set by the main window (it asks about unsaved work and a running simulation first).</summary>
    public static Action? RestartHandler { get; set; }

    /// <summary>Shows "Update ready" with Restart Now (set by the main window; called on a worker thread with the version).</summary>
    public static Action<string>? ReadyToast { get; set; }

    /// <summary>Restart Now (the ready toast, Settings › About Olympus).</summary>
    public static void RestartNow() => RestartHandler?.Invoke();

    /// <summary>Starts the schedule, and checks at once when the sync service refuses this app version as too old.</summary>
    public static void Start()
    {
        if (Interlocked.Exchange(ref started, 1) == 1) return;
        Current.Ready += version => ReadyToast?.Invoke(version);
        // Downloaded by an earlier run that was not closed normally: it installs on this exit; say so now.
        if (Current.ReadyVersion is { } waiting) ReadyToast?.Invoke(waiting);
        Current.Start(FirstCheckDelay, CheckInterval);
        Sync.AppSync.Scheduler.RunFinished += result =>
        {
            if (result.ErrorCode == "upgrade_required") _ = Current.CheckNowAsync();
        };
    }
}

/// <summary>Velopack's update manager behind <see cref="IAppUpdateBackend"/>.</summary>
internal sealed class VelopackUpdateBackend : IAppUpdateBackend
{
    private readonly UpdateManager? _manager;

    public VelopackUpdateBackend(string feedUrl)
    {
        try
        {
            _manager = new UpdateManager(feedUrl);
        }
        catch (Exception e)
        {
            LogService.Warn("App updates: the update manager could not start; this copy does not update itself", e);
        }
    }

    public bool IsInstalled => _manager?.IsInstalled == true;

    public AppUpdateOffer? Downloaded =>
        _manager?.UpdatePendingRestart is { } asset ? new AppUpdateOffer(asset.Version.ToString(), asset) : null;

    public async Task<AppUpdateOffer?> CheckAsync(CancellationToken cancel)
    {
        var info = await Manager.CheckForUpdatesAsync().ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        return info is null ? null : new AppUpdateOffer(info.TargetFullRelease.Version.ToString(), info);
    }

    public Task DownloadAsync(AppUpdateOffer offer, CancellationToken cancel) =>
        Manager.DownloadUpdatesAsync((UpdateInfo)offer.Handle, cancelToken: cancel);

    public void ApplyAfterExit(AppUpdateOffer offer, bool restart)
    {
        var asset = offer.Handle switch
        {
            UpdateInfo info => info.TargetFullRelease,
            VelopackAsset a => a,
            _ => throw new ArgumentException("Not a Velopack app update", nameof(offer)),
        };
        Manager.WaitExitThenApplyUpdates(asset, silent: !restart, restart: restart);
    }

    private UpdateManager Manager => _manager ?? throw new InvalidOperationException("The update manager did not start");
}
