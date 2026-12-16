using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Threading;

namespace Olympus_2.Services;

/// <summary>
/// Undo for deletes (deferred delete): after the user confirms a delete, the page hides the record at once and hands the
/// real delete to <see cref="Schedule"/>. The delete runs (with its audit row and sync tombstone, through the manager's own
/// Delete) when the <see cref="UndoWindow"/> has passed, when the user leaves the page or signs out, or when the app
/// closes (<see cref="FlushAll"/>). <see cref="Undo"/> before then drops it and shows the record again. After a crash the
/// delete never happened, which is safe. One instance for the app (<see cref="Current"/>), used on the UI thread only;
/// a test makes its own with a fake clock and calls <see cref="Expire"/>.
/// <para>
/// A held write uses the same queue (CDB-09): a write the account could not reverse once saved (a client's Acknowledge or
/// Withdraw, whose inverse the sync rules refuse) waits here instead of a delete. The caller passes <c>done</c> for the toast
/// ("Acknowledged the report") and shows the record as done while <see cref="IsPending"/> says the write waits.
/// </para>
/// </summary>
public sealed class PendingDeletes
{
    /// <summary>How long the Undo toast offers to take a delete back (the feedback kit's <see cref="UndoOffers.UndoWindow"/>).</summary>
    public static TimeSpan UndoWindow => UndoOffers.UndoWindow;

    private readonly Func<DateTime> _clock;
    private readonly bool _tick;
    private DispatcherTimer? _timer;   // made on the first delete, on the UI thread
    private readonly List<PendingDelete> _pending = [];
    private readonly Lock _lock = new();   // a page's read may filter on the thread pool (Loader.RunInline = false)

    /// <param name="clock">The time now (UTC).</param>
    /// <param name="tick">True in the app: a UI-thread timer calls <see cref="Expire"/> while deletes are waiting.</param>
    public PendingDeletes(Func<DateTime> clock, bool tick)
    {
        _clock = clock;
        _tick = tick;
    }

    /// <summary>The app's pending deletes.</summary>
    public static PendingDeletes Current { get; set; } = new(() => DateTime.UtcNow, tick: true);

    /// <summary>How many deletes are waiting.</summary>
    public int Count
    {
        get
        {
            lock (_lock) return _pending.Count;
        }
    }

    /// <summary>
    /// Schedules a delete. The caller has already hidden the record (or hides it right after, by reloading: a reload leaves
    /// out every id <see cref="IsPending"/> names). <paramref name="commit"/> runs the real delete and shows its own error
    /// (and shows the record again when it fails); <paramref name="restoreUi"/> shows the record again after an Undo.
    /// </summary>
    /// <param name="table">The record's table, as the reload filters by (<c>"Units"</c>).</param>
    /// <param name="id">The record's id in that table.</param>
    /// <param name="name">What the toast calls the record ("unit XR-101").</param>
    /// <param name="done">
    /// For a held write (not a delete): the toast's text, in the past tense ("Acknowledged the report"). Null: "Deleted
    /// <paramref name="name"/>".
    /// </param>
    public PendingDelete Schedule(string table, long id, string name, Action commit, Action restoreUi, string? done = null)
    {
        ArgumentNullException.ThrowIfNull(commit);
        ArgumentNullException.ThrowIfNull(restoreUi);
        var entry = new PendingDelete(table, id, name, _clock() + UndoWindow, commit, restoreUi, done);
        lock (_lock) _pending.Add(entry);
        if (_tick)
        {
            if (_timer is null)
            {
                _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                _timer.Tick += (_, _) => Expire();
            }

            _timer.Start();
        }

        UndoOffers.Offer(new PendingDeleteUndo(this, entry));   // "Deleted <name> · Undo" (or done), from the main window
        return entry;
    }

    /// <summary>True while a delete of the record waits; a page's reload leaves such a record out.</summary>
    public bool IsPending(string table, long? id) => id is { } value && PendingIds(table).Contains(value);

    /// <summary><paramref name="items"/> without the records of <paramref name="table"/> whose delete is waiting.</summary>
    public IEnumerable<T> Visible<T>(IEnumerable<T> items, string table, Func<T, long?> id)
    {
        var hidden = PendingIds(table);
        return hidden.Count == 0 ? items : items.Where(item => id(item) is not { } value || !hidden.Contains(value));
    }

    private HashSet<long> PendingIds(string table)
    {
        lock (_lock) return _pending.Where(p => string.Equals(p.Table, table, StringComparison.Ordinal)).Select(p => p.Id).ToHashSet();
    }

    /// <summary>
    /// Takes the delete back and shows the record again. False when it is too late (the delete already ran) or it was
    /// taken back before.
    /// </summary>
    public bool Undo(PendingDelete entry)
    {
        if (!Take(entry)) return false;
        entry.RestoreUi();
        return true;
    }

    /// <summary>Runs every delete whose Undo time has passed, oldest first.</summary>
    public void Expire()
    {
        var now = _clock();
        List<PendingDelete> due;
        lock (_lock) due = _pending.Where(p => p.Due <= now).ToList();
        Run(due);
    }

    /// <summary>Runs every waiting delete now: the user leaves the page, signs out or closes the app.</summary>
    public void FlushAll()
    {
        List<PendingDelete> all;
        lock (_lock) all = _pending.ToList();
        Run(all);
    }

    /// <summary>Runs the waiting write of one record now (another write needs it first); nothing when none waits.</summary>
    public void RunNow(string table, long id)
    {
        List<PendingDelete> its;
        lock (_lock) its = _pending.Where(p => p.Table == table && p.Id == id).ToList();
        Run(its);
    }

    private void Run(List<PendingDelete> due)
    {
        // Each leaves the list before it runs, so a commit that reloads its page no longer filters the record out, and
        // an Undo pressed afterwards finds nothing to take back.
        foreach (var entry in due)
            if (Take(entry)) entry.Commit();
    }

    /// <summary>Takes the entry off the list (false when it was no longer on it); the timer stops once none is left.</summary>
    private bool Take(PendingDelete entry)
    {
        bool empty;
        lock (_lock)
        {
            if (!_pending.Remove(entry)) return false;
            empty = _pending.Count == 0;
        }

        if (empty) _timer?.Stop();
        return true;
    }
}

/// <summary>
/// One delete (or held write, when <paramref name="Done"/> is set) waiting for its Undo time to pass (<see cref="PendingDeletes"/>).
/// </summary>
public sealed record PendingDelete(string Table, long Id, string Name, DateTime Due, Action Commit, Action RestoreUi, string? Done = null);

/// <summary>The Undo toast's view of a waiting delete (<see cref="UndoOffers"/>): Undo takes it back while it waits.</summary>
public sealed class PendingDeleteUndo(PendingDeletes owner, PendingDelete entry) : IUndoableAction
{
    /// <summary>The waiting delete.</summary>
    public PendingDelete Entry { get; } = entry;

    public string Message => Entry.Done ?? $"Deleted {Entry.Name}";

    public string TooLateMessage => Entry.Done is null ? $"{Entry.Name} was already deleted." : $"{Entry.Name} was already saved.";

    public bool Undo() => owner.Undo(Entry);
}
