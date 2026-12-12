using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Draft Client Letter… on a past visit (SWS.12): the Email Reports dialog opens with a cover letter built from the visit's results
/// and the standard findings of its failed tests; the signed reports are attached. Olympus never sends it: the mail app opens a draft.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The visit's signed tests (a letter is drafted only from these).</summary>
    private static IReadOnlyList<WorkspaceSession> SignedOf(WorkspaceVisit visit) => visit.Sessions.Where(s => s.Session.IsSigned).ToList();

    /// <summary>The visit's results as letter lines: each unit's counts and failed tests with their standard finding.</summary>
    internal static IReadOnlyList<VisitLetterUnit> LetterUnits(WorkspaceRecordData r, IReadOnlyList<WorkspaceSession> sessions) =>
        sessions.Select(s =>
        {
            var issues = r.FollowUps.Where(i => i.SessionId == s.Session.Id).ToList();
            var failed = (s.Count?.FailedTests ?? Array.Empty<string>()).Select(test =>
            {
                var issue = issues.FirstOrDefault(i => string.Equals(i.TestName, test, StringComparison.CurrentCultureIgnoreCase));
                return (test, issue is null ? null : FollowUpNotices.RecommendationFor(issue.TestId, issue.TestName, s.Unit.Modality));
            }).ToList();
            return new VisitLetterUnit(Units.MakeModelLabel(s.Unit), s.Count?.Passed ?? 0, s.Count?.Judged ?? 0, failed);
        }).ToList();

    private void DraftVisitLetter(WorkspaceRecordData r, WorkspaceVisit visit)
    {
        var signed = SignedOf(visit);
        if (signed.Count == 0)
        {
            NotifyUser("Draft Client Letter", "Sign the visit's tests first: the letter attaches their signed reports.", success: false);
            return;
        }

        var site = r.Site;
        var siteName = site.Name.TextOr("Site");
        var recipient = ContactNotices.RecipientsFor(r.Contacts, ContactNotices.Reports).FirstOrDefault();
        var physicist = GlobalConfig.currentUser?.DisplayName ?? signed[0].Session.SignedBy;
        var request = new ReportEmailRequest(siteName, signed.Select(s => s.Unit.id).Distinct().Count().Plural("unit"), visit.Day,
            VisitLetter.Subject(siteName, visit.Day),
            signed.Select(s => new ReportEmailItem(s.Session.Id!.Value, $"{Units.MakeModelLabel(s.Unit)} · {visit.Day.ToIsoDay()}",
                TestReportService.DefaultFileName(site, s.Unit, s.Session))).ToList(),
            r.Contacts, physicist)
        {
            Body = VisitLetter.Body(siteName, recipient?.Name, visit.Day, LetterUnits(r, signed), physicist)
        };
        RegisterIdeaDialogs();
        var compose = new ReportEmailViewModel(Dialog, request);
        Dialog.CreateDialog(compose)
            .Dismissible()
            .WithSuccessCallback(closed =>
            {
                if (compose.Result is { } choice) _ = OpenVisitLetterAsync(site, signed, choice);
            })
            .Show();
    }

    /// <summary>The visit before <paramref name="visit"/>, or null for the first one.</summary>
    private static WorkspaceVisit? PreviousVisit(WorkspaceRecordData r, WorkspaceVisit visit) =>
        Visits(r).Where(v => v.Day < visit.Day).OrderByDescending(v => v.Day).FirstOrDefault();

    /// <summary>Compare with Previous Visit (SWS.06): the two visits' results side by side and what changed on the units in between.</summary>
    private void CompareVisits(WorkspaceRecordData r, WorkspaceVisit visit)
    {
        if (PreviousVisit(r, visit) is not { } previous) return;
        var sides = new[] { visit, previous }.Select(v => new VisitCompareSide(v.Day,
            v.Sessions.Select(s => (s.Session.Id!.Value, Units.MakeModelLabel(s.Unit))).ToList())).ToList();
        var unitIds = visit.Sessions.Concat(previous.Sessions).Select(s => s.Unit.id!.Value).Distinct().ToList();
        IReadOnlyList<ResultPoint> results = Array.Empty<ResultPoint>();
        IReadOnlyList<Models.Audit.ChangeFeedLine> changes = Array.Empty<Models.Audit.ChangeFeedLine>();
        if (!Try("Compare Visits", () =>
            {
                results = TestManager.GetResults(unitIds);
                var records = r.AllSiteUnits.Where(u => u.id is not null)
                    .Select(u => new Models.Audit.ChangeFeedRecord(UnitNotes.Entity, u.id!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        Units.MakeModelLabel(u))).ToList();
                changes = Models.Audit.ChangeFeed.Read(records, previous.Day.AddDays(1), visit.Day.AddDays(1));
            }, failure: "Could not read the visits' results.")) return;
        RegisterIdeaDialogs();
        Dialog.CreateDialog(new VisitCompareViewModel(Dialog, r.Site.Name.TextOr("Site"), sides, results, changes)).Dismissible().Show();
    }

    private Task OpenVisitLetterAsync(Sites site, IReadOnlyList<WorkspaceSession> signed, ReportEmailChoice choice) =>
        TryAsync("Draft Client Letter", async () =>
        {
            var attachments = new List<EmailAttachment>();
            foreach (var s in signed)
                attachments.Add(new EmailAttachment(TestReportService.DefaultFileName(site, s.Unit, s.Session),
                    await TestReportService.GeneratePdfAsync(site, s.Unit, s.Session, new RenderOptions(ClientCopy: true), CancellationToken.None)));
            var path = EmailDraftFile.Write(choice.ToDraft(attachments));
            if (!await LauncherService.OpenEmailDraftAsync(null, path))
                NotifyUser("Draft Client Letter", $"Could not open the mail app. The email is saved as {path}: open it from there.", success: false);
        }, failure: "Could not draft the letter.");
}
