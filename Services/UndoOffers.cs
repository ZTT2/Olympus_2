using System;
using System.Threading;

namespace Olympus_2.Services;

/// <summary>
/// Something the user just did that can be taken back (feedback kit, FND-05 / standard S7): the toast says
/// <see cref="Message"/> and offers Undo. A delete or held write that waits for its Undo time (<see cref="PendingDeletes"/>,
/// e.g. a client's Acknowledge or Withdraw, which cannot be reversed once saved) is one; an action that was made at once and
/// has an inverse (<see cref="ReversibleAction"/>, e.g. a status change) is the other.
/// </summary>
public interface IUndoableAction
{
    /// <summary>The toast's title: what was done ("Deleted unit XR-101", "Acknowledged the report").</summary>
    string Message { get; }

    /// <summary>What a late Undo says ("unit XR-101 was already deleted.").</summary>
    string TooLateMessage { get; }

    /// <summary>Takes the action back. False when it is too late (or it was taken back before): nothing changed.</summary>
    bool Undo();
}

/// <summary>
/// The one place an Undo toast is asked for (<see cref="Offer"/>). The main window sets <see cref="Toast"/> (so the toast
/// outlives the page it came from); a test sets its own to press Undo itself. Null: no toast (nothing is offered).
/// </summary>
public static class UndoOffers
{
    /// <summary>How long the Undo toast offers to take an action back.</summary>
    public static readonly TimeSpan UndoWindow = TimeSpan.FromSeconds(10);

    /// <summary>Shows the Undo toast for an action; set by the main window (the newest one).</summary>
    public static Action<IUndoableAction>? Toast { get; set; }

    /// <summary>
    /// Offers Undo for <paramref name="action"/> in a toast, when there is a window to show it, and records it in the undo journal
    /// (<see cref="UndoJournal.Shared"/>), so it can be taken back after the toast has gone.
    /// </summary>
    /// <param name="toast">Shows the toast in the window the action was made in, when that lies over the main window (the Site Map); null: <see cref="Toast"/>.</param>
    public static void Offer(IUndoableAction action, Action<IUndoableAction>? toast = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        UndoJournal.Shared.Record(action);
        (toast ?? Toast)?.Invoke(action);
    }
}

/// <summary>
/// An action that was made at once and can be reversed by running its inverse (<see cref="ViewModels.ViewModelBase"/>'s
/// <c>DoWithUndo</c>). Undo runs the inverse once; a second Undo is too late.
/// </summary>
public sealed class ReversibleAction : IUndoableAction
{
    private readonly Action _undo;
    private int _taken;

    /// <param name="message">What was done ("Acknowledged the report").</param>
    /// <param name="undo">Puts things back; it shows its own error when it fails.</param>
    /// <param name="tooLateMessage">What a second Undo says.</param>
    public ReversibleAction(string message, Action undo, string tooLateMessage = "It was already undone.")
    {
        Message = message ?? throw new ArgumentNullException(nameof(message));
        _undo = undo ?? throw new ArgumentNullException(nameof(undo));
        TooLateMessage = tooLateMessage;
    }

    public string Message { get; }

    public string TooLateMessage { get; }

    /// <summary>True once Undo has run.</summary>
    public bool IsUndone => Volatile.Read(ref _taken) == 1;

    public bool Undo()
    {
        if (Interlocked.Exchange(ref _taken, 1) == 1) return false;
        _undo();
        return true;
    }
}
