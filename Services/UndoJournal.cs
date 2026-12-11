using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services;

/// <summary>
/// The undo journal (shared block #4): the actions the user could still take back, newest first, so a page's Undo button, a
/// keyboard Undo or the shell's undo history (SHL.12) can reach the last one after its toast has gone. Every action offered
/// through <see cref="UndoOffers.Offer"/> is recorded in <see cref="Shared"/>. Kept in memory for the session only; an action
/// that was taken back (or was too late) leaves the journal.
/// </summary>
public sealed class UndoJournal
{
    /// <summary>How many actions the journal keeps (the oldest falls off).</summary>
    public const int Capacity = 20;

    private readonly List<IUndoableAction> _entries = [];
    private readonly object _gate = new();

    /// <summary>The app's journal (<see cref="UndoOffers.Offer"/> writes to it).</summary>
    public static UndoJournal Shared { get; } = new();

    /// <summary>Raised after an action is recorded or leaves the journal.</summary>
    public event EventHandler? Changed;

    /// <summary>The actions that can still be taken back, newest first.</summary>
    public IReadOnlyList<IUndoableAction> Entries
    {
        get
        {
            lock (_gate) return _entries.ToList();
        }
    }

    /// <summary>The newest action, or null.</summary>
    public IUndoableAction? Last
    {
        get
        {
            lock (_gate) return _entries.Count == 0 ? null : _entries[0];
        }
    }

    /// <summary>Records an action as the newest one.</summary>
    public void Record(IUndoableAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_gate)
        {
            _entries.Remove(action);
            _entries.Insert(0, action);
            if (_entries.Count > Capacity) _entries.RemoveRange(Capacity, _entries.Count - Capacity);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Takes <paramref name="action"/> back and removes it from the journal. False when it was too late.</summary>
    public bool Undo(IUndoableAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_gate)
            if (!_entries.Remove(action)) return false;
        Changed?.Invoke(this, EventArgs.Empty);
        return action.Undo();
    }

    /// <summary>Takes the newest action back. False when there is none or it was too late.</summary>
    public bool UndoLast() => Last is { } last && Undo(last);

    /// <summary>Forgets every action (sign-out).</summary>
    public void Clear()
    {
        lock (_gate) _entries.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// One field set on many records at once, with Undo (shared block #4: bulk edit and undo; EQM.04 first, then Boards, Follow-ups,
/// Test Suites and Resources). The change fills <see cref="Before"/> with each changed record's earlier value as it writes;
/// <see cref="ToUndo"/> makes the action that writes them back in one go through the owner's restore (which audits it).
/// </summary>
/// <typeparam name="TKey">The record key (a database ID, a Uid).</typeparam>
public sealed class BulkEdit<TKey> where TKey : notnull
{
    /// <param name="title">What was changed ("Set test interval").</param>
    /// <param name="restore">Writes the earlier values back; returns how many records changed.</param>
    public BulkEdit(string title, Func<IReadOnlyDictionary<TKey, string?>, int> restore)
    {
        Title = title ?? throw new ArgumentNullException(nameof(title));
        _restore = restore ?? throw new ArgumentNullException(nameof(restore));
    }

    private readonly Func<IReadOnlyDictionary<TKey, string?>, int> _restore;

    public string Title { get; }

    /// <summary>Each changed record's earlier value; the change fills it (records left as they were are not in it).</summary>
    public Dictionary<TKey, string?> Before { get; } = new();

    /// <summary>The records the change changed.</summary>
    public int Count => Before.Count;

    /// <summary>Writes the earlier values back now (through the owner's restore); returns how many records changed back.</summary>
    public int Restore() => Before.Count == 0 ? 0 : _restore(new Dictionary<TKey, string?>(Before));

    /// <summary>
    /// The Undo of this change: <see cref="Restore"/> once, then <paramref name="after"/> (with the number of records changed
    /// back), for example to read the page again.
    /// </summary>
    public ReversibleAction ToUndo(string message, Action<int>? after = null) =>
        new(message, () =>
        {
            var restored = Restore();
            after?.Invoke(restored);
        }, $"{Title} was already undone.");
}
