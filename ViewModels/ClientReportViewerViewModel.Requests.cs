using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Request a visit (the page header's primary, Ctrl+N) and Request a retest of the selected unit (its secondary): the request opens
/// in the side sheet beside the page (CRV-08), with the unit's open follow-ups and a banner when the same request is already open
/// (#41, D305). Only client accounts see these actions; <see cref="ClientRequests.Add"/> checks again.
/// </summary>
public sealed partial class ClientReportViewerViewModel
{
    /// <summary>The request side sheet.</summary>
    public SideSheetState<ClientRequestViewModel> RequestSheet { get; } = new();

    /// <summary>The header's primary and Ctrl+N: client accounts with a site open only (null hides the button).</summary>
    public IRelayCommand? HeaderVisitCommand => IsClient && IsSiteOpen ? RequestVisitCommand : null;

    /// <summary>The header's secondary names the unit: "Request a retest of CT 2".</summary>
    public string RequestRetestText => SelectedUnitItem is { } unit ? $"Request a retest of {Units.MakeModelLabel(unit)}" : "Request a retest";

    /// <summary>The secondary is shown to client accounts while a unit is selected.</summary>
    public bool CanRequestRetest => IsClient && UnitSelected;

    /// <summary>Request a visit: a client account asks for a visit to the open site.</summary>
    [RelayCommand]
    private void RequestVisit() => OpenRequest(null);

    /// <summary>Request a retest: a client account asks for a retest of the selected unit.</summary>
    [RelayCommand]
    private void RequestRetest()
    {
        if (SelectedUnitItem is { } unit) OpenRequest(unit);
    }

    private void OpenRequest(Units? unit)
    {
        if (!IsClient || !IsSiteOpen || SwitcherSite is not { SiteID: { } siteId } site) return;
        var kind = unit is null ? ClientRequests.Visit : ClientRequests.Retest;
        var waiting = _siteData.Requests?.FirstOrDefault(r => r.IsOpen && r.Kind == kind && r.UnitId == unit?.id);
        var followUps = unit is null ? [] : _siteData.FollowUps.Where(f => f.Unit.id == unit.id).ToList();
        var editor = new ClientRequestViewModel(siteId, site.Name ?? string.Empty, unit, followUps, waiting, RequestSheet.Close);
        RequestSheet.Open(editor, (_, sent) =>
        {
            if (!sent) return;
            NotifyUser("Requests", "Request sent. Your medical physicist will schedule it or tell you why not.");
            LoadSiteData(siteId);
        });
    }
}
