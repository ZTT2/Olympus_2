using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A service engineer's answer as the follow-up's sheet shows it. Its texts are from outside and are shown as plain text only.</summary>
public sealed record EngineerAnswerRow(EngineerAnswer Answer, bool CanDecide)
{
    public string Heading => $"{Answer.Who} · {Answer.FixDay}";
    public string StateText => Answer.State switch { EngineerFixes.Accepted => "Accepted", EngineerFixes.Dismissed => "Dismissed", _ => "From outside, not checked" };
    public string Tone => Answer.State switch { EngineerFixes.Accepted => "Ok", EngineerFixes.Dismissed => "Neutral", _ => "Warn" };
    public string Work => Answer.WorkDone;
    public string? Parts => Answer.Parts;
    public bool HasParts => Parts is not null;
    public string? Asked => Answer.Problem is { } text ? $"You asked: {text}" : null;
    public bool HasFile => Answer.FileName is not null;

    public string Footer => $"Received {Answer.Received:g}" + (Answer.AskedBy is { } by ? $", asked by {by}" : "")
                            + (Answer.IsWaiting ? "" : $". {StateText} by {Answer.DecidedBy}" + (Answer.DecidedDate is { } at ? $" on {at.ToIsoDay()}" : "") + (Answer.Note is { } note ? $": {note}" : ""));
}

// Ask Service Engineer… on a follow-up (Q91): an expiring link, and the engineer's answers for the physicist to accept or dismiss.
public partial class FollowUpsViewModel
{
    private ExpiringLinkDialogs? _links;
    private int _answerRequest;

    internal ExpiringLinkDialogs Links => _links ??= new ExpiringLinkDialogs(Dialog, (m, ok) => NotifyUser("Follow-ups", m, ok));

    /// <summary>Tests: replaces opening the service report.</summary>
    internal Func<Control?, string, Task<bool>>? LaunchReport { get; set; }

    public ObservableCollection<EngineerAnswerRow> EngineerAnswerRows { get; } = new();

    [ObservableProperty] private bool _hasEngineerAnswers;

    public bool CanAskEngineer => CanChange && Selected is { Unit.id: not null };

    /// <summary>Opens the dialog that makes the link, with a first text from the finding.</summary>
    [RelayCommand]
    private Task AskEngineer() =>
        CanAskEngineer && Selected is { Issue.Id: var id }
            ? Links.StartAsync(() => Loader.Heavy(() => ExpiringLinkDialogs.ForFollowUp(ServiceDeskEmail.ForFollowUp(id), id)))
            : Task.CompletedTask;

    private async Task LoadEngineerAnswersAsync(IssueRow? row)
    {
        var request = ++_answerRequest;
        EngineerAnswerRows.Clear();
        HasEngineerAnswers = false;
        OnPropertyChanged(nameof(CanAskEngineer));
        if (row is null) return;
        var id = row.Issue.Id;
        List<EngineerAnswer>? answers = null;
        if (await AttemptAsync(async () => answers = await Loader.Heavy(() => EngineerAnswers.For(id))) is not null || request != _answerRequest || answers is null) return;
        foreach (var answer in answers) EngineerAnswerRows.Add(new EngineerAnswerRow(answer, answer.IsWaiting && CanEdit));
        HasEngineerAnswers = EngineerAnswerRows.Count > 0;
    }

    /// <summary>
    /// Opens the service report that came with an answer, only on this click. A picture is drawn again as a new JPEG first
    /// (<see cref="CleanPhoto"/>), so the file from outside itself is not given to another app.
    /// </summary>
    [RelayCommand]
    private async Task OpenServiceReport(EngineerAnswerRow? row)
    {
        if (row is null) return;
        string? path = null;
        if (await AttemptAsync(async () => path = await Loader.Heavy(() =>
            {
                var file = EngineerAnswers.FileOf(row.Answer);
                if (file is null || RecordAttachments.Data(file.Id) is not { } data) throw new InvalidOperationException("The service report is not on this computer yet. Sync now, then try again.");
                if (EngineerFixes.FileNameFor(data) is not { } name) throw new InvalidOperationException("The file is not a PDF, JPEG or PNG, so Olympus does not open it.");
                if (!name.EndsWith(".pdf", StringComparison.Ordinal)) (data, name) = CleanPhoto.Make(data, name);
                return RecordAttachments.WriteTemporaryCopy(file with { FileName = name }, data);
            }), "Could not open the service report.") is { } failure)
        {
            NotifyUser("Follow-ups", failure, false);
            return;
        }

        if (await LauncherService.OpenFileAsync(null, path!, LaunchReport) is not OpenFileResult.Opened)
            NotifyUser("Follow-ups", $"No app opened the service report. It is saved in {Path.GetDirectoryName(path)}.", false);
    }

    /// <summary>Accept…: writes the work into the unit's service log as a closed call, then offers Book Retest.</summary>
    [RelayCommand]
    private void AcceptEngineerAnswer(EngineerAnswerRow? row)
    {
        if (row is not { CanDecide: true } || Selected is not { Unit: { } unit } selected) return;
        var text = selected.ServiceCall is { IsOpen: true } call
            ? $"The work is added to the open service call with {call.Vendor}, and the call is closed."
            : $"The work is added to the unit's service log as a closed service call with {row.Answer.Vendor}.";
        text += !HasQcSource ? " The follow-up stays open until you resolve it." : " This follow-up came from a QC value: closing its service call resolves it.";
        Dialog.CreateDialog("Accept this answer?", text + " You can book the retest next.")
            .WithPrimaryButton("Accept", () =>
            {
                Dialog.Close(true);
                ServiceCall? saved = null;
                if (!Try("Follow-ups", () => saved = EngineerAnswers.Accept(row.Answer.Id, DateTime.Now), "Answer accepted into the service log", "Could not accept the answer.")) return;
                Reload(keepEdits: true);
                RetestOffer.Show(Dialog, unit, () => BookRetest(unit, saved));
            })
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Dismiss…: the answer stays readable, nothing is written in the service log.</summary>
    [RelayCommand]
    private void DismissEngineerAnswer(EngineerAnswerRow? row)
    {
        if (row is not { CanDecide: true }) return;
        UnitTabDialogs.Ensure<DecisionNoteView, DecisionNoteViewModel>(Dialog);
        Dialog.CreateDialog(new DecisionNoteViewModel(Dialog, "Dismiss the Answer", row.Heading, "Nothing is written in the service log. The answer stays on the follow-up, marked Dismissed.",
                "Dismiss", "Could not dismiss the answer.", note => EngineerAnswers.Dismiss(row.Answer.Id, note, DateTime.Now)) { NoteLabel = "Reason", NeedsNote = false })
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Follow-ups", "Answer dismissed");
                Reload(keepEdits: true);
            })
            .Dismissible().Show();
    }
}
