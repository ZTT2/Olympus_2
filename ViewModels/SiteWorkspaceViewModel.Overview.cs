using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The Site Workspace's Overview (three columns of cards) and a unit's Reference Model tab.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>How many events the Activity card shows.</summary>
    public const int ActivityLength = 10;

    /// <summary>The Overview's two columns of cards (three were too narrow beside the tree at 1600 px).</summary>
    [ObservableProperty] private IReadOnlyList<OverviewCard> _overviewLeft = Array.Empty<OverviewCard>();
    [ObservableProperty] private IReadOnlyList<OverviewCard> _overviewRight = Array.Empty<OverviewCard>();

    private IRelayCommand Go(WorkspaceTabKind tab, string? row = null) => new RelayCommand(() => GoTo(tab, row));

    private static OverviewCard ListCard(string title, string meta, IReadOnlyList<OverviewItem> items, string empty, IRelayCommand? viewAll) =>
        new(title, meta, items, Array.Empty<WorkspaceFact>(), Array.Empty<ActivityEvent>(), empty, viewAll);

    private void BuildOverview(WorkspaceRecordData r)
    {
        var open = r.OpenFollowUps.OrderBy(i => i.OpenedDate).ToList();
        var followUps = ListCard("Open follow-ups", open.Count.Plural("open follow-up"),
            open.Take(3).Select(i => new OverviewItem(i.TestName,
                (r.Unit is null ? UnitTitle(r, i.UnitId) + " · " : "") + AgeDays(r, i.OpenedDate).Plural("day") + (i.NotifiedDate is null ? " · site not told" : ""),
                WorkspaceBadge.Of(SeverityKind(i.Severity), i.Severity), Go(WorkspaceTabKind.FollowUps, IssueKey(i)))).ToList(),
            "No open follow-ups.", open.Count > 0 ? Go(WorkspaceTabKind.FollowUps) : null);
        var activity = new OverviewCard("Activity", $"last {Math.Min(ActivityLength, Activity(r).Count)} events", Array.Empty<OverviewItem>(),
            Array.Empty<WorkspaceFact>(), Activity(r), "Nothing recorded yet.");

        if (r.Unit is { } unit)
        {
            var specs = UnitDetailSections(r, unit);
            var details = new OverviewCard("Unit details", Modalities.Normalize(unit.Modality) ?? unit.Modality ?? "", Array.Empty<OverviewItem>(),
                Array.Empty<WorkspaceFact>(), Array.Empty<ActivityEvent>(), "", Sections: specs,
                Expand: new RelayCommand(() => ShowUnitDetails(r, unit, specs)));
            var reports = ListCard("Attached reports", r.Reports.Count.Plural("attached report"),
                r.Reports.Take(3).Select(x => new OverviewItem(x.Report.Title ?? "Report",
                    $"{(x.Report.ReportDate ?? x.Report.AddedDate)?.ToIsoDay() ?? "—"} · {x.Report.ReportType}",
                    WorkspaceBadge.Of(StatusBadgeCell.Neutral, x.Report.FileType), Go(WorkspaceTabKind.Reports, ReportKey(x)))).ToList(),
                "No attached reports.", Go(WorkspaceTabKind.Reports));
            var tests = ListCard("Test history", r.Sessions.Count.Plural("completed test"),
                r.Sessions.Take(4).Select(s => new OverviewItem(s.Session.TestDate.ToIsoDay(), SessionLine(s),
                    s.Count is { } c ? WorkspaceBadge.Of(c.Failed > 0 ? StatusBadgeCell.Fail : StatusBadgeCell.Pass, c.Text) : null,
                    Go(WorkspaceTabKind.Tests, SessionKey(s)))).ToList(),
                "No completed tests yet.", Go(WorkspaceTabKind.Tests));
            OverviewLeft = new[] { details, tests, reports };
            OverviewRight = new[] { followUps, activity };
            return;
        }

        var nextDue = ListCard("Next due tests", r.Units.Count(d => d.IsOverdue) is > 0 and var o ? $"{o} overdue" : r.Units.Count.Plural("unit"),
            r.Units.Take(4).Select(d => new OverviewItem(Units.MakeModelLabel(d.Unit), UnitLine(d.Unit), DueBadge(d),
                Go(WorkspaceTabKind.Units, UnitKey(d.Unit)))).ToList(),
            "No units yet.", Go(WorkspaceTabKind.Units));
        var doses = ListCard("Recent dose reports", r.DoseReports.Count.Plural("dose report"),
            r.DoseReports.Take(3).Select(d => new OverviewItem(DoseResult(d), $"{d.ExamType} · {d.ExamDate.ToIsoDay()} · {d.PatientMrn}", null,
                Go(WorkspaceTabKind.DoseReports, DoseKey(d)))).ToList(),
            "No dose reports.", r.DoseReports.Count > 0 ? Go(WorkspaceTabKind.DoseReports) : null);
        var shielding = ListCard("Shielding", $"{r.Shielding.Count(d => d.LatestSigned is not null)} of {r.Shielding.Count} verified",
            r.Shielding.OrderBy(d => d.LatestSigned is null ? 0 : 1).Take(3).Select(d =>
            {
                var cell = VerificationCell(d);
                return new OverviewItem(d.Design.Name ?? "Shielding design", $"{Units.MakeModelLabel(d.Unit)} · {d.Unit.Room ?? "no room"}",
                    WorkspaceBadge.Of(cell.BadgeKind!, cell.Text), Go(WorkspaceTabKind.Shielding, DesignKey(d)));
            }).ToList(),
            "No shielding designs.", r.Shielding.Count > 0 ? Go(WorkspaceTabKind.Shielding) : null);
        var primary = r.Contacts.FirstOrDefault(c => c.IsPrimary) ?? r.Contacts.FirstOrDefault();
        var contact = new OverviewCard(primary?.IsPrimary == true ? "Primary contact" : "Contact", r.Contacts.Count.Plural("contact"),
            Array.Empty<OverviewItem>(),
            primary is null
                ? Array.Empty<WorkspaceFact>()
                : new[] { new WorkspaceFact("Name", primary.Name), new WorkspaceFact("Role", primary.Role), new WorkspaceFact("Phone", primary.Phone), new WorkspaceFact("Email", primary.Email) },
            Array.Empty<ActivityEvent>(), "No contacts yet.", Go(WorkspaceTabKind.Contacts));
        var documents = ListCard("Documents", r.Documents.Count.Plural("document"),
            r.Documents.Take(3).Select(d => new OverviewItem(d.Title ?? "Document", $"{d.DocumentType} · {(d.DocumentDate ?? d.AddedDate)?.ToIsoDay() ?? "—"}",
                WorkspaceBadge.Of(StatusBadgeCell.Neutral, d.FileType), Go(WorkspaceTabKind.Documents, DocumentKey(d)))).ToList(),
            "No documents yet.", Go(WorkspaceTabKind.Documents));
        OverviewLeft = new[] { nextDue, followUps, shielding, documents };
        OverviewRight = new[] { contact, doses, activity };
    }

    /// <summary>
    /// The newest events of the record, built from what is stored (the Site Workspace decision): completed and signed tests, follow-ups opened, told
    /// and resolved, and (for a site) dose reports by exam date.
    /// </summary>
    private IReadOnlyList<ActivityEvent> Activity(WorkspaceRecordData r)
    {
        var events = new List<ActivityEvent>();
        foreach (var s in r.Sessions)
        {
            var what = (s.Session.IsSigned ? "Test signed · " : "Test completed · ") + (s.Session.ProtocolName ?? s.Session.TestType) +
                       (s.Count is { } c ? " · " + c.Text : "");
            events.Add(new ActivityEvent(s.Session.SignedDate ?? s.Session.TestDate, what, WhereOf(r, s.Unit), StatusBadgeCell.Accent,
                LucideIconKind.ClipboardCheck, Go(WorkspaceTabKind.Tests, SessionKey(s))));
        }

        foreach (var i in r.FollowUps)
        {
            var go = i.IsOpen ? Go(WorkspaceTabKind.FollowUps, IssueKey(i)) : Go(WorkspaceTabKind.FollowUps);
            var where = r.UnitById(i.UnitId) is { } u ? WhereOf(r, u) : "Unit";
            events.Add(new ActivityEvent(i.OpenedDate, "Follow-up opened · " + i.TestName, where, StatusBadgeCell.Warning, LucideIconKind.TriangleAlert, go));
            if (i.NotifiedDate is { } told)
                events.Add(new ActivityEvent(told, "Site told · " + i.TestName, where, StatusBadgeCell.Pass, LucideIconKind.Send, go));
            if (i.ResolvedDate is { } resolved)
                events.Add(new ActivityEvent(resolved, "Follow-up resolved · " + i.TestName, where, StatusBadgeCell.Pass, LucideIconKind.CircleCheck, go));
        }

        foreach (var d in r.DoseReports)
            events.Add(new ActivityEvent(d.ExamDate, $"Dose report · {d.ExamType} · {d.PatientMrn}", "Site", StatusBadgeCell.Neutral,
                LucideIconKind.Activity, Go(WorkspaceTabKind.DoseReports, DoseKey(d))));

        foreach (var d in r.Documents)
            if (d.AddedDate is { } added)
                events.Add(new ActivityEvent(added.ToLocalTime(), $"Document added · {d.Title}", "Site", StatusBadgeCell.Neutral,
                    LucideIconKind.FileText, Go(WorkspaceTabKind.Documents, DocumentKey(d))));

        return events.Where(e => e.When.Date <= r.Today).OrderByDescending(e => e.When).Take(ActivityLength).ToList();
    }

    /// <summary>
    /// The Unit details card: the unit's own facts, then its reference model's values by section (kV settings, focal spots, detector…),
    /// so nothing has to be looked up on the Resources page.
    /// </summary>
    private static IReadOnlyList<WorkspaceSpecSection> UnitDetailSections(WorkspaceRecordData r, Units unit)
    {
        var sections = new List<WorkspaceSpecSection> { UnitSpecs.UnitSection(unit, r.Units.FirstOrDefault(), siteUnits: r.AllSiteUnits) };
        if (r.ReferenceModel is { } model)
        {
            sections.Add(new WorkspaceSpecSection("Reference model",
                new[] { new WorkspaceFact("Model", model.DisplayName), new WorkspaceFact("Filled", UnitSpecs.Completeness(model)) },
                model.FilledCount < ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType).Count(f => f.IsCore)
                    ? "Values below come from the reference model. Fill the empty ones on the Resources page and every unit of this model shows them."
                    : "Values below come from the reference model and are shared by every unit of this model."));
            sections.AddRange(r.Specs);
        }
        else
        {
            sections.Add(new WorkspaceSpecSection("Reference model", new[] { new WorkspaceFact("Model", null, IsAlert: true) },
                "No reference model is linked. Choose the make and model in Edit Unit to show the model's values here."));
        }

        return sections;
    }

    /// <summary>The Unit details card's Expand button: every section in a large dialog over the dimmed page.</summary>
    private void ShowUnitDetails(WorkspaceRecordData r, Units unit, IReadOnlyList<WorkspaceSpecSection> sections)
    {
        var actions = new List<(string, Action)> { ("Edit Unit…", () => OpenUnitEditor(r.Site, unit)) };
        if (r.ReferenceModel is not null)
            actions.Add(("Open in Resources", () => OpenElsewhere?.Invoke(new DashboardDestination(ApplicationPageNames.Resource))));
        var sheet = new SpecSheetViewModel(Dialog, Units.MakeModelLabel(unit), RecordHint, sections, actions);
        Dialog.CreateDialog(sheet).Dismissible().Show();
    }

    private static string WhereOf(WorkspaceRecordData r, Units unit) =>
        r.Unit is not null ? UnitLine(unit) : $"{Units.MakeModelLabel(unit)}{(string.IsNullOrWhiteSpace(unit.Room) ? "" : " · " + unit.Room)}";

    // ------------------------------------------------------------------ reference model (a unit's tab)

    [ObservableProperty] private bool _hasReferenceModel;
    [ObservableProperty] private string _referenceTitle = string.Empty;
    [ObservableProperty] private string _referenceHint = string.Empty;
    [ObservableProperty] private string _referenceCompleteness = string.Empty;
    /// <summary>Every value the reference model holds, by section (empty Core fields read "Not set").</summary>
    [ObservableProperty] private IReadOnlyList<WorkspaceSpecSection> _referenceSections = Array.Empty<WorkspaceSpecSection>();
    [ObservableProperty] private IReadOnlyList<OverviewItem> _sameModelUnits = Array.Empty<OverviewItem>();
    [ObservableProperty] private string _sameModelTitle = string.Empty;
    [ObservableProperty] private IReadOnlyList<WorkspaceAction> _referenceActions = Array.Empty<WorkspaceAction>();

    public bool HasSameModelUnits => SameModelUnits.Count > 0;

    partial void OnSameModelUnitsChanged(IReadOnlyList<OverviewItem> value) => OnPropertyChanged(nameof(HasSameModelUnits));

    private void BuildReferenceModel(WorkspaceRecordData r)
    {
        var model = r.ReferenceModel;
        HasReferenceModel = model is not null;
        var openResources = WorkspaceAction.Of("Open in Resources", () => OpenElsewhere?.Invoke(new DashboardDestination(ApplicationPageNames.Resource)));
        if (model is null || r.Unit is not { } unit)
        {
            ReferenceActions = r.Unit is { } u ? new[] { WorkspaceAction.Of("Edit Unit…", () => OpenUnitEditor(r.Site, u), primary: true), openResources } : Array.Empty<WorkspaceAction>();
            SameModelUnits = Array.Empty<OverviewItem>();
            return;
        }

        ReferenceTitle = model.DisplayName;
        ReferenceHint = "Reference model · " + (model.UnitType ?? model.Modality);
        ReferenceCompleteness = UnitSpecs.Completeness(model);
        ReferenceSections = r.Specs;
        SameModelTitle = r.SameModelUnits.Count.Plural("other unit uses this model", "other units use this model");
        SameModelUnits = r.SameModelUnits.Select(x => new OverviewItem(Units.MakeModelLabel(x.Unit),
            $"{x.SiteName} · {x.Unit.Room ?? "no room"}", null, new RelayCommand(() => OpenUnit(x.Unit)))).ToList();
        ReferenceActions = new[] { openResources, WorkspaceAction.Of("Edit Unit…", () => OpenUnitEditor(r.Site, unit)) };
    }
}
