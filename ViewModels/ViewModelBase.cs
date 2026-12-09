using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Every page, dialog and child view model. Gives each one error path: <see cref="Loading"/> for reads (shown with
/// LoadErrorBanner) and <see cref="Attempt"/> / <see cref="Try"/> for actions (logged, then a plain message).
/// </summary>
public abstract class ViewModelBase : ObservableObject
{
    private const string DefaultFailure = "That didn't work. The details are in the log.";

    /// <summary>This view model's loads: running, failed (with a message) and Retry.</summary>
    public LoadState Loading { get; } = new();

    /// <summary>Where <see cref="NotifyUser"/> shows its toasts; a page returns its ToastManager. Null: no toasts.</summary>
    protected virtual ToastManager? Toasts => null;

    /// <summary>
    /// Shows a toast (a success toast unless <paramref name="success"/> is false); nothing when there is no
    /// <see cref="Toasts"/>. A child view model shown inside a page overrides this to hand the toast to the page.
    /// </summary>
    protected virtual void NotifyUser(string title, string message, bool success = true)
    {
        if (Toasts is not { } toasts) return;
        var toast = toasts.CreateToast(title).WithContent(message).DismissOnClick();
        if (success) toast.ShowSuccess();
        else toast.Show();
    }

    /// <summary>A failure toast with one button (for example "Show in folder") that runs <paramref name="action"/>; nothing when there is no <see cref="Toasts"/>.</summary>
    protected void NotifyUser(string title, string message, string actionLabel, Action action)
    {
        if (Toasts is not { } toasts) return;
        toasts.CreateToast(title).WithContent(message).DismissOnClick().WithAction(actionLabel, action).Show();
    }

    /// <summary>Runs an action: null when it worked, otherwise logs the error and returns the message to show.</summary>
    protected string? Attempt(Action action, string fallback = DefaultFailure)
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            action();
            return null;
        }
        catch (Exception e)
        {
            LogService.Error($"{GetType().Name}: {fallback}", e);
            return UserMessages.For(e, fallback);
        }
    }

    /// <summary>
    /// <see cref="Attempt"/> plus a toast titled <paramref name="title"/>: always on failure, and on success when
    /// <paramref name="success"/> gives the message. <paramref name="failure"/> is the sentence shown when the
    /// error has no message of its own ("Could not record the check."). True when the action worked.
    /// </summary>
    protected bool Try(string title, Action action, string? success = null, string? failure = null)
    {
        if (Attempt(action, failure ?? DefaultFailure) is { } message)
        {
            NotifyUser(title, message, success: false);
            return false;
        }

        if (success is not null) NotifyUser(title, success);
        return true;
    }

    /// <summary>
    /// Deletes with Undo (<see cref="PendingDeletes"/>): after the user has confirmed, the record waits
    /// <see cref="PendingDeletes.UndoWindow"/> before <paramref name="delete"/> runs, and the main window offers Undo meanwhile.
    /// <paramref name="reload"/> runs at once to hide the record (the page's reload leaves out pending ids), after an Undo to
    /// show it again, and after a delete that failed (its message shown as a toast titled <paramref name="title"/>).
    /// </summary>
    /// <param name="table">The record's table, as the page's reload filters by.</param>
    /// <param name="name">What the toast calls the record ("unit XR-101").</param>
    /// <param name="failure">The sentence shown when the delete fails without a message of its own.</param>
    /// <param name="deleted">Runs once the delete has been made (what else on the page depends on the record).</param>
    protected void DeleteWithUndo(string title, string table, long id, string name, Action delete, Action reload, string failure,
        Action? deleted = null)
    {
        ArgumentNullException.ThrowIfNull(reload);
        PendingDeletes.Current.Schedule(table, id, name,
            commit: () =>
            {
                if (Try(title, delete, failure: failure)) deleted?.Invoke();
                else reload();
            },
            restoreUi: reload);
        reload();
    }

    /// <summary>
    /// A reversible action with Undo (feedback kit, FND-05 / standard S7), for actions made at once that have an inverse
    /// (Acknowledge, Withdraw, a status change; a delete uses <see cref="DeleteWithUndo"/>). Runs <paramref name="action"/>
    /// (its failure shown as a toast titled <paramref name="title"/>); when it worked, runs <paramref name="reload"/> and the
    /// main window shows "<paramref name="done"/> · Undo" in place of a success toast. Undo runs <paramref name="undo"/> once
    /// (its failure shown the same way) and then <paramref name="reload"/>. True when the action worked.
    /// </summary>
    /// <param name="done">The toast: what was done, in the past tense ("Acknowledged the report").</param>
    /// <param name="failure">The sentence shown when the action fails without a message of its own.</param>
    /// <param name="undoFailure">The sentence shown when the undo fails without a message of its own.</param>
    protected bool DoWithUndo(string title, string done, Action action, Action undo, Action reload, string failure,
        string undoFailure = "Could not undo that.")
    {
        ArgumentNullException.ThrowIfNull(undo);
        ArgumentNullException.ThrowIfNull(reload);
        if (!Try(title, action, failure: failure)) return false;
        reload();
        UndoOffers.Offer(new ReversibleAction(done, () =>
        {
            Try(title, undo, failure: undoFailure);
            reload();
        }));
        return true;
    }

    /// <summary>
    /// <see cref="Attempt"/> for awaited work (a file picker, a report built on the thread pool). The continuation
    /// runs where the caller awaits it. A cancellation the user asked for is the action's own business: catch
    /// <see cref="OperationCanceledException"/> inside <paramref name="action"/> if it is not an error.
    /// </summary>
    protected async Task<string?> AttemptAsync(Func<Task> action, string fallback = DefaultFailure)
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            await action();
            return null;
        }
        catch (Exception e)
        {
            LogService.Error($"{GetType().Name}: {fallback}", e);
            return UserMessages.For(e, fallback);
        }
    }

    /// <summary><see cref="Try"/> for awaited work: <see cref="AttemptAsync"/> plus the toasts.</summary>
    protected async Task<bool> TryAsync(string title, Func<Task> action, string? success = null, string? failure = null)
    {
        if (await AttemptAsync(action, failure ?? DefaultFailure) is { } message)
        {
            NotifyUser(title, message, success: false);
            return false;
        }

        if (success is not null) NotifyUser(title, success);
        return true;
    }
}
