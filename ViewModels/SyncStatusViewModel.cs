using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>What the sidebar's sync status indicator says (OLY-19 §11.3).</summary>
public enum SyncIndicatorState
{
    NotSyncedYet,
    Synced,
    Syncing,
    Offline,
    Problem
}

/// <summary>
/// The sync status indicator at the foot of the sidebar (OLY-19 §11.3, §8.6; 3b W4): <i>Synced 10:42</i>, <i>Syncing…</i>,
/// <i>Offline</i> or <i>Sync problem</i>, with the number of the signed-in account's undismissed sync conflicts (an
/// administrator's counts every one on this computer, <see cref="SyncConflictList"/>). Shown only while the signed-in account
/// syncs here (<see cref="AppSyncSetup.IsSetUpFor"/>). Its flyout shows the details, <i>Sync Now</i> and the conflicts. Follows
/// the scheduler's runs, the engine's "records changed" and set-up changes; all arrive off the UI thread and are posted to it.
/// Holds no reference to the shell (D52).
/// </summary>
public sealed partial class SyncStatusViewModel : ObservableObject, IDisposable
{
    private readonly Func<User?> _user;
    private readonly Func<string> _connectionString;
    private readonly Func<User?, string, bool> _isSetUp;
    private readonly SyncScheduler _scheduler;
    private readonly Action<Action> _post;
    private readonly TimeProvider _time;
    private int _countQueued;
    private bool _disposed;

    /// <param name="user">The signed-in account; tests pass their own.</param>
    /// <param name="connectionString">The database's connection string with its key.</param>
    /// <param name="isSetUp">Whether that account syncs here; tests pass their own.</param>
    /// <param name="scheduler">The app's scheduler (<see cref="AppSync.Scheduler"/>); tests pass their own.</param>
    /// <param name="post">Runs an action on the UI thread; tests run it at once.</param>
    /// <param name="time">The clock for "today" in <i>Synced 10:42</i>.</param>
    public SyncStatusViewModel(Func<User?>? user = null, Func<string>? connectionString = null, Func<User?, string, bool>? isSetUp = null,
        SyncScheduler? scheduler = null, Action<Action>? post = null, TimeProvider? time = null)
    {
        _user = user ?? (() => GlobalConfig.currentUser);
        _connectionString = connectionString ?? (() => GlobalConfig.ConnectionString);
        _isSetUp = isSetUp ?? AppSyncSetup.IsSetUpFor;
        _scheduler = scheduler ?? AppSync.Scheduler;
        _post = post ?? (action => Dispatcher.UIThread.Post(action));
        _time = time ?? TimeProvider.System;
        _scheduler.RunStarted += OnRunStarted;
        _scheduler.RunFinished += OnRunFinished;
        AppSyncNotifier.Changed += OnRecordsChanged;
        AppSync.SetupChanged += OnSetupChanged;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _scheduler.RunStarted -= OnRunStarted;
        _scheduler.RunFinished -= OnRunFinished;
        AppSyncNotifier.Changed -= OnRecordsChanged;
        AppSync.SetupChanged -= OnSetupChanged;
    }

    // ------------------------------------------------------------------ state

    /// <summary>The signed-in account syncs here: the indicator shows.</summary>
    [ObservableProperty] private bool _isVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label), nameof(IsPassTone), nameof(IsWarningTone), nameof(IsInfoTone), nameof(IsFailTone),
        nameof(IsNeutralTone), nameof(ShowsSyncedIcon), nameof(ShowsSyncingIcon), nameof(ShowsOfflineIcon), nameof(ShowsProblemIcon),
        nameof(ShowsNotYetIcon))]
    [NotifyCanExecuteChangedFor(nameof(SyncNowCommand))]
    private SyncIndicatorState _state;

    /// <summary>The signed-in account's undismissed conflicts here (an administrator's: all of them).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label), nameof(HasConflicts), nameof(IsPassTone), nameof(IsWarningTone))]
    private int _conflictCount;

    /// <summary>When the last run that worked ended (local time), for <i>Synced 10:42</i>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    private DateTimeOffset? _lastSynced;

    /// <summary>The flyout's sentence: when it last synced and, after a failed run, why.</summary>
    [ObservableProperty] private string _details = string.Empty;

    public bool HasConflicts => ConflictCount > 0;

    /// <summary>"Synced 10:42 · 2 conflicts", "Syncing…", "Offline", "Sync problem", "Not synced yet".</summary>
    public string Label
    {
        get
        {
            var text = State switch
            {
                SyncIndicatorState.Synced when LastSynced is { } at => "Synced " + ShortTime(at),
                SyncIndicatorState.Synced => "Synced",
                SyncIndicatorState.Syncing => "Syncing…",
                SyncIndicatorState.Offline => "Offline",
                SyncIndicatorState.Problem => "Sync problem",
                _ => "Not synced yet"
            };
            return ConflictCount switch
            {
                0 => text,
                1 => text + " · 1 conflict",
                var n => $"{text} · {n} conflicts"
            };
        }
    }

    // The badge's tone (Styles/Controls.axaml, Border.StatusBadge): exactly one is true.
    public bool IsPassTone => State == SyncIndicatorState.Synced && !HasConflicts;
    public bool IsWarningTone => State == SyncIndicatorState.Offline || (State == SyncIndicatorState.Synced && HasConflicts);
    public bool IsInfoTone => State == SyncIndicatorState.Syncing;
    public bool IsFailTone => State == SyncIndicatorState.Problem;
    public bool IsNeutralTone => State == SyncIndicatorState.NotSyncedYet;

    // The badge's icon: exactly one is true.
    public bool ShowsSyncedIcon => State == SyncIndicatorState.Synced;
    public bool ShowsSyncingIcon => State == SyncIndicatorState.Syncing;
    public bool ShowsOfflineIcon => State == SyncIndicatorState.Offline;
    public bool ShowsProblemIcon => State == SyncIndicatorState.Problem;
    public bool ShowsNotYetIcon => State == SyncIndicatorState.NotSyncedYet;

    /// <summary>"Your conflicts", or for an administrator "Conflicts on this computer".</summary>
    [ObservableProperty] private string _conflictsHeading = "Your conflicts";

    /// <summary>The conflicts the flyout lists (read when it opens).</summary>
    public ObservableCollection<SyncConflictRow> Conflicts { get; } = new();

    /// <summary>The flyout lists at least one conflict.</summary>
    [ObservableProperty] private bool _hasConflictRows;

    private string ShortTime(DateTimeOffset at)
    {
        var local = TimeZoneInfo.ConvertTime(at, _time.LocalTimeZone);
        return local.Date == _time.GetLocalNow().Date
            ? local.ToString("t", CultureInfo.CurrentCulture)
            : local.ToString("d MMM", CultureInfo.CurrentCulture);
    }

    // ------------------------------------------------------------------ reading

    /// <summary>
    /// Reads the set-up, the conflict count and the last run again (on the UI thread): after sign-in, a set-up change and each run.
    /// <paramref name="finished"/> is the run that just ended (the scheduler still counts it as running when it says so).
    /// </summary>
    public void Refresh(SyncRunResult? finished = null)
    {
        if (_disposed) return;
        var user = _user();
        var cs = _connectionString();
        IsVisible = _isSetUp(user, cs);
        if (!IsVisible)
        {
            ConflictCount = 0;
            Conflicts.Clear();
            HasConflictRows = false;
            return;
        }

        ConflictCount = SyncConflictList.CountFor(cs, user?.Username, user?.IsAdministrator == true);
        if (finished is null && _scheduler.Running)
        {
            State = SyncIndicatorState.Syncing;
            Details = "Syncing now…";
            return;
        }

        ReadLastRun(cs, finished ?? _scheduler.LastResult);
    }

    /// <summary>The state the last run left: <c>SyncState</c> keeps it across restarts; a cancelled run changes nothing.</summary>
    private void ReadLastRun(string cs, SyncRunResult? result)
    {
        var lastRun = SyncSettings.State(cs, SyncEngine.LastRunKey);
        var error = SyncSettings.State(cs, SyncEngine.LastErrorKey);
        LastSynced = DateTimeOffset.TryParse(lastRun, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null;
        var since = LastSynced is { } synced
            ? " Last synced " + TimeZoneInfo.ConvertTime(synced, _time.LocalTimeZone).ToString("g", CultureInfo.CurrentCulture) + "."
            : string.Empty;
        if (error is null)
        {
            State = LastSynced is null ? SyncIndicatorState.NotSyncedYet : SyncIndicatorState.Synced;
            Details = LastSynced is null ? "Not synced yet." : since.TrimStart();
        }
        else if (result?.ErrorCode == SyncEngine.OfflineCode || error == SyncEngine.OfflineMessage)
        {
            State = SyncIndicatorState.Offline;
            Details = SyncEngine.OfflineMessage + since;
        }
        else
        {
            State = SyncIndicatorState.Problem;
            Details = error + since;
        }
    }

    /// <summary>Opening the flyout: the details read again and the conflicts listed.</summary>
    [RelayCommand]
    private void ShowDetails()
    {
        Refresh();
        if (!IsVisible) return;
        var user = _user();
        var isAdmin = user?.IsAdministrator == true;
        ConflictsHeading = isAdmin ? "Conflicts on this computer" : "Your conflicts";
        Conflicts.Clear();
        foreach (var entry in SyncConflictList.For(_connectionString(), user?.Username, isAdmin))
            Conflicts.Add(new SyncConflictRow(entry, _time.LocalTimeZone));
        HasConflictRows = Conflicts.Count > 0;
    }

    private bool CanSyncNow => State != SyncIndicatorState.Syncing;

    /// <summary><i>Sync Now</i>: one run now (one at a time, D167); the indicator follows it through the scheduler's events.</summary>
    [RelayCommand(CanExecute = nameof(CanSyncNow))]
    private Task SyncNow() => Task.Run(() => _scheduler.RunOnceAsync());

    // ------------------------------------------------------------------ events (off the UI thread)

    private void OnRunStarted() => _post(() => Refresh());

    private void OnRunFinished(SyncRunResult result) => _post(() => Refresh(result));

    private void OnSetupChanged() => _post(() => Refresh());

    /// <summary>A pull batch committed (it may have kept a record or skipped a change): the count again, once per burst.</summary>
    private void OnRecordsChanged(System.Collections.Generic.IReadOnlyCollection<string> tables, System.Collections.Generic.IReadOnlyCollection<string> uids)
    {
        if (Interlocked.Exchange(ref _countQueued, 1) == 1) return;
        _post(() =>
        {
            Interlocked.Exchange(ref _countQueued, 0);
            if (_disposed || !IsVisible) return;
            var user = _user();
            ConflictCount = SyncConflictList.CountFor(_connectionString(), user?.Username, user?.IsAdministrator == true);
        });
    }
}

/// <summary>One sync conflict in the status indicator's flyout (read-only; W5 adds the actions).</summary>
public sealed class SyncConflictRow(SyncConflictEntry entry, TimeZoneInfo zone)
{
    public SyncConflictEntry Entry { get; } = entry;

    /// <summary>"Lost: Units", "Kept, restored: TestSessions".</summary>
    public string Title => char.ToUpperInvariant(Entry.Kind[0]) + Entry.Kind[1..] + ": " + Entry.TableName;

    public string Detail => Entry.Reason ?? string.Empty;

    public bool HasDetail => !string.IsNullOrEmpty(Entry.Reason);

    public string When => TimeZoneInfo.ConvertTime(Entry.CreatedAt, zone).ToString("g", CultureInfo.CurrentCulture);
}
