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
    private readonly Action<IUndoableAction>? _previousToast = UndoOffers.Toast;

    public PendingDeletesScope()
    {
        Deletes = new PendingDeletes(() => Now, tick: false);
        PendingDeletes.Current = Deletes;
        UndoOffers.Toast = action =>
        {
            Offers.Add(action);
            Toasts.Add((action is PendingDeleteUndo delete ? delete.Entry.Name : action.Message, action.Undo));
        };
    }

    /// <summary>Every Undo toast asked for (<see cref="UndoOffers"/>), deletes and other reversible actions.</summary>
    public List<IUndoableAction> Offers { get; } = [];

    /// <summary>The Undo toasts asked for: the record's name (a delete) or the message, and the toast's Undo button.</summary>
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
        UndoOffers.Toast = _previousToast;
    }
}
