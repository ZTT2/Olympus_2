using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Request a visit / Request a retest (#41, D305), in the Client Report Viewer's side sheet (CRV-08): the site (and, for a retest,
/// the unit and its open follow-ups, one of which may be ticked as the reason), the preferred dates and a note. A banner says when
/// the same request is already waiting, so it is not sent twice by mistake. Only a client account of the site can send it
/// (<see cref="ClientRequests.Add"/>).
/// </summary>
public partial class ClientRequestViewModel : ViewModelBase
{
    private readonly int _siteId;
    private readonly int? _unitId;
    private readonly Action<bool> _close;

    public ClientRequestViewModel(int siteId, string siteName, Units? unit, IReadOnlyList<ClientFollowUp> followUps,
        ClientRequest? waiting, Action<bool> close)
    {
        _siteId = siteId;
        _unitId = unit?.id;
        _close = close;
        Kind = unit is null ? ClientRequests.Visit : ClientRequests.Retest;
        Subtitle = unit is null ? siteName : $"{Units.MakeModelLabel(unit)} · {siteName}";
        FollowUps = followUps.Select(f => new RequestFollowUpChoice(f)).ToList();
        WaitingNotice = waiting is null
            ? null
            : $"You asked for {(waiting.IsRetest ? "a retest" : "a visit")} on {waiting.CreatedDate:d}. It is waiting for your physicist. " +
              "Send another only if something changed.";
    }

    public string Kind { get; }
    public string SheetTitle => Kind == ClientRequests.Retest ? "Request a retest" : "Request a visit";
    public string Subtitle { get; }

    /// <summary>The unit's open follow-ups the site was told about; the one ticked goes into the note as the reason.</summary>
    public IReadOnlyList<RequestFollowUpChoice> FollowUps { get; }

    public bool HasFollowUps => FollowUps.Count > 0;

    /// <summary>The same request is already open (an info banner; null hides it).</summary>
    public string? WaitingNotice { get; }

    [ObservableProperty] private DateTime? _preferredFrom;
    [ObservableProperty] private DateTime? _preferredTo;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>The note sent: the ticked follow-ups first ("For: ..."), then what the client wrote.</summary>
    public string? NoteToSend
    {
        get
        {
            var reasons = FollowUps.Where(f => f.IsChecked).Select(f => f.FollowUp.TestName).ToList();
            var parts = new[] { reasons.Count == 0 ? null : $"For: {string.Join("; ", reasons)}", Note?.Trim() }
                .Where(p => !string.IsNullOrWhiteSpace(p));
            var text = string.Join(Environment.NewLine, parts);
            return text.Length == 0 ? null : text;
        }
    }

    [RelayCommand]
    private void Send()
    {
        ValidationMessage = null;
        if (Attempt(() => ClientRequests.Add(_siteId, _unitId, Kind, PreferredFrom, PreferredTo, NoteToSend, DateTime.Now),
                "Could not send the request.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _close(true);
    }

    [RelayCommand]
    private void Cancel() => _close(false);
}

/// <summary>An open follow-up in the retest sheet, ticked when the retest is for it.</summary>
public sealed partial class RequestFollowUpChoice(ClientFollowUp followUp) : ObservableObject
{
    public ClientFollowUp FollowUp { get; } = followUp;
    public string Text => FollowUp.TestName;
    public string Severity => FollowUp.Severity;

    [ObservableProperty] private bool _isChecked;
}
