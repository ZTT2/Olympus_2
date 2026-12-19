using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The kinds of row in the Dashboard's worklist; each attention tile filters to one of them.</summary>
public enum AttentionKind
{
    /// <summary>Units past their due date, or never tested (<see cref="DueItem.IsOverdue"/>).</summary>
    Overdue,

    /// <summary>Units due within <see cref="TestSchedule.DueSoonDays"/> days (<see cref="DueItem.IsDueSoon"/>).</summary>
    DueSoon,

    /// <summary>Test equipment whose calibration has expired.</summary>
    CalibrationExpired,

    /// <summary>
    /// Test equipment whose calibration is due soon or not recorded. It has no tile of its own: its rows sit in the
    /// "Test equipment calibration" group under the expired ones.
    /// </summary>
    CalibrationDue,

    /// <summary>Open follow-ups (<see cref="TestIssue.IsOpen"/>).</summary>
    FollowUp,

    /// <summary>
    /// Site documents expired or expiring within <see cref="SiteDocumentExpiry.ExpiresSoonDays"/> days. No tile of its own:
    /// its rows sit in the "Site documents" group at the end of the worklist.
    /// </summary>
    DocumentExpiry,

    /// <summary>
    /// Visits and retests client accounts asked for (#41, D305), still open. No tile of its own: its rows are the worklist's
    /// "Client requests" group, each with Schedule and Decline.
    /// </summary>
    ClientRequest,

    /// <summary>
    /// Completed test sessions waiting for the signed-in physicist's peer review (D306). No tile of its own: its rows are the
    /// worklist's "Reviews for me" group, each with Review (the test opens read-only with Approve and Return with Comments).
    /// </summary>
    PeerReview
}

/// <summary>What a worklist row's one labelled button does.</summary>
public enum WorkAction
{
    /// <summary>"Start test": opens the testing dialog on a new test of the unit, over its Test Results tab (<see cref="DashboardDestination.NewTest"/>).</summary>
    StartTest,

    /// <summary>"Schedule": a New task for the unit's test (tasks are now added on Boards).</summary>
    Schedule,

    /// <summary>"Open": opens the page that owns the row (Test Equipment, Follow-ups, or the site's Documents tab in the Site Workspace).</summary>
    Open,

    /// <summary>"Schedule" on a client request: adds the calendar task and marks the request Scheduled (<see cref="ClientRequests.Schedule"/>).</summary>
    ScheduleRequest,

    /// <summary>"Accept" on a unit change that a site reported: the unit register follows it (<see cref="ClientRequests.AcceptUnitChange"/>).</summary>
    AcceptUnitChange,

    /// <summary>"Open as Dose Report" on a fetal dose request (B3.08): the prefilled Fetal dose report (<see cref="FetalDoseRequests.OpenAsDoseReport"/>).</summary>
    OpenFetalDose,

    /// <summary>"Send Letter" once its dose report has a fetal dose: the letter goes back to the site (<see cref="FetalDoseRequests.Answer"/>).</summary>
    SendFetalLetter
}

/// <summary>
/// Where the Dashboard asks the shell to go: a page and, on the Equipment Manager, a site, unit and unit tab
/// (the same as a search result, <see cref="HomeViewModel.OpenSearchHit"/>); on the Site Workspace, a site, tab and row.
/// </summary>
public sealed record DashboardDestination(ApplicationPageNames Page, int? SiteId = null, int? UnitId = null, int? UnitTab = null,
    int? SessionId = null, bool StartsNewTest = false, WorkspaceTabKind? WorkspaceTab = null, string? WorkspaceRow = null,
    bool StartsSurvey = false, ListViewState? LensView = null, string? ConversationKey = null, int? AgreementId = null)
{
    /// <summary>A row of the Messages page (item 30): a conversation, a request or a follow-up by its <see cref="Models.Messages.ConversationList"/> key.</summary>
    public static DashboardDestination Conversation(string key, int? siteId = null) =>
        new(ApplicationPageNames.Messages, siteId, ConversationKey: key);

    /// <summary>
    /// The Equipment Manager's cross-site list with its filter bar set from <paramref name="view"/> (a Dashboard tile or chart
    /// mark, DSH-05): the chips are removable there as usual.
    /// </summary>
    public static DashboardDestination Lens(ListViewState view) => new(ApplicationPageNames.EquipmentManager, LensView: view);

    /// <summary>A record in the Site Workspace (the hand-off, DSH-07, DSH-18): its site, tab and row as the request names them.</summary>
    public static DashboardDestination Hub(SiteWorkspaceRequest request) =>
        new(ApplicationPageNames.SiteWorkspace, request.SiteId, request.UnitId, WorkspaceTab: request.Tab ?? WorkspaceTabKind.Overview,
            WorkspaceRow: request.Row);

    /// <summary>A site document on its site's Documents tab in the Site Workspace (a Site documents row's Open).</summary>
    public static DashboardDestination SiteDocument(SiteDocument document) =>
        new(ApplicationPageNames.SiteWorkspace, document.SiteId, WorkspaceTab: WorkspaceTabKind.Documents,
            WorkspaceRow: SiteWorkspaceViewModel.DocumentKey(document));

    /// <summary>On the Test Results tab: the test session to select and open (the Site Workspace's Open Test).</summary>
    public bool OpensSession => SessionId is not null;

    /// <summary>The Equipment Manager's Test Results tab (the unit tab a test search result opens).</summary>
    public const int TestResultsTab = 1;

    /// <summary>The Equipment Manager's Service Log tab (a service call of the unit timeline opens it).</summary>
    public const int ServiceLogTab = 6;

    /// <summary>
    /// Start test: the unit on the Equipment Manager's Test Results tab with the testing dialog open on a new test session
    /// (<see cref="UnitTestingViewModel.StartNewTest"/>); Cancel leaves the unit's Test Results tab on screen.
    /// </summary>
    public static DashboardDestination NewTest(int? siteId, int? unitId) =>
        new(ApplicationPageNames.EquipmentManager, siteId, unitId, TestResultsTab, StartsNewTest: true);

    /// <summary>
    /// An existing test session open in the testing dialog, over the unit's Test Results tab (Open Test, Resume; see
    /// <see cref="UnitTestingViewModel.RevealSession"/>).
    /// </summary>
    public static DashboardDestination ExistingTest(int? siteId, int? unitId, int sessionId) =>
        new(ApplicationPageNames.EquipmentManager, siteId, unitId, TestResultsTab, sessionId);

    /// <summary>Start Survey: Start Visit on the site in the Site Workspace (the survey on its Choose units step, SWS-04).</summary>
    public static DashboardDestination Survey(int? siteId) =>
        new(ApplicationPageNames.EquipmentManager, siteId, StartsSurvey: true);

    /// <summary>Preview as Client: opens the Client Dashboard scoped to <paramref name="siteId"/>.</summary>
    public static DashboardDestination ClientPreview(int? siteId) =>
        new(ApplicationPageNames.ClientDashboard, siteId);
}

/// <summary>
/// One attention tile at the top of the Dashboard: a count, and a click that filters the worklist to that group
/// (a second click clears the filter).
/// </summary>
public sealed partial class AttentionTile : ObservableObject
{
    public AttentionTile(AttentionKind kind, string label, string hint, string groupTitle)
    {
        Kind = kind;
        Label = label;
        Hint = hint;
        GroupTitle = groupTitle;
    }

    public AttentionKind Kind { get; }

    /// <summary>The tile's name, over its count.</summary>
    public string Label { get; }

    /// <summary>One line under the count saying what it counts (the follow-ups tile's changes with the data).</summary>
    [ObservableProperty] private string _hint = string.Empty;

    /// <summary>The heading of this tile's group in the worklist.</summary>
    public string GroupTitle { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItems))]
    [NotifyPropertyChangedFor(nameof(IsUrgent))]
    [NotifyPropertyChangedFor(nameof(IsWarning))]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private int _count;

    /// <summary>The worklist is filtered to this tile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private bool _isActive;

    public bool HasItems => Count > 0;

    /// <summary>Overdue units and expired calibrations need action now; the "due" and follow-up tiles can be planned.</summary>
    public bool IsSevere => Kind is AttentionKind.Overdue or AttentionKind.CalibrationExpired;

    /// <summary>A severe tile with items: its count in the error colour.</summary>
    public bool IsUrgent => HasItems && IsSevere;

    /// <summary>A "due" or follow-up tile with items: its count in the warning colour.</summary>
    public bool IsWarning => HasItems && !IsSevere;

    /// <summary>Tooltip and screen-reader name, e.g. "Overdue units: 3. Click to show only these."</summary>
    public string AccessibleName => $"{Label}: {Count}. " + (IsActive ? "Click to show everything again." : "Click to show only these.");
}

/// <summary>
/// One row of the worklist: a unit due for testing (<see cref="Unit"/>), a test equipment calibration
/// (<see cref="Calibration"/>), an open follow-up (<see cref="FollowUp"/>) or a site document expired or expiring soon
/// (<see cref="Document"/>), with the texts the row shows and its one labelled action.
/// </summary>
public sealed record WorkItem(AttentionKind Kind, string Title, string Detail, string StateText, bool IsFail, string? DueText,
    DueItem? Unit = null, CalibrationDueItem? Calibration = null, TestIssue? FollowUp = null, ExpiringSiteDocument? Document = null, FollowUpEscalation? Escalation = null,
    ClientRequest? Request = null, ReviewRequest? Review = null, bool FetalLetterReady = false)
{
    /// <summary>A client request row also has Decline (with a note the site sees).</summary>
    public bool CanDecline => Request is not null;

    /// <summary>A unit row can add its test to the schedule (the action of a due-soon row; an extra icon on an overdue row).</summary>
    public bool CanSchedule => Unit is not null;

    /// <summary>An overdue row keeps "Schedule this test" beside its Start test button.</summary>
    public bool HasScheduleShortcut => CanSchedule && Action != WorkAction.Schedule;

    public bool HasDueText => !string.IsNullOrEmpty(DueText);

    /// <summary>A client request's chip: red once a fetal dose request is overdue (B3.08), else news.</summary>
    public string RequestTone => IsFail ? "Bad" : "Info";

    /// <summary>The status chip in the warning colour (anything not failed).</summary>
    public bool IsWarning => !IsFail;

    /// <summary>The row's one labelled button.</summary>
    public WorkAction Action => Kind switch
    {
        AttentionKind.Overdue => WorkAction.StartTest,
        AttentionKind.DueSoon => WorkAction.Schedule,
        AttentionKind.ClientRequest when Request?.IsFetalDose == true => FetalLetterReady ? WorkAction.SendFetalLetter : WorkAction.OpenFetalDose,
        AttentionKind.ClientRequest => Request?.IsUnitChange == true ? WorkAction.AcceptUnitChange : WorkAction.ScheduleRequest,
        _ => WorkAction.Open
    };

    public string ActionLabel => Action switch
    {
        WorkAction.StartTest => "Start test",
        WorkAction.Schedule or WorkAction.ScheduleRequest => "Schedule",
        WorkAction.AcceptUnitChange => "Accept",
        WorkAction.OpenFetalDose => "Open as Dose Report",
        WorkAction.SendFetalLetter => "Send Letter",
        _ => Kind == AttentionKind.PeerReview ? "Review" : "Open"
    };

    /// <summary>Tooltip and screen-reader name of the action button, e.g. "Start test: GE AMX Navigate".</summary>
    public string ActionTip => Action switch
    {
        WorkAction.StartTest => $"Start a new test of {Title}",
        WorkAction.Schedule => "Schedule this test: choose the date and details",
        WorkAction.ScheduleRequest => "Add the visit to the calendar on the first preferred day and tell the site it is scheduled",
        WorkAction.AcceptUnitChange => "Change the unit register as the site reported: add the new unit, retire the one that is gone",
        WorkAction.OpenFetalDose => "Open a Fetal dose report filled with the patient and exams the site sent, and tell the site you are on it",
        WorkAction.SendFetalLetter => "Send the fetal dose letter to the person who asked; the request becomes Answered",
        _ => Kind switch
        {
            AttentionKind.FollowUp => "Open the Follow-ups page",
            AttentionKind.DocumentExpiry => "Open the site's Documents in the Site Workspace",
            AttentionKind.PeerReview => "Open the test read-only to approve it or return it with comments",
            _ => "Open the Test Equipment page"
        }
    };

    /// <summary>Where "Start test" and "Open" go; null for "Schedule", which stays on the Dashboard.</summary>
    public DashboardDestination? Destination => Action switch
    {
        WorkAction.StartTest when Unit is not null => DashboardDestination.NewTest(Unit.Unit.SiteID, Unit.Unit.id),
        WorkAction.Open when Document is not null => DashboardDestination.SiteDocument(Document.Document),
        WorkAction.Open when Review is not null => DashboardDestination.ExistingTest(Review.SiteId, Review.UnitId, Review.SessionId),
        WorkAction.Open => new DashboardDestination(Kind == AttentionKind.FollowUp
            ? ApplicationPageNames.FollowUps
            : ApplicationPageNames.TestEquipment),
        _ => null
    };

    public static WorkItem For(DueItem item) =>
        new(item.IsOverdue ? AttentionKind.Overdue : AttentionKind.DueSoon, item.UnitLabel, item.Detail, item.StateText,
            item.IsOverdue, $"Due {item.NextDueDisplay}", Unit: item);

    public static WorkItem For(CalibrationDueItem item) =>
        new(item.IsExpired ? AttentionKind.CalibrationExpired : AttentionKind.CalibrationDue, item.Label,
            string.IsNullOrWhiteSpace(item.Instrument.SerialNumber)
                ? item.Detail
                : string.Join(" · ", new[] { item.Detail, $"S/N {item.Instrument.SerialNumber}" }.Where(x => !string.IsNullOrWhiteSpace(x))),
            item.StateText, item.IsExpired, null, Calibration: item);

    /// <summary>
    /// An open follow-up: its test, then the unit and how long it has been open, or when the site was told.
    /// A critical follow-up's chip is in the error colour; an escalated one (<see cref="FollowUpEscalation"/>) says why
    /// ("Not told 9 days", "Open 41 days"), also in the error colour.
    /// </summary>
    public static WorkItem For(TestIssue issue, Units? unit, DateTime today)
    {
        var days = Math.Max(0, (today.Date - issue.OpenedDate.Date).Days);
        var when = issue.NotifiedDate is { } told
            ? "site told " + told.ToString("d", CultureInfo.CurrentCulture)
            : $"open {days.Plural("day")}";
        var detail = unit is null ? when : $"{ExportService.UnitLabel(unit)} · {when}";
        var critical = issue.Severity == TestIssues.Critical;
        var escalation = FollowUpEscalation.Of(issue, days);
        var state = escalation?.Text ?? (critical ? "Critical follow-up" : "Follow-up open");
        return new WorkItem(AttentionKind.FollowUp, issue.TestName, detail, state, critical || escalation is not null,
            escalation?.Reason, FollowUp: issue, Escalation: escalation);
    }

    /// <summary>
    /// A site document expired or expiring soon: its title, then the site and document type; the chip says "Expired" (error
    /// colour) or "Expires in n days", with the expiry date beside it.
    /// </summary>
    public static WorkItem For(ExpiringSiteDocument item) =>
        new(AttentionKind.DocumentExpiry, item.Document.Title ?? "Document", $"{item.SiteName} · {item.Document.DocumentType}",
            item.StateText, item.IsExpired, item.Document.ExpiryDate is { } expiry ? $"{(item.IsExpired ? "Expired on" : "Expires on")} {expiry.ToIsoDay()}" : null,
            Document: item);
    /// <summary>
    /// An open client request (#41, D305): what was asked for, the site or unit and the preferred dates; the chip says when it was
    /// asked, the note is its tooltip.
    /// </summary>
    public static WorkItem For(ClientRequest request, string subject) => For(request, subject, DateTime.Today, null, false);

    /// <summary>
    /// The same, with a fetal dose request's turnaround clock as the chip (red once overdue, B3.08), its urgency in the title and its patient row
    /// (staff only) in the tooltip; <paramref name="letterReady"/>: its dose report has a fetal dose, so the action is Send Letter.
    /// </summary>
    public static WorkItem For(ClientRequest request, string subject, DateTime today, FetalDoseRequest? fetal, bool letterReady) =>
        new(AttentionKind.ClientRequest, fetal?.IsUrgent == true ? $"{request.Title} · Urgent" : request.Title,
            string.Join(" · ", new[] { subject, request.NewUnit?.Detail, request.PreferredText }.Where(t => !string.IsNullOrWhiteSpace(t))),
            request.DueText(today) ?? $"Asked {request.CreatedDate.ToIsoDay()}", request.IsOverdue(today),
            fetal is not null ? $"By {request.CreatedByName}: {fetal.Detail}"
            : string.IsNullOrWhiteSpace(request.Note) ? $"By {request.CreatedByName}" : $"By {request.CreatedByName}: {request.Note}", Request: request,
            FetalLetterReady: letterReady);

    /// <summary>A test waiting for the signed-in physicist's peer review (D306): the unit, then the site, date and who asked.</summary>
    public static WorkItem For(ReviewRequest review) =>
        new(AttentionKind.PeerReview, review.UnitLabel, review.Detail, review.Supervised ? "Trainee test" : "Review requested", false,
            $"Asked {review.RequestedDate.ToIsoDay()}", Review: review);

    /// <summary>An open follow-up escalated for its site not told or for being Critical and open too long.</summary>
    public bool IsEscalated => Escalation is not null;
}

/// <summary>A titled group of the worklist, e.g. "Overdue for testing (3)".</summary>
public sealed record WorkGroup(AttentionKind Kind, string Title, IReadOnlyList<WorkItem> Items)
{
    public string Header => $"{Title} ({Items.Count})";
}
