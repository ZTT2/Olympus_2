using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// Respond to a follow-up (#40, D305) in the Client Dashboard's side sheet (CDB-08): the follow-up (test, severity, unit and site)
/// stays in view at the top, then Service booked or Fixed, the date and a note. The follow-up stays open; the physicist sees the
/// answer and resolves it (<see cref="TestIssues.RespondAsClient"/>).
/// </summary>
public partial class FollowUpResponseViewModel : ViewModelBase
{
    private readonly Action<bool> _close;
    private readonly bool _ready;

    /// <param name="close">Closes the sheet: true once the answer was sent.</param>
    public FollowUpResponseViewModel(ClientFollowUp followUp, Action<bool> close)
    {
        FollowUp = followUp ?? throw new ArgumentNullException(nameof(followUp));
        _close = close ?? throw new ArgumentNullException(nameof(close));
        if (followUp.Response is { } given)
        {
            Response = given.Kind;
            Date = given.Date;
            Note = given.Note;
        }
        _ready = true;
    }

    public ClientFollowUp FollowUp { get; }
    public IReadOnlyList<string> Responses => TestIssues.ClientResponses;

    [ObservableProperty] private string _response = ClientWrites.ServiceBooked;
    [ObservableProperty] private DateTime? _date = DateTime.Today;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>A field changed since the sheet opened: Esc asks before closing.</summary>
    [ObservableProperty] private bool _isDirty;

    partial void OnResponseChanged(string value) => IsDirty = _ready;
    partial void OnDateChanged(DateTime? value) => IsDirty = _ready;
    partial void OnNoteChanged(string? value) => IsDirty = _ready;

    [RelayCommand]
    private void Send()
    {
        ValidationMessage = null;
        if (Date is not { } day)
        {
            ValidationMessage = "Enter the date.";
            return;
        }

        if (Attempt(() => TestIssues.RespondAsClient(FollowUp.Id, Response, day, Note), "Could not send the answer.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _close(true);
    }

    [RelayCommand]
    private void Cancel() => _close(false);
}

/// <summary>Respond opens the side sheet beside the tabs (CDB-08), so the client can answer several follow-ups in a row.</summary>
public sealed partial class ClientDashboardViewModel
{
    public SideSheetState<FollowUpResponseViewModel> Sheet { get; } = new();

    /// <summary>Respond to a follow-up: Service booked or Fixed, with the date and a note (#40).</summary>
    [RelayCommand]
    private void RespondToFollowUp(ClientFollowUp? followUp)
    {
        if ((followUp ?? SelectedFollowUp) is not { } item || !CanRespond) return;
        Sheet.Open(new FollowUpResponseViewModel(item, saved => Sheet.Close(saved)), (_, saved) =>
        {
            if (!saved) return;
            NotifyUser("Follow-ups", "Your response was sent to your medical physicist.");
            Refresh();
        });
    }
}
