using System;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Test autosave: while the testing dialog is open and can be edited, what is entered is written every few seconds (when it changed)
/// to an autosave file (<see cref="TestSessionRecovery"/>), never to the database. Saving, completing, closing on purpose and the
/// crash handler's draft delete it; opening the dialog again for that unit's new test or that test session offers what a file left
/// behind holds (<see cref="PendingRecovery"/>, <see cref="Recover"/>). Read-only, signed and trial-run sessions never autosave.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The timer the autosave runs on; the app supplies a dispatcher timer. Null (the tests): no automatic autosave.</summary>
    public static Func<IDraftTimer?>? AutosaveTimerFactory { get; set; }

    /// <summary>How often the dialog looks for changes to autosave: 5 seconds.</summary>
    public static TimeSpan AutosaveInterval { get; } = TimeSpan.FromSeconds(5);

    private IDraftTimer? _autosaveTimer;

    /// <summary>What was entered when the autosave last looked (written, or found equal to what is saved).</summary>
    private string? _autosavedState;

    /// <summary>The autosave file this dialog wrote, or the one it was recovered from; null when there is none.</summary>
    private string? _autosavePath;

    /// <summary>Where the autosave files are kept. Tests point it at a throw-away folder.</summary>
    internal TestSessionRecovery Recovery { get; set; } = TestSessionRecovery.ForApp();

    /// <summary>The clock of the autosave (UTC); tests set it.</summary>
    internal Func<DateTime> AutosaveClock { get; set; } = () => DateTime.UtcNow;

    /// <summary>True when what is entered here is autosaved: an editable, unsigned test session of a saved unit, not a trial run.</summary>
    public bool CanAutosave => CanEdit && !IsSigned && !IsTrial && Unit.id is not null;

    /// <summary>"Autosaved 14:32" in the footer after an autosave; empty before the first one or once the test is saved.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasAutosaveText))]
    private string _autosaveText = string.Empty;

    public bool HasAutosaveText => AutosaveText.Length > 0;

    /// <summary>
    /// The end of both constructors: nothing is autosaved until something changes; the timer starts when the dialog can autosave.
    /// Then the account's Report preview and focus mode choices are applied.
    /// </summary>
    private void InitAutosave()
    {
        _autosavedState = _savedState;
        if (CanAutosave && AutosaveTimerFactory?.Invoke() is { } timer) UseAutosaveTimer(timer);
        InitReportPreview();
        InitFocusMode();
    }

    /// <summary>Runs the autosave on <paramref name="timer"/> (the constructor's, from <see cref="AutosaveTimerFactory"/>; tests pass a fake).</summary>
    internal void UseAutosaveTimer(IDraftTimer timer)
    {
        if (!CanAutosave) return;
        StopAutosave();
        _autosaveTimer = timer;
        _autosaveTimer.Tick += AutosaveTick;
        _autosaveTimer.Start(AutosaveInterval);
    }

    private void AutosaveTick() => Autosave();

    private void StopAutosave()
    {
        if (_autosaveTimer is null) return;
        _autosaveTimer.Stop();
        _autosaveTimer.Tick -= AutosaveTick;
        _autosaveTimer = null;
    }

    /// <summary>The autosave file of this account's work on this unit's test session (null id: a test not saved yet).</summary>
    private string RecoveryPath(int? sessionId) => Recovery.PathFor(GlobalConfig.currentUser?.UserId ?? 0, Unit.id ?? 0, sessionId);

    /// <summary>
    /// Writes what is entered to the autosave file when it changed since the last look; when it is back to what is saved, the file
    /// goes. Returns true when a file was written. A file that can't be written is logged and tried again at the next look.
    /// </summary>
    internal bool Autosave()
    {
        if (!CanAutosave || IsClosed) return false;
        ShareDraftNow();   // B4.20: with Share live the draft is saved to the database as well, so it syncs
        var state = CurrentState();
        if (state == _autosavedState) return false;
        _autosavedState = state;
        if (state == _savedState)
        {
            ClearRecovery();
            return false;
        }

        var path = RecoveryPath(_sessionId);
        var now = AutosaveClock();
        if (TestSessionRecovery.TryWrite(path, BuildSession(_existing?.Status ?? TestSession.Draft), now) is { } error)
        {
            LogService.Warn("Could not autosave the test.", error);
            _autosavedState = null;   // tried again at the next look
            return false;
        }

        if (_autosavePath is not null && _autosavePath != path) TestSessionRecovery.Delete(_autosavePath);
        _autosavePath = path;
        AutosaveText = "Autosaved " + now.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
        return true;
    }

    /// <summary>Deletes this dialog's autosave files: the test was saved, or closed on purpose.</summary>
    private void ClearRecovery()
    {
        if (_autosavePath is not null) TestSessionRecovery.Delete(_autosavePath);
        _autosavePath = null;
        AutosaveText = string.Empty;
        if (Unit.id is null || IsTrial || IsReadOnly) return;
        TestSessionRecovery.Delete(RecoveryPath(_sessionId));
        if (_existing is null) TestSessionRecovery.Delete(RecoveryPath(null));   // a new test, since saved under its id
    }

    /// <summary>
    /// The autosaved work this dialog could take back: the file of this unit's new test or of this test session, when it is newer
    /// than the stored test session. Null when there is none (a file older than the stored session is deleted).
    /// </summary>
    internal RecoveredSession? PendingRecovery()
    {
        if (!CanAutosave) return null;
        var path = RecoveryPath(_sessionId);
        if (TestSessionRecovery.Read(path) is not { } found) return null;
        if (found.Session.UnitId != Unit.id || _existing?.ModifiedDate is { } modified && AsUtc(modified) >= found.SavedAtUtc)
        {
            TestSessionRecovery.Delete(path);   // saved since (here or on another computer): the file is out of date
            return null;
        }

        return found;
    }

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => value.ToUniversalTime(),
        DateTimeKind.Utc => value,
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)   // stored from DateTime.UtcNow
    };

    /// <summary>Recover: a new dialog on what <paramref name="recovered"/> holds, in place of this one (which is closed, never shown).</summary>
    internal TestSessionEditorViewModel Recover(RecoveredSession recovered)
    {
        var session = recovered.Session;
        TestSessionEditorViewModel next;
        if (_suite is not null)
        {
            // The suite version the readings were entered on; the one this dialog resolved when it can't be read.
            var resolved = session.SuiteVersionId is not null && ReleaseManager.AssignmentFor(session) is { Resolved: { } stamped } ? stamped : _suite;
            next = new TestSessionEditorViewModel(_dialog, Site, Unit, resolved, session, mode: Mode);
        }
        else
            // The protocol path (no suite) reads the recovered entries as a stored session; it is saved as new while it has no id.
            next = new TestSessionEditorViewModel(_dialog, Site, Unit, Protocol, session) { ProtocolProblem = ProtocolProblem };

        next.Recovery = Recovery;
        next.AutosaveClock = AutosaveClock;
        next._savedState = _savedState;   // what is stored: the recovered changes are unsaved until Save Draft or Complete
        next._autosavePath = RecoveryPath(_sessionId);
        next.InfoMessage = $"Recovered the changes autosaved on {recovered.SavedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}. " +
                           "Save Draft or Complete to keep them.";
        FinishClosing();
        return next;
    }

    /// <summary>Discard: deletes the autosaved work this dialog was offered.</summary>
    internal void DiscardRecovery() => TestSessionRecovery.Delete(RecoveryPath(_sessionId));
}
