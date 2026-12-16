using System;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The steps of Email Service Desk… (Q90), shared by the Test Results tab and the Follow-ups page: reads the source, shows the dialog,
/// opens the draft in the mail app, then asks "Did you send it?". Yes logs the service call; No leaves the service log as it is. An email
/// queued with Send later is logged as queued, and as sent only after the sync service sent it (<see cref="ServiceDeskEmail.SettleQueued"/>).
/// </summary>
public sealed class ServiceDeskEmailing : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string, bool> _say;
    private readonly Action _changed;

    /// <param name="dialog">Where the dialog and the question open.</param>
    /// <param name="say">Shows a message; true for a success.</param>
    /// <param name="changed">Called after a service call was logged or the address was kept.</param>
    public ServiceDeskEmailing(DialogManager dialog, Action<string, bool> say, Action changed)
    {
        _dialog = dialog;
        _say = say;
        _changed = changed;
        UnitTabDialogs.Ensure<ServiceDeskEmailView, ServiceDeskEmailViewModel>(dialog);
    }

    protected override void NotifyUser(string title, string message, bool success = true) => _say(message, success);

    /// <summary>Tests: replaces opening the mail app.</summary>
    internal Func<Control?, string, Task<bool>>? Launch { get; set; }

    /// <summary>Tests: the email draft written last.</summary>
    internal string? LastDraftPath { get; private set; }

    /// <summary>Tests: the dialog while it is open.</summary>
    internal ServiceDeskEmailViewModel? Composer { get; private set; }

    /// <summary>Tests: the Yes of the open "Did you send it?" question; null when none is open.</summary>
    internal Action? PendingYes { get; private set; }

    /// <summary>Reads the source off the UI thread (it also rewrites the photos), then opens the dialog.</summary>
    public async Task StartAsync(Control? anchor, Func<ServiceDeskSource> read)
    {
        ServiceDeskSource? source = null;
        if (await AttemptAsync(async () => source = await Loader.Heavy(read), "Could not draft the email.") is { } failure)
        {
            _say(failure, false);
            return;
        }

        var compose = new ServiceDeskEmailViewModel(_dialog, source!);
        Composer = compose;
        _dialog.CreateDialog(compose)
            .WithSuccessCallback(closed =>
            {
                Composer = null;
                if (compose.Result is { } choice) _ = FinishAsync(anchor, source!, choice);
            })
            .WithCancelCallback(() => Composer = null)
            .Dismissible()
            .Show();
    }

    private async Task FinishAsync(Control? anchor, ServiceDeskSource source, ServiceDeskChoice choice)
    {
        if (choice.KeepsAddress)
        {
            if (Attempt(() => ServiceDeskEmail.KeepAddress(source.Unit.id!.Value, choice.Vendor, choice.Address), "Could not keep the address.") is { } notKept) _say(notKept, false);
            else _changed();
        }

        if (choice.QueuedFor is { } at)
        {
            var queued = string.Empty;
            if (!choice.LogsCall) _say($"The email is queued for {at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}", true);
            else if (Attempt(() => queued = ServiceDeskEmail.QueuedText(choice.QueuedId, choice.Address, at), "Could not log the service call.") is { } unread) _say(unread, false);
            else Log(source, choice, queued);
            return;
        }

        string? path = null;
        if (Attempt(() => path = EmailDraftFile.Write(choice.Draft), "Could not write the email.") is { } failure)
        {
            _say(failure, false);
            return;
        }

        LastDraftPath = path;
        if (!await LauncherService.OpenEmailDraftAsync(anchor, path!, Launch))
            _say($"Could not open the mail app. The email is saved as {path}: open it from there.", false);
        if (choice.LogsCall) AskSent(source, choice);
    }

    private void AskSent(ServiceDeskSource source, ServiceDeskChoice choice)
    {
        PendingYes = () =>
        {
            PendingYes = null;
            Log(source, choice, $"Emailed {choice.Address} on {DateTime.Today.ToIsoDay()}");
        };
        var yes = PendingYes;
        _dialog.CreateDialog("Did you send it?", $"Yes logs a service call with {choice.Vendor} on this unit. No leaves the service log as it is.")
            .WithPrimaryButton("Yes, Log Service Call", () =>
            {
                _dialog.Close(true);
                yes();
            })
            .WithCancelButton("No", () =>
            {
                PendingYes = null;
                _dialog.Close(false);
            })
            .Dismissible()
            .Show();
    }

    private void Log(ServiceDeskSource source, ServiceDeskChoice choice, string how)
    {
        if (Attempt(() => ServiceDeskEmail.Log(source, choice.Findings, choice.Vendor, how, DateTime.Now), "Could not log the service call.") is { } failure)
        {
            _say(failure, false);
            return;
        }

        _say("Service call logged", true);
        _changed();
    }
}
