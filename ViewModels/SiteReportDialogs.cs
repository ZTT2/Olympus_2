using System;
using System.Collections.Generic;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// What a site tells the practice from the Client Dashboard and the Client Report Viewer (QoL D2): a unit change (Q29), a unit that is down or back
/// (Q76), a rating of a visit (Q48); and the download of its signed reports (Q78). Both pages open the same dialogs.
/// </summary>
public static class SiteReportDialogs
{
    public const string UnitChangeText = "Report a Unit Change…";
    public const string MarkDownText = "Mark Unit as Down…";
    public const string MarkBackText = "Mark Unit as Back in Use…";
    public const string DownloadText = "Download Signed Reports…";
    public const string FetalDoseText = "Request a Fetal Dose Estimate…";
    public const string FetalDoseTip = "Ask your medical physicist to estimate the dose to a pregnancy from exams already done";

    /// <summary>Request a Fetal Dose Estimate (B3.08), for one of the account's sites.</summary>
    public static void OpenFetalDose(DialogManager dialog, IEnumerable<Sites> sites, IEnumerable<Units> units, int? siteId, Action<string> done)
    {
        var inUse = units.Where(u => !u.IsRetired && u.id is not null).ToLookup(u => u.SiteID);
        var choices = sites.Where(s => s.SiteID is not null)
            .Select(s => new ReportSite(s.SiteID!.Value, s.Name ?? "Site", inUse[s.SiteID].OrderBy(Units.MakeModelLabel, StringComparer.CurrentCultureIgnoreCase).ToList())).ToList();
        if (choices.Count == 0) return;
        UnitTabDialogs.Ensure<FetalDoseRequestView, FetalDoseRequestViewModel>(dialog);
        dialog.CreateDialog(new FetalDoseRequestViewModel(dialog, choices, siteId))
            .WithSuccessCallback(_ => done("Request sent. Your medical physicist sends the letter to you here, on the Requests tab of the Client Dashboard."))
            .Dismissible().Show();
    }


    public static void OpenMark(DialogManager dialog, Units unit, UnitDownStatus? down, Action<string> done)
    {
        if (unit.id is not { } unitId) return;
        var back = UnitDownMarks.MarksBack(unit, down);
        UnitTabDialogs.Ensure<DecisionNoteView, DecisionNoteViewModel>(dialog);
        dialog.CreateDialog(new DecisionNoteViewModel(dialog, back ? "Mark the Unit as Back in Use" : "Mark the Unit as Down", Units.MakeModelLabel(unit),
                back
                    ? "Your medical physicist sees this at once, with your name and the time, and may plan a retest before patients are imaged again."
                    : "Your medical physicist sees this at once, with your name and the time. The next test stays due until your physicist confirms that the unit is out of service.",
                back ? "Mark Back in Use" : "Mark as Down", "Could not mark the unit.",
                note => UnitDownMarks.MarkAsClient(unitId, back ? SiteReportWrites.Back : SiteReportWrites.Down, note, DateTime.Now))
            {
                NoteLabel = back ? "What was repaired" : "What is wrong *", NeedsNote = !back, NoteMissing = "Say what is wrong with the unit."
            })
            .WithSuccessCallback(_ => done(back ? "Your medical physicist sees that the unit is back in use." : "Your medical physicist sees that the unit is down."))
            .Dismissible().Show();
    }

    public static void OpenUnitChange(DialogManager dialog, IEnumerable<Sites> sites, IEnumerable<Units> units, int? siteId, Units? unit, Action<string> done)
    {
        var inUse = units.Where(u => !u.IsRetired && u.id is not null).ToLookup(u => u.SiteID);
        var choices = sites.Where(s => s.SiteID is not null)
            .Select(s => new ReportSite(s.SiteID!.Value, s.Name ?? "Site", inUse[s.SiteID].OrderBy(Units.MakeModelLabel, StringComparer.CurrentCultureIgnoreCase).ToList())).ToList();
        if (choices.Count == 0) return;
        UnitTabDialogs.Ensure<UnitChangeReportView, UnitChangeReportViewModel>(dialog);
        dialog.CreateDialog(new UnitChangeReportViewModel(dialog, choices, siteId, unit))
            .WithSuccessCallback(_ => done("Report sent. Your medical physicist checks it, then updates your list of units."))
            .Dismissible().Show();
    }

    public static void OpenRating(DialogManager dialog, ClientReport report, Action<string> done)
    {
        PendingDeletes.Current.RunNow(ClientHeldWrites.Acknowledgements, report.SessionId);   // an acknowledgement still in its Undo time
        UnitTabDialogs.Ensure<RateVisitView, RateVisitViewModel>(dialog);
        dialog.CreateDialog(new RateVisitViewModel(dialog, report)).WithSuccessCallback(_ => done("Thank you. Your rating is saved.")).Dismissible().Show();
    }

    public static void OpenDownload(DialogManager dialog, IReadOnlyList<SignedReport> reports, int? siteId, int? unitId, Action<string, bool> done)
    {
        if (reports.Count == 0)
        {
            done("There are no signed reports yet.", false);
            return;
        }

        UnitTabDialogs.Ensure<SignedReportsDownloadView, SignedReportsDownloadViewModel>(dialog);
        var download = new SignedReportsDownloadViewModel(dialog, reports, siteId, unitId);
        dialog.CreateDialog(download).WithSuccessCallback(_ => done(download.ResultText ?? "Saved", true)).Dismissible().Show();
    }
}
