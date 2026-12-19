using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// B4.20, Watch a junior's test live (<see cref="LiveWatch"/>). A watching dialog is read-only; each time the sync brings a change of the
/// test or of its comments it shows the stored test again (the readings the junior saved) and the pinned comments. The junior's dialog
/// has the opt-in <see cref="ShareLive"/>: while it is on, the autosave tick also stores the draft in the database so that it syncs.
/// Either way the sync runs every <see cref="SyncScheduler.LiveInterval"/> while the dialog is open (<see cref="SyncScheduler.BeginLive"/>).
/// </summary>
public partial class TestSessionEditorViewModel
{
    private IDisposable? _live;
    private string? _liveUid;
    private bool _liveSubscribed;
    private string? _sharedState;

    /// <summary>Tests: runs a change at once instead of on the UI thread.</summary>
    internal Action<Action> WatchPost { get; set; } = action => Dispatcher.UIThread.Post(action);

    /// <summary>Tests: the scheduler whose interval is shortened; the app's.</summary>
    internal SyncScheduler LiveScheduler { get; set; } = AppSync.Scheduler;

    /// <summary>This dialog is a senior's read-only view of a colleague's test in progress.</summary>
    [ObservableProperty] private bool _isWatching;

    [ObservableProperty] private string _watchText = string.Empty;

    /// <summary>The junior's choice: the draft is saved as it changes so that colleagues can watch it. Off by default.</summary>
    [ObservableProperty] private bool _shareLive;

    /// <summary>Share live can be turned on: an editable test in progress of a saved unit, not a trial run.</summary>
    public bool CanShareLive => CanAutosave && _existing is not { IsComplete: true } && !IsWatching && SyncSettings.ServerAddress(GlobalConfig.ConnectionString) is not null;

    partial void OnShareLiveChanged(bool value)
    {
        if (value)
        {
            BeginLive();
            ShareDraftNow();
        }
        else if (!IsWatching) ReleaseLive();
    }

    /// <summary>Opens this dialog as a live view: read-only (the caller built it so), refreshed as the sync brings changes.</summary>
    internal void StartWatching(string who)
    {
        IsWatching = true;
        WatchText = $"Watching {who}'s test live. It is read-only; readings appear as they sync. Pin a comment on a reading and {who} sees it.";
        BeginLive();
        LoadTestComments();
        OnPropertyChanged(nameof(CanPinTestComments));
    }

    private void BeginLive()
    {
        if (_live is null) _live = LiveScheduler.BeginLive();
        if (_liveSubscribed || _sessionId is not { } id) return;
        _liveUid = SyncRecordInfo.UidOf(GlobalConfig.ConnectionString, "TestSessions", id);
        AppSyncNotifier.Changed += OnLiveChange;
        _liveSubscribed = true;
    }

    private void ReleaseLive()
    {
        _live?.Dispose();
        _live = null;
        if (_liveSubscribed) AppSyncNotifier.Changed -= OnLiveChange;
        _liveSubscribed = false;
    }

    private void OnLiveChange(IReadOnlyCollection<string> tables, IReadOnlyCollection<string> uids)
    {
        var session = _liveUid is not null && tables.Contains("TestSessions") && uids.Contains(_liveUid);
        var comments = tables.Contains("RecordComments");
        if (!session && !comments) return;
        WatchPost(() =>
        {
            if (IsClosed) return;
            if (session && IsWatching) ReloadForWatch();
            else if (comments) LoadTestComments();
        });
    }

    /// <summary>Shows the test as it is stored now, still read-only and still watching (the readings the junior saved since).</summary>
    internal void ReloadForWatch()
    {
        if (_sessionId is not { } id || TestManager.GetSession(id) is not { } fresh || IsReplaced) return;
        var who = fresh.Physicist ?? "the physicist";
        TestSessionEditorViewModel next;
        if (fresh.SuiteVersionId is not null && Olympus_2.Models.Testing.Suites.ReleaseManager.AssignmentFor(fresh) is { Resolved: not null } assignment)
            next = new TestSessionEditorViewModel(_dialog, Site, Unit, assignment.Resolved, fresh, true);
        else
            next = new TestSessionEditorViewModel(_dialog, Site, Unit, Protocol, fresh, true) { ProtocolProblem = ProtocolProblem };
        next.LiveScheduler = LiveScheduler;
        next.WatchPost = WatchPost;
        IsReplaced = true;
        FinishClosing();
        CloseForReplacement();
        if (fresh.Status == TestSession.Draft) next.StartWatching(who);
        else next.InfoMessage = $"{who} finished this test. It is no longer live.";
        Replaced?.Invoke(next);
    }

    /// <summary>Share live: stores the draft when what is entered changed since it was last stored here.</summary>
    internal void ShareDraftNow()
    {
        if (!ShareLive || !CanAutosave || IsClosed || _existing is { IsComplete: true }) return;
        var state = CurrentState();
        if (state == _sharedState || state == _savedState) return;
        if (Persist(TestSession.Draft))
        {
            _sharedState = CurrentState();
            BeginLive();
        }
    }
}
