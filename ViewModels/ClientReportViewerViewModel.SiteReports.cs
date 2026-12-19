using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// What a client account reports from the Client Report Viewer (the header menu and the unit's "What this means"): a unit change (Q29), a unit that
/// is down or back in use (Q76), a rating of a visit (Q48); and the download of the signed reports (Q78), which staff may use too.
/// </summary>
public sealed partial class ClientReportViewerViewModel
{
    private UnitDownStatus? DownOf(Units? unit) => unit is null ? null : _siteData.Units.FirstOrDefault(r => r.Unit.id == unit.id)?.Down;

    public bool CanReportUnitChange => IsClient && IsSiteOpen;
    public bool CanMarkUnit => IsClient && SelectedUnitItem is { IsRetired: false };
    public string MarkUnitText => SelectedUnitItem is { } unit && UnitDownMarks.MarksBack(unit, DownOf(unit)) ? SiteReportDialogs.MarkBackText : SiteReportDialogs.MarkDownText;

    private void RaiseSiteReports()
    {
        OnPropertyChanged(nameof(CanReportUnitChange));
        OnPropertyChanged(nameof(CanMarkUnit));
        OnPropertyChanged(nameof(MarkUnitText));
    }

    private void Reported(string message)
    {
        NotifyUser("Reports to your physicist", message);
        LoadSiteData(_doseReportsSiteId);
    }

    [RelayCommand]
    private void ReportUnitChange()
    {
        if (CanReportUnitChange && SwitcherSite is { } site)
            SiteReportDialogs.OpenUnitChange(Dialog, new[] { site }, UnitList.Where(u => u.SiteID == site.SiteID), site.SiteID, SelectedUnitItem, Reported);
    }

    /// <summary>Request a Fetal Dose Estimate (B3.08) for the open site.</summary>
    [RelayCommand]
    private void RequestFetalDose()
    {
        if (CanReportUnitChange && SwitcherSite is { } site)
            SiteReportDialogs.OpenFetalDose(Dialog, new[] { site }, UnitList.Where(u => u.SiteID == site.SiteID), site.SiteID, Reported);
    }

    [RelayCommand]
    private void MarkUnit()
    {
        if (CanMarkUnit && SelectedUnitItem is { } unit) SiteReportDialogs.OpenMark(Dialog, unit, DownOf(unit), Reported);
    }

    [RelayCommand]
    private void RateVisit(ClientReport? report)
    {
        if (IsClient && report is { CanRate: true }) SiteReportDialogs.OpenRating(Dialog, report, Reported);
    }

    /// <summary>The signed reports of the open site; the selected unit is the first choice when one is selected.</summary>
    [RelayCommand]
    private async Task DownloadReports()
    {
        if (SwitcherSite?.SiteID is not { } siteId) return;
        var account = GlobalConfig.currentUser;
        await Loading.Run("the signed reports", () => SignedReportArchive.Read(account, siteId),
            reports => SiteReportDialogs.OpenDownload(Dialog, reports, siteId, SelectedUnitItem?.id, (message, ok) => NotifyUser("Reports", message, ok)));
    }

    /// <summary>The lines about a unit that is down, and about the visit of an acknowledged report.</summary>
    private IEnumerable<UnitSummaryLine> SiteReportLines(Units unit)
    {
        if (DownOf(unit) is { } down)
            yield return new UnitSummaryLine(down.Tone, down.State switch
                {
                    UnitDownState.ReportedDown => "Reported down",
                    UnitDownState.ReportedBack => "Reported back",
                    UnitDownState.None => "Answered",
                    _ => "Down"
                }, down.Mark.Text + "." + (down.NeedsAnswer ? " Your physicist has not answered yet." + (down.State == UnitDownState.ReportedDown ? " The next test stays due until then." : "") : ""),
                IsClient && UnitDownMarks.MarksBack(unit, down) ? "Mark Back in Use" : null, MarkUnitCommand, null);

        // The newest acknowledged report whose visit can be rated: one line, not one for each report of a year.
        if (IsClient && _siteData.Reports.FirstOrDefault(r => r.Unit.id == unit.id && r.CanRate) is { } report)
        {
            var day = report.TestDate.ToString("d", CultureInfo.CurrentCulture);
            yield return new UnitSummaryLine("Info", "Visit", report.Rating is { } rating
                    ? $"You rated the visit on {day} {rating.StarsText}. You can change it until {rating.RatedDate.AddDays(Olympus.Sync.Contracts.SiteReportWrites.RatingDays).ToString("d", CultureInfo.CurrentCulture)}."
                    : $"How was the visit on {day}? Rate it from 1 to 5 and leave a line.",
                report.RateText, RateVisitCommand, report);
        }
    }

    private UnitSummaryLine PausedLine(DueItem due, UnitDownStatus? down) => new("Neutral", "Out of service",
        due.PausedDue is { } was ? $"The test that was due on {was.ToString("d", CultureInfo.CurrentCulture)} waits while the unit is out of service." : "This unit is out of service.",
        IsClient && down is null or { State: UnitDownState.None } ? "Mark Back in Use" : null, MarkUnitCommand, null);
}
