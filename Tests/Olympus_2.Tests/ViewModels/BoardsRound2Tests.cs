using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Boards round 2 (BRD-02, 03, 04, 06, 07, 08, 09, 10): task kinds, the tray, lanes, filters, moves, the lane of days.</summary>
public class BoardsRound2Tests
{
    private static int AddTask(User assignee, string name, TaskKind kind = TaskKind.Task, bool dated = true, int? unitId = null,
        int? siteId = null, List<int>? visitUnits = null, BoardColumnType column = BoardColumnType.ToDo)
    {
        var board = TaskBoardManager.GetDefaultBoard()!;
        return CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = name, StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(11), IsScheduled = dated,
            AssignedUserId = assignee.UserId!.Value, ColumnId = board.FirstOf(column)!.Id, Kind = kind, UnitId = unitId, SiteId = siteId,
            VisitUnitIds = visitUnits
        }, [], [], assignee);
    }

    private static BoardCardViewModel Card(BoardsViewModel page, string title) =>
        page.Board.Columns.SelectMany(c => c.Cards).Single(c => c.Title == title);

    // ------------------------------------------------------------------ BRD-02 task kinds

    [AvaloniaFact]
    public void A_kind_and_a_visits_units_are_stored_and_read_back()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("k-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();

        var id = AddTask(admin, "Visit North", TaskKind.Visit, siteId: site.SiteID, visitUnits: [unit.id!.Value]);
        var task = CalendarTaskRepository.GetTask(id)!;

        Assert.Equal(TaskKind.Visit, task.Kind);
        Assert.Equal(new[] { unit.id!.Value }, CalendarTaskRepository.GetVisitUnits(id));
        CalendarTaskRepository.FillVisitUnits([task]);
        Assert.Equal("0 of 1 unit tested", task.VisitProgressText);
    }

    [AvaloniaFact]
    public void A_visit_counts_a_unit_tested_on_or_after_its_day()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("k-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();
        var id = AddTask(admin, "Visit North", TaskKind.Visit, siteId: site.SiteID, visitUnits: [unit.id!.Value]);
        TestManager.SaveSession(new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", ProtocolName = "CT annual survey", ProtocolVersion = 1,
            TestDate = DateTime.Today, TestType = "Annual survey", Status = TestSession.Complete
        });

        var task = CalendarTaskRepository.GetTask(id)!;
        CalendarTaskRepository.FillVisitUnits([task]);

        Assert.Equal("1 of 1 unit tested", task.VisitProgressText);
    }

    [AvaloniaFact]
    public void Cards_carry_the_kind_pill_and_a_plain_task_none()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("k-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (_, unit) = db.AddSiteAndUnit();
        AddTask(admin, "Retest CT", TaskKind.Retest, unitId: unit.id);
        AddTask(admin, "Buy toner");

        var page = new BoardsViewModel();

        Assert.Equal("Retest", Card(page, "Retest CT").KindText);
        Assert.False(Card(page, "Buy toner").HasKindText);
    }

    [AvaloniaFact]
    public void New_visit_opens_the_sheet_as_a_visit_and_needs_a_site()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("k-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();
        var page = new BoardsViewModel();

        page.NewOfKindCommand.Execute(TaskKind.Visit);
        var editor = page.Sheet.Editor!;
        Assert.True(editor.IsVisit);
        editor.SaveCommand.Execute(null);
        Assert.Equal("Choose the site to visit.", editor.ErrorMessage);

        editor.SelectedSite = editor.SiteChoices.Single(c => c.Id == site.SiteID);
        Assert.Contains(editor.VisitUnits, v => v.UnitId == unit.id);
        foreach (var choice in editor.VisitUnits) choice.IsChecked = true;
        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ErrorMessage);
        var saved = Card(page, $"Visit: {site.Name}");
        Assert.Equal("Visit", saved.KindText);
        Assert.Equal("0 of 1 unit tested", saved.Progress);
    }

    [AvaloniaFact]
    public void Task_kinds_read_unknown_values_as_a_plain_task_and_store_none_for_it()
    {
        Assert.Equal(TaskKind.Task, TaskKinds.Parse(null));
        Assert.Equal(TaskKind.Task, TaskKinds.Parse("Something"));
        Assert.Equal(TaskKind.TestDue, TaskKinds.Parse("TestDue"));
        Assert.Null(TaskKinds.Store(TaskKind.Task));
        Assert.Equal("Visit", TaskKinds.Store(TaskKind.Visit));
        Assert.Null(TaskKinds.VisitProgressText(0, 0));
        Assert.Equal("3 of 5 units tested", TaskKinds.VisitProgressText(3, 5));
    }

    // ------------------------------------------------------------------ BRD-03 Needs planning tray

    [AvaloniaFact]
    public void The_tray_lists_a_due_unit_and_an_undated_task_and_a_drop_on_a_day_plans_the_unit()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("t-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (_, unit) = db.AddSiteAndUnit("North Clinic", "SN-T1");   // never tested: overdue
        AddTask(admin, "Order toner", dated: false);
        var page = new BoardsViewModel();

        Assert.True(page.ShowsTray);
        var due = Assert.Single(page.TrayUnitsDue);
        Assert.Equal("Test due", due.KindText);
        Assert.Contains(page.TrayUndated, c => c.Title == "Order toner");

        Assert.True(page.DropOnDay(due, page.WeekDays[3]));

        var planned = page.Board.Columns.SelectMany(c => c.Cards).Single(c => (c.Tag as CalendarTask)?.UnitId == unit.id);
        Assert.Equal("Test due", planned.KindText);
        Assert.Empty(page.TrayUnitsDue);   // a task now covers the unit
    }

    [AvaloniaFact]
    public void A_tray_item_dropped_on_a_column_becomes_a_card_with_no_date_there()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("t-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        db.AddSiteAndUnit("North Clinic", "SN-T2");
        var page = new BoardsViewModel();
        var inProgress = page.Board.Columns.Single(c => c.Name == "In progress");

        Assert.True(page.Board.Drop(page.TrayUnitsDue.Single(), inProgress, -1));

        var card = Assert.Single(page.Board.Columns.Single(c => c.Name == "In progress").Cards);
        Assert.Equal("Not scheduled", card.Chip);
    }

    // ------------------------------------------------------------------ BRD-06 swimlanes

    [AvaloniaFact]
    public void Group_by_person_lays_the_board_out_in_lanes_and_a_drop_in_another_lane_reassigns()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("g-admin", AccessLevels.Administrator);
        var physicist = AddAccount("g-phys", AccessLevels.Physicist);
        GlobalConfig.currentUser = admin;
        var id = AddTask(admin, "Mine");
        AddTask(physicist, "Theirs");
        var page = new BoardsViewModel();

        page.GroupBy = BoardsViewModel.GroupPerson;

        Assert.True(page.Board.HasLanes);
        Assert.Equal(2, page.Board.Lanes.Count);
        var theirLane = page.Board.Lanes.Single(l => Equals(l.Tag, physicist.UserId));
        var mine = page.Board.AllColumns.SelectMany(c => c.Cards).Single(c => c.Title == "Mine");
        Assert.True(page.Board.Drop(mine, theirLane.Columns.Single(c => c.Name == "To do"), -1));
        Assert.Equal(physicist.UserId, CalendarTaskRepository.GetTask(id)!.AssignedUserId);

        page.GroupBy = BoardsViewModel.GroupNone;
        Assert.False(page.Board.HasLanes);
        Assert.Equal(3, page.Board.Columns.Count);
    }

    [AvaloniaFact]
    public void A_folded_lane_stays_folded_when_the_board_is_read_again()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("g-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, "Somewhere");
        var page = new BoardsViewModel { GroupBy = BoardsViewModel.GroupSite };

        page.Board.Lanes[0].ToggleCommand.Execute(null);
        page.ReloadCommand.Execute(null);

        Assert.False(page.Board.Lanes[0].IsOpen);
        Assert.Equal("No site", page.Board.Lanes[0].Title);
    }

    // ------------------------------------------------------------------ BRD-07 filter chips without rebuilding

    [AvaloniaFact]
    public void Filtering_hides_cards_without_building_them_again_and_Clear_all_shows_them()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("f-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, "Calibrate chamber");
        AddTask(admin, "Retest MRI");
        var page = new BoardsViewModel();
        var before = Card(page, "Calibrate chamber");

        page.FilterText = "mri";

        Assert.Same(before, Card(page, "Calibrate chamber"));
        Assert.False(before.IsShown);
        Assert.True(Card(page, "Retest MRI").IsShown);
        Assert.Equal("1 of 2 tasks", page.Filters.ResultText);
        Assert.True(page.Filters.HasActiveFilters);

        page.Filters.ClearAllCommand.Execute(null);
        Assert.True(before.IsShown);
        Assert.False(page.IsFiltering);
    }

    [AvaloniaFact]
    public void The_assignee_chip_and_the_page_choice_follow_each_other()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("f-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, "Mine");
        var page = new BoardsViewModel();

        page.SelectedAssignee = page.Assignees.Single(a => a.UserId == admin.UserId);
        Assert.Equal(page.SelectedAssignee.Label, page.Filters.ValueOf("Assignee"));

        page.Filters.Chip("Assignee")!.Choose(null);
        Assert.Null(page.SelectedAssignee?.UserId);
    }

    // ------------------------------------------------------------------ BRD-08 instant moves

    [AvaloniaFact]
    public void A_move_patches_only_the_moved_card_and_a_refused_move_puts_it_back()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("m-admin", AccessLevels.Administrator);
        var physicist = AddAccount("m-phys", AccessLevels.Physicist);
        GlobalConfig.currentUser = admin;
        AddTask(admin, "Stays");
        AddTask(admin, "Moves");
        AddTask(physicist, "Theirs");
        GlobalConfig.currentUser = physicist;
        var page = new BoardsViewModel();
        var stays = Card(page, "Stays");

        Assert.True(page.Board.Drop(Card(page, "Theirs"), page.Board.Columns.Single(c => c.Name == "In progress"), -1));

        Assert.Same(stays, Card(page, "Stays"));   // nothing else rebuilt
        Assert.Contains(page.Board.Columns.Single(c => c.Name == "In progress").Cards, c => c.Title == "Theirs");
        Assert.Equal("1", page.Board.Columns.Single(c => c.Name == "In progress").CountText);
        Assert.False(page.Board.Drop(Card(page, "Moves"), page.Board.Columns.Single(c => c.Name == "In progress"), -1));
        Assert.Contains(page.Board.Columns.Single(c => c.Name == "To do").Cards, c => c.Title == "Moves");
    }

    // ------------------------------------------------------------------ BRD-09 card anatomy

    [AvaloniaFact]
    public void A_card_says_its_status_with_a_toned_pill()
    {
        Assert.Equal("Bad", new BoardCardViewModel("k", "t") { Flag = "Overdue", FlagKind = BoardFlagKind.Fail }.FlagTone);
        Assert.Equal("Warn", new BoardCardViewModel("k", "t") { Flag = "Awaiting approval", FlagKind = BoardFlagKind.Warning }.FlagTone);
        Assert.Equal("Ok", new BoardCardViewModel("k", "t") { Flag = "Approved", FlagKind = BoardFlagKind.Pass }.FlagTone);
        var column = new BoardColumnViewModel("c", "To do") { LimitReached = true };
        Assert.Equal("Warn", column.CountTone);
    }

    // ------------------------------------------------------------------ BRD-10 planning lane

    [AvaloniaFact]
    public void The_lane_shows_two_weeks_with_chips_and_a_day_filters_the_board_as_a_chip()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("l-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, "Today one");
        AddTask(admin, "Undated", dated: false);
        var page = new BoardsViewModel();

        Assert.Equal(14, page.WeekDays.Count);
        var today = page.WeekDays.Single(d => d.IsToday);
        Assert.Equal("Today one", Assert.Single(today.Chips).Text);

        page.FilterToDayCommand.Execute(today);

        Assert.True(today.IsFilterDay);
        Assert.True(page.Filters.IsOn("Day"));
        Assert.False(Card(page, "Undated").IsShown);
        Assert.True(Card(page, "Today one").IsShown);

        page.Filters.Chip("Day")!.IsActive = false;   // the chip's x
        Assert.Null(page.DayFilter);
        Assert.True(Card(page, "Undated").IsShown);
    }

    [AvaloniaFact]
    public void A_day_shows_three_chips_then_more()
    {
        var day = new WeekDayCell(DateTime.Today);
        day.Show(Enumerable.Range(1, 5).Select(i => new CalendarTask { Name = $"T{i}", StartAt = DateTime.Today, EndAt = DateTime.Today.AddHours(1) }).ToList());

        Assert.Equal(3, day.Chips.Count);
        Assert.Equal("+2 more", day.MoreText);
        Assert.Equal("Visit · North", WeekDayCell.ChipText(new CalendarTask { Kind = TaskKind.Visit, SiteName = "North Clinic" }));
    }

    // ------------------------------------------------------------------ BRD-01 tab counts, BRD-04 card hand-offs

    [AvaloniaFact]
    public void The_view_tabs_carry_counts()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("c-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, "One");
        AddTask(admin, "Two");
        var page = new BoardsViewModel();

        Assert.Equal(2, page.ViewTabs[0].Count);
        Assert.Equal(2, page.ViewTabs[1].Count);
        Assert.Equal(0, page.ViewTabs[3].Count);
    }

    [AvaloniaFact]
    public void A_retest_card_starts_its_test_in_the_hub_with_the_from_boards_band()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("h-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();
        var id = AddTask(admin, "Retest CT", TaskKind.Retest, unitId: unit.id);
        Olympus_2.Services.SiteWorkspaceRequest? opened = null;
        Olympus_2.Services.SiteWorkspaceNavigator.OpenHandler = r => opened = r;
        try
        {
            var page = new BoardsViewModel();
            var card = Card(page, "Retest CT");
            Assert.Equal("Start Test", card.WorkText);

            card.WorkCommand!.Execute(card);

            Assert.NotNull(opened);
            Assert.Equal(site.SiteID, opened!.SiteId);
            Assert.Equal(unit.id, opened.UnitId);
            Assert.Equal(id, opened.BoardTaskId);
            Assert.True(opened.StartWork);
        }
        finally
        {
            Olympus_2.Services.SiteWorkspaceNavigator.OpenHandler = null;
        }
    }
}
