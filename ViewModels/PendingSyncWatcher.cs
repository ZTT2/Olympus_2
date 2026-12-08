using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Threading;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// A page's view of the Not synced badges: the current <see cref="PendingSyncChanges"/> snapshot of the page's tables. The page
/// reads one with <see cref="Load"/> in its own background load (so after each save, which reloads the page) and shows it with
/// <see cref="Use"/>; when <see cref="PendingSyncChanges.Changed"/> says a sync run finished, the watcher reads one itself (on
/// the thread that raised it) and calls the page's <c>changed</c> action on the UI thread, once per burst. Listens through a
/// weak handler, so a page left without <see cref="Dispose"/> is not kept alive. Holds no reference to the page beyond its
/// action (D52).
/// </summary>
public sealed class PendingSyncWatcher : IDisposable
{
    private readonly Action _changed;
    private readonly IReadOnlyList<string> _tables;
    private readonly Func<PendingSyncChanges> _read;
    private readonly Action<Action> _post;
    private readonly Action _handler;
    private int _queued;
    private bool _disposed;

    /// <param name="changed">Shows the badges again from <see cref="Current"/> (on the UI thread).</param>
    /// <param name="tables">The record tables whose badges the page shows; read ahead with each snapshot.</param>
    /// <param name="read">Reads a snapshot; tests pass their own.</param>
    /// <param name="post">Runs an action on the UI thread; tests run it at once.</param>
    public PendingSyncWatcher(Action changed, IReadOnlyList<string> tables, Func<PendingSyncChanges>? read = null,
        Action<Action>? post = null)
    {
        _changed = changed;
        _tables = tables;
        _read = read ?? PendingSyncChanges.Read;
        _post = post ?? (action => Dispatcher.UIThread.Post(action));
        var weak = new WeakReference<PendingSyncWatcher>(this);
        Action? handler = null;
        handler = () =>
        {
            if (weak.TryGetTarget(out var watcher)) watcher.OnChanged();
            else PendingSyncChanges.Changed -= handler;
        };
        _handler = handler;
        PendingSyncChanges.Changed += _handler;
    }

    /// <summary>What is pending now; <see cref="PendingSyncChanges.None"/> until the first <see cref="Use"/>.</summary>
    public PendingSyncChanges Current { get; private set; } = PendingSyncChanges.None;

    /// <summary>Reads a snapshot with the page's tables read ahead; safe off the UI thread (a page's background load).</summary>
    public PendingSyncChanges Load() => _read().Preload(_tables);

    /// <summary>Shows <paramref name="snapshot"/> (on the UI thread, before the page builds its rows).</summary>
    public void Use(PendingSyncChanges snapshot) => Current = snapshot;

    /// <summary><see cref="Load"/> and <see cref="Use"/> at once, for a page that loads on the UI thread.</summary>
    public PendingSyncChanges Refresh() => Current = Load();

    /// <summary>True when the record of <paramref name="table"/> with this local id shows the badge.</summary>
    public bool IsPending(string table, long? id) => Current.IsPending(table, id);

    public void Dispose()
    {
        _disposed = true;
        PendingSyncChanges.Changed -= _handler;
    }

    private void OnChanged()
    {
        if (_disposed || Interlocked.Exchange(ref _queued, 1) == 1) return;
        var snapshot = Load();
        _post(() =>
        {
            Interlocked.Exchange(ref _queued, 0);
            if (_disposed) return;
            var wasActive = Current.IsActive;
            Current = snapshot;
            if (wasActive || snapshot.IsActive) _changed();
        });
    }
}
