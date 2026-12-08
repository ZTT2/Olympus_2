using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Request a Visit / Request a Retest (#41, D305), from the Client Report Viewer: the site (and, for a retest, the unit), the
/// preferred dates and a note. Only a client account of the site can send it (<see cref="ClientRequests.Add"/>).
/// </summary>
public partial class ClientRequestViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _siteId;
    private readonly int? _unitId;

    public ClientRequestViewModel(DialogManager dialog, int siteId, string siteName, Units? unit)
    {
        _dialog = dialog;
        _siteId = siteId;
        _unitId = unit?.id;
        Kind = unit is null ? ClientRequests.Visit : ClientRequests.Retest;
        Subtitle = unit is null ? siteName : $"{Units.MakeModelLabel(unit)} · {siteName}";
    }

    public string Kind { get; }
    public string DialogTitle => Kind == ClientRequests.Retest ? "Request a Retest" : "Request a Visit";
    public string Subtitle { get; }

    [ObservableProperty] private DateTime? _preferredFrom;
    [ObservableProperty] private DateTime? _preferredTo;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Send()
    {
        ValidationMessage = null;
        if (Attempt(() => ClientRequests.Add(_siteId, _unitId, Kind, PreferredFrom, PreferredTo, Note, DateTime.Now),
                "Could not send the request.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>
/// Respond to a follow-up (#40, D305), from the Client Dashboard: Service booked or Fixed, the date and a note. The follow-up
/// stays open; the physicist sees the answer and resolves it (<see cref="TestIssues.RespondAsClient"/>).
/// </summary>
public partial class FollowUpResponseViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _issueId;

    public FollowUpResponseViewModel(DialogManager dialog, ClientFollowUp followUp)
    {
        _dialog = dialog;
        _issueId = followUp.Id;
        Subtitle = $"{followUp.TestName} · {followUp.Detail}";
        if (followUp.Response is { } given)
        {
            Response = given.Kind;
            Date = given.Date;
            Note = given.Note;
        }
    }

    public string Subtitle { get; }
    public IReadOnlyList<string> Responses => TestIssues.ClientResponses;

    [ObservableProperty] private string _response = ClientWrites.ServiceBooked;
    [ObservableProperty] private DateTime? _date = DateTime.Today;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Send()
    {
        ValidationMessage = null;
        if (Date is not { } day)
        {
            ValidationMessage = "Enter the date.";
            return;
        }

        if (Attempt(() => TestIssues.RespondAsClient(_issueId, Response, day, Note), "Could not send the answer.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>
/// A note given with a decision (Decline a client request, Reject a technologist's QC record; D305): the note is required and
/// <paramref name="apply"/> does the write, returning a problem to show or null.
/// </summary>
public partial class DecisionNoteViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string> _apply;
    private readonly string _failure;

    public DecisionNoteViewModel(DialogManager dialog, string title, string lead, string summary, string primaryText, string failure,
        Action<string> apply)
    {
        _dialog = dialog;
        _apply = apply;
        _failure = failure;
        Title = title;
        Lead = lead;
        Summary = summary;
        PrimaryText = primaryText;
    }

    public string Title { get; }
    public string Lead { get; }
    public string Summary { get; }
    public string PrimaryText { get; }

    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _noteError;
    [ObservableProperty] private string? _validationMessage;

    partial void OnNoteChanged(string? value) => NoteError = null;

    [RelayCommand]
    private void Confirm()
    {
        ValidationMessage = NoteError = null;
        if (string.IsNullOrWhiteSpace(Note))
        {
            ValidationMessage = NoteError = "Enter a note.";
            return;
        }

        if (Attempt(() => _apply(Note.Trim()), _failure) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
