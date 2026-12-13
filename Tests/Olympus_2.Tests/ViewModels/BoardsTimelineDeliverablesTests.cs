using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Boards;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Boards › Timeline (BRD.14) and Visit Deliverables (BRD.18).</summary>
public class BoardsTimelineDeliverablesTests
{
    private static readonly DateTime Monday = new(2026, 12, 7);

    private static CalendarTask Task(int id, int userId, string user, DateTime start, DateTime end, TaskKind kind = TaskKind.Task) => new()
    {
        Id = id, Name = $"Task {id}", AssignedUserId = userId, AssignedUserName = user, StartAt = start, EndAt = end, IsScheduled = true, Kind = kind
    };

    // ------------------------------------------------------------------ the timeline model

    [Fact]
    public void Lanes_are_by_person_overlapping_bars_take_rows_and_away_days_are_shaded()
    {
        var tasks = new[]
        {
            Task(1, 2, "Zoe", Monday.AddHours(9), Monday.AddDays(2).AddHours(17)),          // Mon-Wed
            Task(2, 2, "Zoe", Monday.AddDays(1).AddHours(9), Monday.AddDays(1).AddHours(12)), // Tue: overlaps, second row
            Task(3, 2, "Zoe", Monday.AddDays(3).AddHours(9), Monday.AddDays(3).AddHours(12)), // Thu: first row again
            Task(4, 1, "Adam", Monday.AddDays(-3), Monday.AddDays(1).AddHours(10)),           // starts before the window
            Task(5, 1, "Adam", Monday.AddDays(4), Monday.AddDays(6), TaskKind.Away),         // Fri-Sat away (ends at midnight)
            Task(6, 1, "Adam", Monday.AddDays(40), Monday.AddDays(41)),                       // outside
        };

        var lanes = TeamTimeline.Build(tasks, Monday, 28);

        Assert.Equal(new[] { "Adam", "Zoe" }, lanes.Select(l => l.Name));
        var adam = lanes[0];
        var early = Assert.Single(adam.Bars);
        Assert.Equal((0, 2), (early.FirstDay, early.Days));   // clipped to the window: Mon-Tue
        Assert.Equal(new[] { 4, 5 }, adam.AwayDays);
        var zoe = lanes[1];
        Assert.Equal(new[] { (0, 3, 0), (1, 1, 1), (3, 1, 0) }, zoe.Bars.Select(b => (b.FirstDay, b.Days, b.Row)));
        Assert.Equal(2, zoe.Rows);
    }

    [Fact]
    public void A_drag_moves_or_stretches_and_never_ends_before_it_starts()
    {
        var task = Task(1, 1, "Adam", Monday.AddHours(9), Monday.AddDays(1).AddHours(17));

        Assert.Equal((Monday.AddDays(2).AddHours(9), Monday.AddDays(3).AddHours(17)), TeamTimeline.Shift(task, 2, 0));
        Assert.Equal((Monday.AddHours(9), Monday.AddDays(3).AddHours(17)), TeamTimeline.Shift(task, 0, 2));
        var (start, end) = TeamTimeline.Shift(task, 0, -5);
        Assert.Equal(Monday.AddHours(9), start);
        Assert.True(end > start);
        Assert.Equal(Monday, TeamTimeline.LastDay(new CalendarTask { StartAt = Monday, EndAt = Monday.AddDays(1) }));
        Assert.Equal(Monday, TeamTimeline.WeekStart(Monday.AddDays(6)));
    }

    // ------------------------------------------------------------------ the deliverables model

    private static DeliverableSession Session(int id, int unit, DateTime day, string status = TestSession.Complete, DateTime? signed = null) =>
        new(id, unit, 5, day, status, signed, "Adam Smith");

    private static TestReview Review(int session, string state, string reviewer, DateTime when) =>
        new(1, session, null, state, null, 1, 2, when, null, false) { RequestedToName = reviewer };

    [Fact]
    public void A_visit_lane_follows_its_units_from_testing_to_the_report_sent()
    {
        var visit = Task(9, 1, "Adam Smith", Monday.AddHours(8), Monday.AddHours(16), TaskKind.Visit);
        visit.SiteName = "North Clinic";
        visit.VisitUnitIds = [10, 11, 12];
        var sessions = new[]
        {
            Session(100, 10, Monday, signed: Monday.AddDays(2)),
            Session(101, 11, Monday.AddDays(1)),
            Session(102, 12, Monday.AddDays(-30)),                 // before the visit: does not count
            Session(103, 10, Monday.AddDays(5), TestSession.Draft), // a later session of the same unit: the first counts
        };
        var reviews = new Dictionary<int, TestReview>
        {
            [100] = Review(100, TestReviews.Approved, "Bea Jones", Monday.AddDays(1)),
            [101] = Review(101, TestReviews.Requested, "Bea Jones", Monday.AddDays(1)),
        };
        var sent = new Dictionary<int, ReportDelivery> { [100] = new(100, Monday.AddDays(3), null) };

        var lane = VisitDeliverables.Lane(visit, sessions, reviews, sent, Monday.AddDays(4));

        Assert.Equal(VisitDeliverables.StageNames, lane.Stages.Select(s => s.Name));
        Assert.Equal(new[] { "2/3", "2/2", "1 waiting", "1/2", "1/1" }, lane.Stages.Select(s => s.Status));
        Assert.Equal(new[] { "Warn", "Ok", "Warn", "Warn", "Ok" }, lane.Stages.Select(s => s.Tone));
        Assert.Equal("Bea Jones, 3 d", lane.Stages[2].Detail);
        Assert.Contains("0 of 1 acknowledged", lane.Stages[4].Detail);
        Assert.Equal(0, lane.CurrentStage);
        Assert.False(lane.IsFinished);
    }

    [Fact]
    public void A_visit_without_chosen_units_counts_the_site_units_tested_on_its_days_and_a_signed_test_needs_no_review()
    {
        var visit = Task(9, 1, "Adam Smith", Monday.AddHours(8), Monday.AddHours(16), TaskKind.Visit);
        visit.SiteId = 5;
        var sessions = new[] { Session(100, 10, Monday, signed: Monday), Session(101, 11, Monday.AddDays(3)) };
        var sent = new Dictionary<int, ReportDelivery> { [100] = new(100, Monday.AddDays(1), Monday.AddDays(2)) };

        var lane = VisitDeliverables.Lane(visit, sessions, new Dictionary<int, TestReview>(), sent, Monday.AddDays(4));

        Assert.Equal(new[] { "1/1", "1/1", "Not needed", "1/1", "1/1" }, lane.Stages.Select(s => s.Status));
        Assert.True(lane.IsFinished);
    }

    // ------------------------------------------------------------------ the page

    [AvaloniaFact]
    public void The_timeline_tab_shows_lanes_and_a_drag_saves_the_new_dates_with_undo()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("tl-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var board = TaskBoardManager.GetDefaultBoard()!;
        var today = DateTime.Today;
        var id = CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Annual survey", StartAt = today.AddHours(9), EndAt = today.AddHours(11), IsScheduled = true,
            AssignedUserId = admin.UserId!.Value, ColumnId = board.FirstOf(BoardColumnType.ToDo)!.Id
        }, [], [], admin);
        var page = new BoardsViewModel();

        page.SelectedTab = page.Tabs.First(t => t.Kind == BoardTabKind.Timeline);

        Assert.True(page.IsTimeline);
        Assert.False(page.ShowsBoard);
        var bar = Assert.Single(Assert.Single(page.TimelineLanes).Bars);
        Assert.True(bar.CanChange);
        Assert.Equal(28, page.TimelineDays.Count);

        Assert.True(page.ShiftTimelineBar(bar, 2, 1));
        var moved = CalendarTaskRepository.GetTask(id)!;
        Assert.Equal(today.AddDays(2).AddHours(9), moved.StartAt);
        Assert.Equal(today.AddDays(3).AddHours(11), moved.EndAt);
        Assert.False(page.ShiftTimelineBar(Assert.Single(Assert.Single(page.TimelineLanes).Bars), 0, 0));

        page.TimelineLaterCommand.Execute(null);
        Assert.Equal(TeamTimeline.WeekStart(today).AddDays(7), page.TimelineStart);
        GlobalConfig.currentUser = null;
    }

    [AvaloniaFact]
    public void The_visit_deliverables_tab_reads_visits_and_hides_finished_ones_until_asked()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("vd-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var board = TaskBoardManager.GetDefaultBoard()!;
        CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "North Clinic visit", Kind = TaskKind.Visit, StartAt = DateTime.Today.AddDays(-3).AddHours(8), EndAt = DateTime.Today.AddDays(-3).AddHours(16),
            IsScheduled = true, AssignedUserId = admin.UserId!.Value, ColumnId = board.FirstOf(BoardColumnType.ToDo)!.Id
        }, [], [], admin);
        var page = new BoardsViewModel();

        page.SelectedTab = page.Tabs.First(t => t.Kind == BoardTabKind.Deliverables);

        Assert.True(page.IsDeliverables);
        var row = Assert.Single(page.DeliverableRows);
        Assert.Equal(5, row.Stages.Count);
        Assert.Equal("No units", row.Stages[0].Status);
        Assert.True(row.Stages[0].IsCurrent);
        GlobalConfig.currentUser = null;
    }
}
