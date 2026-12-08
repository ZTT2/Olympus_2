using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The steps after the Email Report dialog, shared by the Test Results tab and the site visit plan: writes the email draft
/// (<see cref="EmailDraftFile"/>), opens it in the mail app (<see cref="LauncherService.OpenEmailDraftAsync"/>), then asks
/// "Did you send it?". Yes marks every report in the email sent today (<see cref="BulkSign.MarkSentAll"/>); No leaves them.
/// </summary>
public sealed class ReportEmailSending : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string, bool> _say;
    private readonly Action _changed;

    /// <param name="dialog">Where the question opens.</param>
    /// <param name="say">Shows a message (a toast on the Test Results tab, the plan's message on the visit plan); true for a success.</param>
    /// <param name="changed">Called after reports were marked sent.</param>
    public ReportEmailSending(DialogManager dialog, Action<string, bool> say, Action changed)
    {
        _dialog = dialog;
        _say = say;
        _changed = changed;
    }

    protected override void NotifyUser(string title, string message, bool success = true) => _say(message, success);

    /// <summary>Tests: replaces opening the mail app.</summary>
    internal Func<Control?, string, Task<bool>>? Launch { get; set; }

    /// <summary>Tests: the email draft written last.</summary>
    internal string? LastDraftPath { get; private set; }

    /// <summary>Tests: the Yes of the open "Did you send it?" question; null when none is open.</summary>
    internal Action? PendingYes { get; private set; }

    /// <summary>Writes and opens the draft, then asks whether it was sent. A mail app that does not open leaves the file and says where it is.</summary>
    public async Task OpenAsync(Control? anchor, EmailDraft draft, IReadOnlyList<int> sessionIds)
    {
        string? path = null;
        if (Attempt(() => path = EmailDraftFile.Write(draft), "Could not write the email.") is { } failure)
        {
            _say(failure, false);
            return;
        }

        LastDraftPath = path;
        if (!await LauncherService.OpenEmailDraftAsync(anchor, path!, Launch))
            _say($"Could not open the mail app. The email is saved as {path}: open it from there.", false);
        AskSent(sessionIds);
    }

    private void AskSent(IReadOnlyList<int> sessionIds)
    {
        PendingYes = () =>
        {
            PendingYes = null;
            MarkSent(sessionIds);
        };
        var yes = PendingYes;
        _dialog.CreateDialog("Did you send it?",
                $"When the email with {sessionIds.Count.Plural("report")} has gone, Yes records today as the date each report was sent. No leaves them as they are.")
            .WithPrimaryButton("Yes, Mark Sent", () =>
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

    /// <summary>Records today as the sent date of every report in the email (each its own transaction and audit entry).</summary>
    internal void MarkSent(IReadOnlyList<int> sessionIds)
    {
        IReadOnlyList<BulkOutcome> outcomes = Array.Empty<BulkOutcome>();
        if (Attempt(() => outcomes = BulkSign.MarkSentAll(sessionIds, DateTime.Today), "Could not mark the reports as sent.") is { } failure)
        {
            _say(failure, false);
            return;
        }

        var failed = outcomes.Count(o => !o.Succeeded);
        _say(failed == 0
            ? $"{outcomes.Count.Plural("report")} marked as sent"
            : $"{(outcomes.Count - failed).Plural("report")} marked as sent; {failed} could not be (the details are in the log)", failed == 0);
        if (outcomes.Any(o => o.Succeeded)) _changed();
    }
}
