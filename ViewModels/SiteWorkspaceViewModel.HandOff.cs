using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The hub hand-off (standard S9, SWS-05): another page opens the workspace at a site, unit, tab and row
/// (<see cref="SiteWorkspaceNavigator"/>), and the header's return chip ("Back to Follow-ups · 7 open") takes the user back.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    private Action? _goBack;

    /// <summary>The return chip's text ("Back to Follow-ups"); null hides the chip.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReturn))]
    private string? _returnText;

    public bool HasReturn => ReturnText is not null;

    /// <summary>The header primary's tooltip, with its key (Ctrl+T on a unit, Ctrl+Shift+V on a site).</summary>
    [ObservableProperty] private string? _primaryTip;

    /// <summary>Opens the workspace where a hand-off asks: its site or unit, on its tab, with its row selected.</summary>
    public void Show(SiteWorkspaceRequest request)
    {
        // A follow-up or a document hand-off opens the row's side sheet once the row is on screen (SWS-01).
        _sheetRow = request.OpensSheet ? request.Row : null;
        if (request.Tab is { } tab) Show(request.SiteId, request.UnitId, tab, request.Row);
        else Show(request.SiteId, request.UnitId);
        ShowBoardTask(request.BoardTaskId);
        _pendingStart = request.StartWork ? ((request.SiteId, request.UnitId), SiteWorkspaceRequest.SessionIdOf(request.Row)) : null;
        _pendingSign = request.StartWork && request.SignsTest;
        RunPendingStart();
    }

    /// <summary>
    /// The work a hand-off asked to start (Start Visit, Start Test, Open Test) and its record: it starts once that record is on
    /// screen (the record is read in the background), not on whatever record was shown before.
    /// </summary>
    private ((int Site, int? Unit) Key, int? SessionId)? _pendingStart;

    /// <summary>The pending work is Sign… on its test (SiteWorkspaceRequest.SignTest), not Open Test.</summary>
    private bool _pendingSign;

    /// <summary>
    /// Starts the pending work when its record is on screen (called after each hand-off and each record shown). A record shown
    /// for another choice (<paramref name="dropOther"/>) drops it, so it never starts later on its own.
    /// </summary>
    private void RunPendingStart(bool dropOther = false)
    {
        if (_pendingStart is not { } start) return;
        if (RecordKey != start.Key)
        {
            if (dropOther) _pendingStart = null;
            return;
        }

        _pendingStart = null;
        if (start.Key.Unit is not { } unitId) StartVisit();
        else if (start.SessionId is { } toSign && _pendingSign) SignPendingTest(unitId, toSign);
        else if (start.SessionId is { } sessionId) OpenTestSession(unitId, sessionId);
        else StartTest();
    }

    /// <summary>
    /// Shows the return chip: <paramref name="label"/> after "Back to", and <paramref name="goBack"/> runs when it is chosen (the
    /// shell opens the source page again). Null clears the chip (the sidebar opened the page, or the user went back).
    /// </summary>
    public void SetReturn(string? label, Action? goBack)
    {
        _goBack = string.IsNullOrWhiteSpace(label) ? null : goBack;
        ReturnText = _goBack is null ? null : "Back to " + label!.Trim();
    }

    /// <summary>The return chip: back to the page the hand-off came from (its filters are kept by the shell).</summary>
    [RelayCommand]
    private void GoBack()
    {
        var back = _goBack;
        SetReturn(null, null);
        back?.Invoke();
    }
}
