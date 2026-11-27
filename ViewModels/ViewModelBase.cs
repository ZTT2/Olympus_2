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

    /// <summary>True on the test designer screens: a failure shows only messages we wrote (<see cref="UserMessages.ForOwn"/>), never framework exception text.</summary>
    protected virtual bool ShowOnlyOwnMessages => false;

    private string MessageFor(Exception e, string fallback) =>
        ShowOnlyOwnMessages ? UserMessages.ForOwn(e, fallback) : UserMessages.For(e, fallback);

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
            return MessageFor(e, fallback);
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
            return MessageFor(e, fallback);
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
