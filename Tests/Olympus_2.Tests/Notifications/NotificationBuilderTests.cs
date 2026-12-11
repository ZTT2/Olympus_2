using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Notifications;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.Notifications;

/// <summary>The notification centre's items (pure): what is listed, its group, order, key and where Open goes.</summary>
public class NotificationBuilderTests
{
    internal static readonly DateTime Now = new(2026, 12, 8, 9, 30, 0);
    private static DateTime Today => Now.Date;

    internal static Units Unit(int id, int siteId = 2) => new() { id = id, SiteID = siteId, Make = "GE", Model = $"Model {id}" };

    internal static DueItem Due(int unitId, DueState state, DateTime? nextDue) =>
        new(Unit(unitId), "North Clinic", 12, false, null, nextDue, state, Today);

    internal static TestIssue Issue(int id, int daysOpen, DateTime? told = null, string severity = "Minor", int unitId = 1) =>
        new(id, 10, "kvp", $"kVp accuracy {id}", severity, told, null, Today.AddDays(-daysOpen), null, null, null, unitId);

    internal static CalendarTask Task(int id, DateTime start, DateTime end, bool completed = false) =>
        new() { Id = id, Name = $"Task {id}", StartAt = start, EndAt = end, IsScheduled = true, IsCompleted = completed };

    internal static NotificationSources Sources(IReadOnlyList<DueItem>? schedule = null, IReadOnlyList<CalibrationDueItem>? calibrations = null,
        IReadOnlyList<TestIssue>? issues = null, IReadOnlyList<ExpiringSiteDocument>? documents = null, IReadOnlyList<CalendarTask>? tasks = null,
        IReadOnlyList<QcFailedRecord>? qc = null, int syncConflicts = 0) =>
        NotificationSources.Empty with
        {
            Schedule = schedule ?? Array.Empty<DueItem>(),
            Calibrations = calibrations ?? Array.Empty<CalibrationDueItem>(),
            FollowUps = issues ?? Array.Empty<TestIssue>(),
            Units = new Dictionary<int, Units> { [1] = Unit(1), [7] = Unit(7) },
            Documents = documents ?? Array.Empty<ExpiringSiteDocument>(),
            MyTasks = tasks ?? Array.Empty<CalendarTask>(),
            QcFailures = qc ?? Array.Empty<QcFailedRecord>(),
            SyncConflicts = syncConflicts
        };

    [Fact]
    public void Overdue_units_and_units_due_within_seven_days_are_listed_and_Open_shows_the_unit_s_test_results()
    {
        var items = NotificationBuilder.Build(Sources(schedule: new[]
        {
            Due(1, DueState.Overdue, Today.AddDays(-20)),
            Due(2, DueState.NeverTested, null),
            Due(3, DueState.DueSoon, Today.AddDays(5)),
            Due(4, DueState.DueSoon, Today.AddDays(20)),     // due soon on the Dashboard, not this week
            Due(5, DueState.UpToDate, Today.AddDays(200))
        }), Now);

        Assert.Equal(new[] { NotificationKind.UnitOverdue, NotificationKind.UnitOverdue, NotificationKind.UnitDueThisWeek },
            items.Select(i => i.Kind));
        var dueThisWeek = items[2];
        // DSH-18: the unit on its Overview in the Site Workspace, as the Dashboard's rows
        Assert.Equal(new DashboardDestination(ApplicationPageNames.SiteWorkspace, 2, 3, WorkspaceTab: WorkspaceTabKind.Overview),
            dueThisWeek.Destination);
        Assert.Equal($"unit:UnitDueThisWeek:3:{Today.AddDays(5):yyyy-MM-dd}", dueThisWeek.Key);
        // Newest first: the never-tested unit counts from today, after the unit overdue for 20 days.
        Assert.Equal(new[] { 2, 1 }, items.Take(2).Select(i => i.Destination!.UnitId!.Value));
    }

    [Fact]
    public void Only_escalated_follow_ups_are_listed_and_their_key_names_the_escalation()
    {
        var items = NotificationBuilder.Build(Sources(issues: new[]
        {
            Issue(1, daysOpen: 10),                                         // site not told after 7 days
            Issue(2, daysOpen: 3),                                          // not escalated
            Issue(3, daysOpen: 40, told: Today.AddDays(-30), severity: TestIssues.Critical)
        }), Now);

        // Newest first: the one opened 10 days ago, then the Critical one opened 40 days ago.
        Assert.Equal(new[] { "followup:1:nottold", "followup:3:critical" }, items.Select(i => i.Key));
        // DSH-18: the follow-up selected on its site's Follow-ups tab in the Site Workspace
        Assert.All(items, i => Assert.Equal((ApplicationPageNames.SiteWorkspace, 2, (WorkspaceTabKind?)WorkspaceTabKind.FollowUps),
            (i.Destination!.Page, i.Destination.SiteId!.Value, i.Destination.WorkspaceTab)));
    }

    [Fact]
    public void My_tasks_due_today_or_overdue_are_listed_and_finished_or_later_ones_are_not()
    {
        var items = NotificationBuilder.Build(Sources(tasks: new[]
        {
            Task(1, Today, Today.AddDays(1)),                                       // all day today
            Task(2, Today.AddDays(-2), Today.AddDays(-2).AddHours(10)),             // overdue
            Task(3, Today.AddDays(1), Today.AddDays(2)),                            // tomorrow
            Task(4, Today, Today.AddDays(1), completed: true)
        }), Now);

        Assert.Equal(new[] { ("Task 1", "Due today", false), ("Task 2", "Overdue", true) },
            items.Select(i => (i.Title, i.StateText, i.IsFail)));
        Assert.All(items, i => Assert.Equal(new DashboardDestination(ApplicationPageNames.Dashboard), i.Destination));
    }

    [Fact]
    public void Calibrations_documents_QC_and_sync_conflicts_each_have_their_group_in_order()
    {
        var instrument = new TestInstrument { Id = 4, Make = "Radcal", Model = "Accu-Gold", CalibrationDue = Today.AddDays(-2) };
        var document = new SiteDocument { Id = 9, SiteId = 2, Title = "Registration", ExpiryDate = Today.AddDays(10) };
        var qc = new QcFailedRecord(new QcRecord(31, 5, 7, Today.AddDays(-1), "Tech", 9.5, QualityControl.Fail, null), "Water CT number");

        var items = NotificationBuilder.Build(Sources(
            calibrations: new[] { new CalibrationDueItem(instrument, CalibrationState.Expired, Today) },
            documents: new[] { new ExpiringSiteDocument(document, "North Clinic", Today) },
            qc: new[] { qc }, syncConflicts: 2), Now);

        Assert.Equal(new[] { NotificationKind.Calibration, NotificationKind.SiteDocument, NotificationKind.QcOutOfLimit, NotificationKind.SyncConflict },
            items.Select(i => i.Kind));
        Assert.Equal(ApplicationPageNames.TestEquipment, items[0].Destination!.Page);
        Assert.Equal(DashboardDestination.SiteDocument(document), items[1].Destination);
        Assert.Equal(("Water CT number", "qc:31", ApplicationPageNames.QualityControl), (items[2].Title, items[2].Key, items[2].Destination!.Page));
        var sync = items[3];
        Assert.Equal(("2 sync conflicts", "sync:2", 2), (sync.Title, sync.Key, sync.Count));
        Assert.Null(sync.Destination);   // Open shows the sync status flyout
    }

    [Fact]
    public void Nothing_to_report_gives_no_items()
    {
        Assert.Empty(NotificationBuilder.Build(Sources(), Now));
    }
}

/// <summary>BRD.12: a comment that mentions the account is a notice of its own, and Open goes to the record's page.</summary>
public class MentionNotificationTests
{
    [Fact]
    public void A_mention_is_listed_once_per_comment_and_Open_goes_to_the_Boards_page()
    {
        var comment = new Olympus_2.Models.Records.RecordComment(42, Olympus_2.Models.Boards.TaskLabels.Entity, 7,
            Olympus_2.Models.Records.CommentKind.Comment, 3, "Dana Lee", NotificationBuilderTests.Now.AddHours(-1), "@Sam can you bring the meter?");

        var items = NotificationBuilder.Build(NotificationBuilderTests.Sources() with { Mentions = new[] { comment } }, NotificationBuilderTests.Now);

        var item = Assert.Single(items);
        Assert.Equal(NotificationKind.Mention, item.Kind);
        Assert.Equal("mention:42", item.Key);
        Assert.Equal("Dana Lee mentioned you", item.Title);
        Assert.Equal(ApplicationPageNames.Boards, item.Destination!.Page);
        Assert.Equal("Mentions", NotificationItem.GroupTitle(item.Kind));
    }
}
