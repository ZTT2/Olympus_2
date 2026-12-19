using System;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// What staff do with a site's fetal dose request (B3.08), from the Dashboard's client requests card: Open as Dose Report (a Fetal dose report
/// filled with the patient and the exams, opened in the Site Workspace) and, once that report has a fetal dose, Send Letter (the physician
/// letter of DOS.01 as a PDF on the letterhead, into the requester's row; the request becomes Answered).
/// </summary>
public static class FetalDoseAnswers
{
    public const string Title = "Fetal dose requests";

    /// <summary>True when the request's dose report exists and has a fetal dose, so the letter can be written.</summary>
    public static bool LetterReady(FetalDoseRequest? details) =>
        details?.DoseReportId is { } id && DoseReports.Get(id) is { } report && FetalDoseLetters.DoseOf(report) is not null;

    public static void OpenAsDoseReport(SiteReportHost host, ClientRequest request)
    {
        if (GlobalConfig.currentUser is not { } actor) return;
        var reportId = 0;
        if (!host.Try(Title, () => reportId = FetalDoseRequests.OpenAsDoseReport(request.Id, actor, DateTime.Today), null, "Could not open the request as a dose report.")) return;
        host.Refresh();
        if (SiteWorkspaceNavigator.IsAvailable)
            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.DoseReport(request.SiteId, reportId) with { ReturnLabel = "Dashboard" });
        host.Notify(Title, "Fetal dose report opened. Enter the dose, then use Send Letter on the Dashboard.", true);
    }

    /// <summary>Asks first, then builds the letter and sends it to the person who asked.</summary>
    public static void SendLetter(SiteReportHost host, ClientRequest request)
    {
        if (GlobalConfig.currentUser is not { } actor || FetalDoseRequests.For(request.Id) is not { DoseReportId: { } reportId } details
            || DoseReports.Get(reportId) is not { } report) return;
        var site = EquipmentManager.GetSites().Find(s => s.SiteID == request.SiteId)?.Name;
        var detailsOn = FetalDoseRequests.PatientDetailsOn;
        if ((detailsOn ? FetalDoseLetters.Draft(report, site, FetalDoseLetters.Physician) : FetalDoseLetters.ForReference(report, site, details.Reference ?? "-")) is not { } draft)
            return;
        host.Dialog.CreateDialog("Send the fetal dose letter?",
                (detailsOn
                    ? $"The physician letter for {(details.PatientMrn is { Length: > 0 } mrn ? "MRN " + mrn : "reference " + details.Reference)} goes to {request.CreatedByName ?? "the person who asked"} as a PDF on your letterhead, " +
                      "and the request is marked Answered. Only they and your practice can open it. To change its wording first, use Fetal Dose Letter on the Dosimetry page."
                    : $"A letter that names only the site's reference ({details.Reference}), the exam date and the dose goes to {request.CreatedByName ?? "the person who asked"} " +
                      "as a PDF, and the request is marked Answered. Your practice keeps patient details off the sync server, so the letter holds no name, MRN or notes."))
            .WithPrimaryButton("Send Letter", () =>
            {
                host.Dialog.Close(true);
                Send(host, request, report, draft, actor);
            })
            .WithCancelButton("Cancel", () => host.Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Builds the PDF of <paramref name="letter"/> and puts it in the request's row (also the Dosimetry page's letter sheet).</summary>
    public static bool Send(SiteReportHost host, ClientRequest request, DoseReport report, LetterDraft letter, User actor)
    {
        // D-NEW-B3G2a: with patient details off, whatever was edited, only the reference letter leaves the practice (the service can't read a PDF).
        if (!FetalDoseRequests.PatientDetailsOn)
        {
            var site = EquipmentManager.GetSites().Find(s => s.SiteID == request.SiteId)?.Name;
            if (FetalDoseRequests.For(request.Id, actor)?.Reference is not { Length: > 0 } reference
                || FetalDoseLetters.ForReference(report, site, reference) is not { } plain) return false;
            letter = plain;
        }
        var name = LetterDrafts.FileName("Fetal dose letter", DateTime.Today, FetalDoseLetters.Physician, report.ExamDate.ToIsoDay());
        if (!host.Try(Title, () => FetalDoseRequests.Answer(request.Id, name, LetterDrafts.Pdf(letter, DateTime.Today, PracticeBrandManager.LoadLetterhead()), actor, DateTime.Now),
                null, "Could not send the letter.")) return false;
        host.Refresh();
        host.Notify(Title, $"Letter sent to {request.CreatedByName ?? "the site"}. The request is answered.", true);
        return true;
    }
}
