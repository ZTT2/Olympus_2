using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The timer the autosave of a <see cref="DraftEditorViewModel{T}"/> runs on. The page (view layer) supplies one backed by a
/// dispatcher timer; tests inject a fake that they tick by hand.
/// </summary>
public interface IDraftTimer
{
    /// <summary>Raised each time the interval has elapsed.</summary>
    event Action Tick;

    /// <summary>Starts (or restarts) the timer with the given interval.</summary>
    void Start(TimeSpan interval);

    /// <summary>Stops the timer.</summary>
    void Stop();
}

/// <summary>
/// The shared draft editing core of the test designer: it holds the working copy of a draft, tracks whether it has unsaved
/// changes, offers Undo and Redo on a stack of serialised snapshots (100 deep; edits within one second in the same field are one
/// entry) and saves the draft every 2 minutes while it is dirty. It knows nothing about test suites, so report templates reuse it.
/// The owner changes <see cref="Working"/> and then calls <see cref="Edited"/>.
/// </summary>
/// <typeparam name="T">The type of the working copy.</typeparam>
public sealed class DraftEditorViewModel<T> : ObservableObject where T : class
{
    private readonly Func<T, string> _snapshot;
    private readonly Func<string, T> _restore;
    private readonly Func<T, string?> _save;
    private readonly Func<DateTime> _clock;
    private readonly IDraftTimer? _timer;
    private readonly List<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private string _current;
    private string? _lastField;
    private DateTime _lastEditAt;
    private bool _timerRunning;
    private T _working;
    private bool _isDirty;
    private string _saveError = "";

    /// <summary>The largest number of Undo steps kept; the oldest are dropped.</summary>
    public const int MaxUndo = 100;

    /// <summary>How long the working copy may stay dirty before it is saved automatically: 2 minutes.</summary>
    public static TimeSpan AutosaveInterval { get; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Creates the editor around a working copy.
    /// </summary>
    /// <param name="working">The working copy as loaded.</param>
    /// <param name="snapshot">Turns a working copy into a serialised string (the owner supplies JSON).</param>
    /// <param name="restore">Builds a new working copy from a snapshot.</param>
    /// <param name="save">Saves the working copy; returns null when saved or an error message when not.</param>
    /// <param name="clock">The clock used for coalescing edits; defaults to <see cref="DateTime.UtcNow"/>.</param>
    /// <param name="timer">
    /// The timer the autosave runs on. When null there is no autosave (the editor holds no Avalonia type, so the page injects a
    /// dispatcher-backed timer); <see cref="Flush"/> still works.
    /// </param>
    public DraftEditorViewModel(T working, Func<T, string> snapshot, Func<string, T> restore, Func<T, string?> save,
        Func<DateTime>? clock = null, IDraftTimer? timer = null)
    {
        _working = working;
        _snapshot = snapshot;
        _restore = restore;
        _save = save;
        _clock = clock ?? (() => DateTime.UtcNow);
        _current = snapshot(working);
        _timer = timer;
        if (_timer != null)
            _timer.Tick += OnTick;
    }

    /// <summary>The working copy; it is a new object after <see cref="Undo"/> or <see cref="Redo"/>.</summary>
    public T Working
    {
        get => _working;
        private set => SetProperty(ref _working, value);
    }

    /// <summary>True while the working copy has changes that are not saved.</summary>
    public bool IsDirty
    {
        get => _isDirty;
        private set => SetProperty(ref _isDirty, value);
    }

    /// <summary>True when there is an edit to undo.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>True when there is an undone edit to redo.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>The message of the last failed save; empty when there is none.</summary>
    public string SaveError
    {
        get => _saveError;
        private set => SetProperty(ref _saveError, value);
    }

    /// <summary>Raised after <see cref="Undo"/> or <see cref="Redo"/> replaced <see cref="Working"/>.</summary>
    public event EventHandler? Restored;

    /// <summary>
    /// The owner calls this after every change to <see cref="Working"/>. A change in the same <paramref name="field"/> within one
    /// second of the last one joins the same Undo entry; a null field never joins. A call that changes nothing is ignored.
    /// </summary>
    public void Edited(string? field = null)
    {
        var now = _clock();
        var s = _snapshot(Working);
        if (s == _current)
            return;

        var coalesce = field != null && field == _lastField && now - _lastEditAt < TimeSpan.FromSeconds(1);
        if (!coalesce)
        {
            _undo.Add(_current);
            if (_undo.Count > MaxUndo)
                _undo.RemoveAt(0);
        }

        _current = s;
        _redo.Clear();
        _lastField = field;
        _lastEditAt = now;
        IsDirty = true;
        SaveError = "";
        StartTimer();
        RaiseUndoRedo();
    }

    /// <summary>Goes back to the previous snapshot; does nothing when there is none.</summary>
    public void Undo()
    {
        if (_undo.Count == 0)
            return;
        _redo.Push(_current);
        _current = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        AfterRestore();
    }

    /// <summary>Reapplies the snapshot that <see cref="Undo"/> left; does nothing when there is none.</summary>
    public void Redo()
    {
        if (_redo.Count == 0)
            return;
        _undo.Add(_current);
        if (_undo.Count > MaxUndo)
            _undo.RemoveAt(0);
        _current = _redo.Pop();
        AfterRestore();
    }

    /// <summary>
    /// Saves the working copy when it is dirty. Returns true when it is clean afterwards; false when the save returned an error
    /// message or threw (then <see cref="SaveError"/> is set and the copy stays dirty).
    /// </summary>
    public bool Flush()
    {
        if (!IsDirty)
            return true;

        string? error;
        try
        {
            error = _save(Working);
        }
        catch (Exception ex)
        {
            LogService.Warn("Draft save failed", ex);
            error = string.IsNullOrEmpty(ex.Message) ? "The draft could not be saved." : ex.Message;
        }

        if (error != null)
        {
            SaveError = error;
            return false;
        }

        IsDirty = false;
        SaveError = "";
        StopTimer();
        return true;
    }

    /// <summary>Stops the autosave timer; the owner calls it when it is disposed.</summary>
    public void Stop()
    {
        StopTimer();
        if (_timer != null)
            _timer.Tick -= OnTick;
    }

    private void AfterRestore()
    {
        Working = _restore(_current);
        _lastField = null;
        IsDirty = true;
        StartTimer();
        RaiseUndoRedo();
        Restored?.Invoke(this, EventArgs.Empty);
    }

    private void OnTick()
    {
        if (IsDirty)
            Flush();
        else
            StopTimer();
    }

    private void StartTimer()
    {
        if (_timer == null || _timerRunning)
            return;
        _timerRunning = true;
        _timer.Start(AutosaveInterval);
    }

    private void StopTimer()
    {
        if (_timer == null || !_timerRunning)
            return;
        _timerRunning = false;
        _timer.Stop();
    }

    private void RaiseUndoRedo()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }
}
