using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The details panes of the Site Workspace's list tabs: one builder per tab, from the loaded record.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    private static readonly IReadOnlyList<WorkspaceSection> NoSections = Array.Empty<WorkspaceSection>();

    private WorkspaceAction OpenUnitRecordAction(Units unit) => WorkspaceAction.Of("Open Unit Record", () => OpenUnit(unit));

    private WorkspaceDetail? UnitDetail(WorkspaceRecordData r, string key)
    {
        if (r.Units.FirstOrDefault(d => UnitKey(d.Unit) == key) is not { } due) return null;
        var unit = due.Unit;
        var open = OpenCount(r, unit);
        var badges = new List<WorkspaceBadge> { DueBadge(due) };
        if (open > 0) badges.Add(WorkspaceBadge.Of(StatusBadgeCell.Warning, open.Plural("open follow-up")));
        var history = r.Sessions.Where(s => s.Unit.id == unit.id).Select(s => HistoryEntry(r, s)).ToList();
        return new WorkspaceDetail(Units.MakeModelLabel(unit), $"{UnitLine(unit)} · {r.Site.Name}", badges,
            new[]
            {
                new WorkspaceFact("Serial number", unit.SerialNumber),
                new WorkspaceFact("Local ID", unit.LocalID),
                new WorkspaceFact("Last tested", unit.LastTested?.ToIsoDay()),
                new WorkspaceFact("Next due", due.NextDue?.ToIsoDay(), due.IsOverdue),
                new WorkspaceFact("Test interval", due.IntervalText),
                new WorkspaceFact("Reference model", unit.ReferenceModelID is null ? null : "Linked")
            }.Concat(due.DueReason is { } why ? new[] { new WorkspaceFact("Due rule", why) } : Array.Empty<WorkspaceFact>()).ToList(),
            NoteSections(r, unit).Append(
                history.Count > 0
                    ? new WorkspaceSection("Test history (last 2 years)", Array.Empty<string>(), history)
                    : new WorkspaceSection("Test history (last 2 years)", new[] { "No completed test in the last 2 years." })).ToList(),
            UnitDetailActions(r, unit));
    }

    /// <summary>A unit's details pane on the Units tab: Open Unit Record, Start Test (an in-service unit, an account that tests), Edit Unit.</summary>
    private List<WorkspaceAction> UnitDetailActions(WorkspaceRecordData r, Units unit)
    {
        var actions = new List<WorkspaceAction> { WorkspaceAction.Of("Open Unit Record", () => OpenUnit(unit), primary: true) };
        if (CanStartTest && !unit.IsRetired) actions.Add(WorkspaceAction.Of("Start Test", () => StartTestOn(unit)));
        actions.Add(WorkspaceAction.Of("Edit Unit…", () => OpenUnitEditor(r.Site, unit)));
        AddIfNotNull(actions, RemindMeAction(ReminderKind.Unit, "Units", unit.id, Units.MakeModelLabel(unit)), WatchAction(unit.id, null, "Unit"));
        return actions;
    }

    /// <summary>
    /// A completed test of a unit's history: "date · test suite · 15 of 16 passed", then one indented point per failed test
    /// (with its follow-up's severity and state when it has one) and per other follow-up the test opened.
    /// </summary>
    internal static WorkspaceEntry HistoryEntry(WorkspaceRecordData r, WorkspaceSession s)
    {
        var head = string.Join(" · ", new[] { s.Session.TestDate.ToIsoDay(), SessionLine(s), s.Count?.Text ?? "No pass/fail results" }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        var issues = r.FollowUps.Where(i => i.SessionId == s.Session.Id).ToList();
        var failed = s.Count?.FailedTests ?? Array.Empty<string>();
        var points = failed
            .Select(name => issues.FirstOrDefault(i => string.Equals(i.TestName, name, StringComparison.CurrentCultureIgnoreCase)) is { } issue
                ? $"{name} · {FollowUpState(issue)}"
                : name)
            .Concat(issues.Where(i => !failed.Contains(i.TestName, StringComparer.CurrentCultureIgnoreCase))
                .Select(i => $"{i.TestName} · {FollowUpState(i)}"))
            .ToList();
        return new WorkspaceEntry(head, points);
    }

    private static string FollowUpState(TestIssue issue) => $"{issue.Severity} follow-up, {(issue.IsOpen ? "open" : "resolved")}";

    private WorkspaceDetail? SessionDetail(WorkspaceRecordData r, string key)
    {
        if (r.Sessions.FirstOrDefault(s => SessionKey(s) == key) is not { } s) return null;
        var session = s.Session;
        var badges = new List<WorkspaceBadge>();
        if (s.Count is { } c) badges.Add(WorkspaceBadge.Of(c.Failed > 0 ? StatusBadgeCell.Fail : StatusBadgeCell.Pass, c.Text));
        badges.Add(session.IsSigned ? WorkspaceBadge.Of(StatusBadgeCell.Accent, "Signed") : WorkspaceBadge.Of(StatusBadgeCell.Pending, "Not signed"));
        var failed = s.Count?.FailedTests ?? Array.Empty<string>();
        var actions = new List<WorkspaceAction>(SessionActions(r, s, primary: true));
        if (r.Unit is null) actions.Add(OpenUnitRecordAction(s.Unit));
        AddIfNotNull(actions, RemindMeAction(ReminderKind.Test, "TestSessions", session.Id, $"{session.ProtocolName ?? session.TestType} · {session.TestDate.ToIsoDay()}"));
        // SPH.01: a failed test that looks like a Sim Physics case opens that case as a teaching look-alike.
        if (failed.Select(t => Models.Training.PhysicsCases.LookAlikeFor(t, s.Unit.Modality)).FirstOrDefault(c => c is not null) is { } lookAlike
            && GlobalConfig.currentUser?.CanUseEducationApplications == true)
            actions.Add(WorkspaceAction.Of("Show a look-alike in Sim Physics", () => Services.SimPhysicsNavigator.Open(lookAlike.Key)));
        return new WorkspaceDetail($"{session.ProtocolName ?? session.TestType} · {session.TestDate.ToIsoDay()}",
            $"{Units.MakeModelLabel(s.Unit)} · {UnitLine(s.Unit)}", badges,
            new[]
            {
                new WorkspaceFact("Unit", Units.MakeModelLabel(s.Unit)),
                new WorkspaceFact("Test suite", session.ProtocolName),
                new WorkspaceFact("Test type", session.TestType),
                new WorkspaceFact("Test date", session.TestDate.ToIsoDay()),
                new WorkspaceFact("Physicist", session.Physicist),
                new WorkspaceFact("Signed", session.SignedDate is { } d ? $"{d.ToIsoDay()} · {session.SignedBy}" : null)
            },
            new[] { new WorkspaceSection("Failed tests", failed.Count > 0 ? failed : new[] { "None. Every judged test passed." }) },
            actions);
    }

    /// <summary>
    /// Sign… (a completed test not signed yet), Open Test (the testing screen in the hub's record area, SWS-03) and View Report
    /// (the client-copy PDF in the document viewer). The details pane (<paramref name="primary"/>) has all three, Sign… first and
    /// primary while the test waits for a signature. A Tests row keeps two buttons, so the list still fits beside the details
    /// pane: there Sign… takes Open Test's place while the test waits for a signature (Open Test stays in the details pane).
    /// </summary>
    private WorkspaceAction[] SessionActions(WorkspaceRecordData r, WorkspaceSession s, bool primary = false)
    {
        var signs = OffersSign(s);
        var actions = new List<WorkspaceAction>(3);
        if (signs) actions.Add(WorkspaceAction.Of("Sign…", () => SignTest(s), primary));
        if (primary || !signs) actions.Add(WorkspaceAction.Of("Open Test", () => OpenTest(s), primary && !signs));
        actions.Add(WorkspaceAction.Of("View Report", () => _ = ViewReport(r.Site, s)));
        return actions.ToArray();
    }

    /// <summary>True while View Report builds a PDF, so a double click makes one report, not two.</summary>
    private bool _buildingReport;

    private async Task ViewReport(Sites site, WorkspaceSession s)
    {
        if (_buildingReport) return;
        _buildingReport = true;
        var unit = s.Unit;
        string? file = null;
        string title = $"{s.Session.ProtocolName ?? s.Session.TestType} · {s.Session.TestDate.ToIsoDay()}";
        try
        {
            if (!await TryAsync("Open Report", async () =>
                {
                    var session = await Task.Run(() => s.Session.Id is { } id ? TestManager.GetSession(id) : null)
                                  ?? throw new InvalidOperationException("The test no longer exists.");
                    var pdf = await TestReportService.GeneratePdfAsync(site, unit, session, new RenderOptions(ClientCopy: true), CancellationToken.None);
                    file = TempReportFile.PathFor(TestReportService.DefaultFileName(site, unit, session));
                    await File.WriteAllBytesAsync(file, pdf);
                }, failure: "Could not create the report."))
                return;
        }
        finally
        {
            _buildingReport = false;
        }

        if (file is not { } path) return;
        var viewer = new DocumentViewerViewModel(Dialog, title, path, ownsTemporaryFile: true);
        Dialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    private WorkspaceDetail? IssueDetail(WorkspaceRecordData r, string key)
    {
        if (r.FollowUps.FirstOrDefault(i => IssueKey(i) == key) is not { } issue) return null;
        var unit = r.UnitById(issue.UnitId);
        var actions = new List<WorkspaceAction>
        {
            // The Follow-ups page's own sheet, in the hub (SWS-01, FUP-04): Save, Resolve… with Undo, Mark Site Told.
            WorkspaceAction.Of("Open Follow-up", () => OpenFollowUp(issue.Id), primary: true)
        };
        if (r.Unit is null && unit is not null) actions.Add(OpenUnitRecordAction(unit));
        AddIfNotNull(actions, RemindMeAction(ReminderKind.FollowUp, "TestIssues", issue.Id, issue.TestName));
        var facts = new List<WorkspaceFact>
        {
            new("Opened", $"{issue.OpenedDate.ToIsoDay()} · {AgeDays(r, issue.OpenedDate).Plural("day")} ago"),
            new("Site told", issue.NotifiedDate?.ToIsoDay()),
            new("Responsible", issue.Responsible),
            new("Retest", issue.RetestSessionId is null ? null : "Linked")
        };
        // QC-05: a follow-up logged from an out-of-range QC value says where it came from, as the Follow-ups sheet does.
        if (r.QcSources.TryGetValue(issue.Id, out var qc)) facts.Add(new WorkspaceFact("Source", qc.Text));
        return new WorkspaceDetail(issue.TestName, UnitTitle(r, issue.UnitId),
            new[] { WorkspaceBadge.Of(SeverityKind(issue.Severity), issue.Severity), WorkspaceBadge.Of(StatusBadgeCell.Pending, issue.IsOpen ? "Open" : "Resolved") },
            facts,
            NoSections, actions,
            issue.NotifiedDate is null ? "The site has not been told about this failed result yet." : null);
    }

    private WorkspaceDetail? DoseDetail(WorkspaceRecordData r, string key)
    {
        if (r.DoseReports.FirstOrDefault(d => DoseKey(d) == key) is not { } d) return null;
        var units = d.UnitIds.Select(id => r.UnitById(id)).Where(u => u is not null).Select(u => Units.MakeModelLabel(u!)).ToList();
        var inputs = d.Inputs.Where(x => !string.IsNullOrWhiteSpace(x.Value)).Select(x => $"{x.Key}: {x.Value}").ToList();
        var results = d.Results.Where(x => x.Value is not null).Select(x => $"{x.Key}: {DoseWorksheet.F(x.Value!.Value)}").ToList();
        var sections = new List<WorkspaceSection>();
        if (inputs.Count > 0) sections.Add(new WorkspaceSection("Values used", inputs));
        if (results.Count > 0) sections.Add(new WorkspaceSection("Results", results));
        sections.Add(new WorkspaceSection("Notes", new[] { string.IsNullOrWhiteSpace(d.Notes) ? "No notes." : d.Notes! }));
        sections.Add(new WorkspaceSection("Follow-up plan", new[] { string.IsNullOrWhiteSpace(d.FollowUpPlan) ? "No follow-up plan." : d.FollowUpPlan! }));
        // DOS-06: the report is edited here (the Dosimetry page's editor, hosted in the record area).
        var actions = CanEditDose
            ? new[] { WorkspaceAction.Of("Edit…", () => OpenDoseEditor(d), primary: true), WorkspaceAction.Of("Duplicate…", () => OpenDoseEditor(d, copy: true)) }
            : Array.Empty<WorkspaceAction>();
        return new WorkspaceDetail($"{d.PatientName ?? "Patient"} · {d.ExamType}", $"{d.ExamDate.ToIsoDay()} · {d.PatientMrn}",
            new[] { WorkspaceBadge.Of(StatusBadgeCell.Neutral, d.ExamType) },
            new[]
            {
                new WorkspaceFact("Result", DoseResult(d)),
                new WorkspaceFact("Exam date", d.ExamDate.ToIsoDay()),
                new WorkspaceFact("Method", d.Method),
                new WorkspaceFact("Units", units.Count > 0 ? string.Join(", ", units) : null),
                new WorkspaceFact("Physicist", d.Physicist)
            },
            sections,
            actions);
    }

    private WorkspaceDetail? DesignDetail(WorkspaceRecordData r, string key)
    {
        if (r.Shielding.FirstOrDefault(d => DesignKey(d) == key) is not { } x) return null;
        var design = x.Design;
        var signed = x.LatestSigned;
        var verification = VerificationCell(x);
        return new WorkspaceDetail(design.Name ?? "Shielding design", $"{Units.MakeModelLabel(x.Unit)} · {x.Unit.Room ?? "no room"}",
            new[] { WorkspaceBadge.Of(verification.BadgeKind!, verification.Text) },
            new[]
            {
                new WorkspaceFact("Unit", Units.MakeModelLabel(x.Unit)),
                new WorkspaceFact("Room", x.Unit.Room),
                new WorkspaceFact("Design type", design.DesignType),
                new WorkspaceFact("Calculation method", design.CalculationMethod),
                new WorkspaceFact("Status", design.Status),
                new WorkspaceFact("Revision", design.Revision?.ToString(System.Globalization.CultureInfo.CurrentCulture)),
                new WorkspaceFact("Designer", design.Designer ?? design.OutsideDesigner),
                new WorkspaceFact("Shielding verifications", x.Verifications.Count.Plural("verification")),
                new WorkspaceFact("Latest signed", signed is null ? null : $"{signed.Date.ToIsoDay()} · {signed.Result ?? "no result"}")
            },
            NoSections,
            new[] { WorkspaceAction.Of("Open in Shielding", () => OpenElsewhere?.Invoke(new DashboardDestination(ApplicationPageNames.Shielding, r.Site.SiteID, x.Unit.id)), primary: true) },
            signed is null ? "No signed shielding verification is recorded for this design. Record one on the Shielding page." : null);
    }

    private WorkspaceDetail? ReportDetail(WorkspaceRecordData r, string key)
    {
        if (r.Reports.FirstOrDefault(x => ReportKey(x) == key) is not { } x) return null;
        var report = x.Report;
        var actions = new List<WorkspaceAction>();
        if (!report.FileMissing) actions.Add(WorkspaceAction.Of("Open Report", () => OpenDocument(report), primary: true));
        if (r.Unit is null) actions.Add(OpenUnitRecordAction(x.Unit));
        if (ClientAccess.CanEdit(GlobalConfig.currentUser)) actions.Add(WorkspaceAction.Of("Delete…", () => ConfirmDeleteUnitReport(report)));
        return new WorkspaceDetail(report.Title ?? "Report", Units.MakeModelLabel(x.Unit),
            new[] { WorkspaceBadge.Of(StatusBadgeCell.Neutral, report.FileType) },
            new[]
            {
                new WorkspaceFact("Report type", report.ReportType),
                new WorkspaceFact("Report date", report.ReportDate?.ToIsoDay()),
                new WorkspaceFact("Unit", Units.MakeModelLabel(x.Unit)),
                new WorkspaceFact("Added by", report.AddedBy),
                new WorkspaceFact("Added", report.AddedDate?.ToIsoDay())
            },
            new[] { new WorkspaceSection("Notes", new[] { string.IsNullOrWhiteSpace(report.Notes) ? "No notes." : report.Notes! }) },
            actions,
            report.FileMissing ? "The report's file is missing from the data folder." : null);
    }

    private WorkspaceDetail? DocumentDetail(WorkspaceRecordData r, string key)
    {
        if (r.Documents.FirstOrDefault(d => DocumentKey(d) == key) is not { } document) return null;
        var actions = new List<WorkspaceAction>();
        if (!document.FileMissing) actions.Add(WorkspaceAction.Of("Open Document", () => OpenSiteDocument(document), primary: true));
        actions.Add(WorkspaceAction.Of("Edit Document…", () => OpenDocumentEditor(r.Site, document)));
        AddIfNotNull(actions, RemindMeAction(ReminderKind.Document, "SiteDocuments", document.Id, document.Title ?? "Document"));
        actions.Add(WorkspaceAction.Of("Delete…", () => ConfirmDeleteDocument(document)));
        return new WorkspaceDetail(document.Title ?? "Document", r.Site.Name ?? "Site",
            new[] { WorkspaceBadge.Of(StatusBadgeCell.Neutral, document.DocumentType), WorkspaceBadge.Of(StatusBadgeCell.Neutral, document.FileType) },
            new[]
            {
                new WorkspaceFact("Document type", document.DocumentType),
                new WorkspaceFact("Document date", document.DocumentDate?.ToIsoDay()),
                new WorkspaceFact("Expires on", document.ExpiryDate is { } expiry
                    ? document.ExpiryStateOn(DateTime.Today) is DocumentExpiryState.Current
                        ? expiry.ToIsoDay()
                        : $"{expiry.ToIsoDay()} ({SiteDocumentExpiry.Text(expiry, DateTime.Today).ToLowerInvariant()})"
                    : null, SiteDocumentExpiry.NeedsAttention(document.ExpiryDate, DateTime.Today)),
                new WorkspaceFact("Added by", document.AddedBy),
                new WorkspaceFact("Added", document.AddedDate?.ToLocalTime().ToIsoDay())
            },
            new[] { new WorkspaceSection("Notes", new[] { string.IsNullOrWhiteSpace(document.Notes) ? "No notes." : document.Notes! }) },
            actions,
            document.FileMissing ? "The document's file is missing from the data folder." : null);
    }

    private WorkspaceDetail? ContactDetail(WorkspaceRecordData r, string key)
    {
        if (r.Contacts.FirstOrDefault(c => "c" + c.Id == key) is not { } c) return null;
        return new WorkspaceDetail(c.Name, c.Role ?? "Site contact",
            c.IsPrimary ? new[] { WorkspaceBadge.Of(StatusBadgeCell.Accent, "Primary contact") } : Array.Empty<WorkspaceBadge>(),
            new[] { new WorkspaceFact("Phone", c.Phone), new WorkspaceFact("Email", c.Email), new WorkspaceFact("Site", r.Site.Name) },
            new[] { new WorkspaceSection("Notes", new[] { string.IsNullOrWhiteSpace(c.Notes) ? "No notes." : c.Notes! }) },
            new[] { WorkspaceAction.Of("Edit Contact…", () => OpenContact(r.Site, c.Id), primary: true) });
    }
}
