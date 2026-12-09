using Olympus_2.Services;

namespace Olympus_2.Tests.TestSupport;

/// <summary>
/// The app's <see cref="PendingDeletes.Current"/> replaced, for one test, by deletes on a fake clock that never tick by
/// themselves: <see cref="Advance"/> moves the clock and runs the deletes that are due. Dispose puts the old one back, so no
/// delete scheduled in a test runs later against another test's database.
/// </summary>
internal sealed class PendingDeletesScope : IDisposable
{
    private readonly PendingDeletes _previous = PendingDeletes.Current;
    private readonly Action<PendingDelete, Func<bool>>? _previousToast = PendingDeletes.UndoToast;

    public PendingDeletesScope()
    {
        Deletes = new PendingDeletes(() => Now, tick: false);
        PendingDeletes.Current = Deletes;
        PendingDeletes.UndoToast = (entry, undo) => Toasts.Add((entry.Name, undo));
    }

    /// <summary>The Undo toasts asked for: the record's name and the toast's Undo button.</summary>
    public List<(string Name, Func<bool> Undo)> Toasts { get; } = [];

    public DateTime Now { get; private set; } = new(2026, 12, 9, 9, 0, 0, DateTimeKind.Utc);

    public PendingDeletes Deletes { get; }

    /// <summary>Moves the clock on and runs every delete whose Undo time has passed.</summary>
    public void Advance(TimeSpan by)
    {
        Now += by;
        Deletes.Expire();
    }

    public void Dispose()
    {
        PendingDeletes.Current = _previous;
        PendingDeletes.UndoToast = _previousToast;
    }
}
