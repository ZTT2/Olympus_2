using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// What a client account reports from the Client Dashboard besides its requests: a unit change (Q29), a unit that is down or back in use (Q76) and
/// a rating of a visit (Q48); and the download of its signed reports (Q78). Staff see the same buttons, disabled, in a preview.
/// </summary>
public sealed partial class ClientDashboardViewModel
{
    public string UnitChangeTip => CanRespond ? "Tell your medical physicist that a unit was added, replaced or removed" : PreviewOnly;
    public string MarkUnitTip => CanRespond ? "Tell your medical physicist that the unit is down, or that it works again" : PreviewOnly;
    public string RateTip => CanRespond ? "Rate the visit from 1 to 5 and leave a line" : PreviewOnly;

    /// <summary>The header menu's item for the unit selected on the Units tab.</summary>
    public string MarkUnitText => SelectedUnitRow is { MarksBack: true } ? SiteReportDialogs.MarkBackText : SiteReportDialogs.MarkDownText;

    public bool CanMarkUnit => CanRespond && SelectedUnitRow is not null;

    private void Reported(string message)
    {
        NotifyUser("Reports to your physicist", message);
        Refresh();
    }

    [RelayCommand]
    private void ReportUnitChange()
    {
        if (CanRespond) SiteReportDialogs.OpenUnitChange(Dialog, _all.Sites, _all.Units.Select(u => u.Unit), VisitSiteId() ?? SelectedUnitRow?.Unit.SiteID, SelectedUnitRow?.Unit, Reported);
    }

    /// <summary>Marks a unit down, or back in use: the row's button, or the menu for the selected row.</summary>
    [RelayCommand]
    private void MarkUnit(ClientUnitRow? row)
    {
        if ((row ?? SelectedUnitRow) is { } unit && CanRespond) SiteReportDialogs.OpenMark(Dialog, unit.Unit, unit.Down, Reported);
    }

    [RelayCommand]
    private void RateVisit(ClientReport? report)
    {
        if (report is { CanRate: true } && CanRespond) SiteReportDialogs.OpenRating(Dialog, report, Reported);
    }

    /// <summary>The signed reports of the account shown (the previewed one for staff); for staff without a preview, of the picked site.</summary>
    [RelayCommand]
    private async Task DownloadReports()
    {
        var account = PreviewAs?.User ?? GlobalConfig.currentUser;
        var site = VisitSiteId();
        if (!ClientAccess.IsClient(account) && site is null)
        {
            NotifyUser("Reports", "Choose a site first.", false);
            return;
        }

        await Loading.Run("the signed reports", () => SignedReportArchive.Read(account, ClientAccess.IsClient(account) ? null : site),
            reports => SiteReportDialogs.OpenDownload(Dialog, reports, site, null, (message, ok) => NotifyUser("Reports", message, ok)));
    }
}
