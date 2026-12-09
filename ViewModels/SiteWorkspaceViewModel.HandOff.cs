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

    /// <summary>
    /// Ctrl+T and a unit's primary: Start Test on the unit on screen (not a retired one). The testing dialog still opens over the
    /// Equipment Manager's Test Results tab (running it inside the hub is SWS-03).
    /// </summary>
    [RelayCommand]
    private void StartTest()
    {
        if (_record?.Unit is { IsRetired: false } unit) OpenElsewhere?.Invoke(DashboardDestination.NewTest(unit.SiteID, unit.id));
    }

    /// <summary>
    /// Ctrl+Shift+V and a site's primary: Start Visit, the survey of the site's due units (it replaces Start Survey; the survey
    /// still opens over the Equipment Manager until SWS-04 runs it inside the hub).
    /// </summary>
    [RelayCommand]
    private void StartVisit()
    {
        if (_record is { Unit: null } record) OpenElsewhere?.Invoke(DashboardDestination.Survey(record.Site.SiteID));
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
