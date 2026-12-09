using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using Olympus_2.Views.Boards;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Boards page: tabs, cards, moves, the week strip, the unit pipeline, the archive and the two dialogs.</summary>
public class BoardsPageTests
{
    private static int AddTask(User assignee, User actor, string name, bool dated = true, BoardColumnType column = BoardColumnType.ToDo)
    {
        var board = TaskBoardManager.GetDefaultBoard()!;
        return CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = name, StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(11), IsScheduled = dated,
            AssignedUserId = assignee.UserId!.Value, ColumnId = board.FirstOf(column)!.Id
        }, [], [], actor);
    }

    private static BoardColumnViewModel Column(BoardsViewModel page, string name) => page.Board.Columns.Single(c => c.Name == name);

    private static BoardCardViewModel Card(BoardsViewModel page, string title) =>
        page.Board.Columns.SelectMany(c => c.Cards).Single(c => c.Title == title);

    private static void Select(BoardsViewModel page, BoardTabKind kind) => page.SelectedTab = page.Tabs.First(t => t.Kind == kind);

    [AvaloniaFact]
    public void The_page_opens_on_the_default_board_with_its_columns_and_cards()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, admin, "Annual survey");
        AddTask(admin, admin, "Order phantom insert", dated: false);

        var page = new BoardsViewModel();

        Assert.Equal(new[] { "Practice", "My tasks", "Unit pipeline", "Archive" }, page.Tabs.Select(t => t.Title));
        Assert.True(page.IsTaskBoard);
        Assert.Equal(new[] { "To do", "In progress", "Done" }, page.Board.Columns.Select(c => c.Name));
        Assert.Equal(new[] { "Annual survey", "Order phantom insert" }, Column(page, "To do").Cards.Select(c => c.Title));
        Assert.Equal("2", Column(page, "To do").CountText);
        Assert.Equal("Not scheduled", Card(page, "Order phantom insert").Chip);
        Assert.Equal("Today", Card(page, "Annual survey").Chip);
        Assert.Equal("2 open", page.Summary);
        Assert.Equal(1, page.UnscheduledCount);
        Assert.Equal(BoardsViewModel.LaneDays, page.WeekDays.Count);   // the two-week planning lane (BRD-10)
        Assert.Equal("1", page.WeekDays.Single(d => d.IsToday).CountText);
        Assert.True(Column(page, "To do").HasAdd);
        Assert.False(Column(page, "Done").HasAdd);
    }

    [AvaloniaFact]
    public void Dropping_a_card_in_done_completes_the_task_and_an_administrator_approves_it_on_the_card()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var id = AddTask(admin, admin, "Send report");
        var page = new BoardsViewModel();

        Assert.True(page.Board.Drop(Card(page, "Send report"), Column(page, "Done"), 0));

        var card = Card(page, "Send report");
        Assert.Contains(card, Column(page, "Done").Cards);
        Assert.Equal("Awaiting approval", card.Flag);
        Assert.True(card.FlagIsWarning);
        Assert.True(card.HasAction);
        Assert.True(CalendarTaskRepository.GetTask(id)!.IsCompleted);

        card.ActionCommand!.Execute(card);

        card = Card(page, "Send report");
        Assert.Equal("Approved", card.Flag);
        Assert.False(card.HasAction);
        Assert.StartsWith("Archives ", card.Chip);
        Assert.True(CalendarTaskRepository.GetTask(id)!.IsFinished);
    }

    [AvaloniaFact]
    public void Approving_a_card_that_was_moved_out_of_Done_meanwhile_does_not_say_approved()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var id = AddTask(admin, admin, "Send report");
        var page = new BoardsViewModel();
        Assert.True(page.Board.Drop(Card(page, "Send report"), Column(page, "Done"), 0));
        var card = Card(page, "Send report");
        var (window, _) = DialogProbe.Show(page.Dialog, page.Toast);
        try
        {
            // Another user reopens the task after this page loaded.
            var inProgress = TaskBoardManager.GetDefaultBoard()!.FirstOf(BoardColumnType.InProgress)!;
            Assert.True(CalendarTaskRepository.MoveTask(id, inProgress.Id, -1, admin).Moved);

            page.ApproveCardCommand.Execute(card);

            Assert.False(CalendarTaskRepository.GetTask(id)!.IsApproved);
            var texts = DialogProbe.ToastTexts(window);
            Assert.NotEmpty(texts);
            Assert.DoesNotContain(texts, t => t.StartsWith("Approved", StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_physicist_sees_every_card_and_moves_only_their_own()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        var physicist = AddAccount("bp-phys", AccessLevels.Physicist);
        AddTask(physicist, admin, "Mine");
        var theirs = AddTask(admin, admin, "Theirs");
        GlobalConfig.currentUser = physicist;
        var page = new BoardsViewModel();

        Assert.False(page.IsAdmin);
        Assert.True(Card(page, "Mine").CanMove);
        Assert.False(Card(page, "Theirs").CanMove);
        Assert.False(page.Board.Drop(Card(page, "Theirs"), Column(page, "In progress"), 0));
        Assert.Equal(BoardColumnType.ToDo, CalendarTaskRepository.GetTask(theirs)!.ColumnType);
        Assert.True(page.Board.MoveSideways(Card(page, "Mine"), 1));
        Assert.Contains(Card(page, "Mine"), Column(page, "In progress").Cards);

        // In Done the physicist's own card waits for an administrator: no Approve on the card.
        page.Board.Drop(Card(page, "Mine"), Column(page, "Done"), 0);
        Assert.Equal("Awaiting approval", Card(page, "Mine").Flag);
        Assert.False(Card(page, "Mine").HasAction);
    }

    [AvaloniaFact]
    public void My_tasks_shows_the_signed_in_accounts_cards_by_type_and_moves_them_on_their_own_board()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        var physicist = AddAccount("bp-phys", AccessLevels.Physicist);
        var projectId = TaskBoardManager.SaveBoard(new TaskBoard { Name = "Project", Columns = BoardRules.StarterColumns() }, admin);
        var project = TaskBoardManager.GetBoard(projectId)!;
        var onProject = CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Project task", StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10),
            AssignedUserId = physicist.UserId!.Value, ColumnId = project.FirstOf(BoardColumnType.ToDo)!.Id
        }, [], [], admin);
        AddTask(physicist, admin, "Practice task");
        AddTask(admin, admin, "Not mine");
        GlobalConfig.currentUser = physicist;
        var page = new BoardsViewModel();

        Assert.Equal(new[] { "Practice", "Project", "My tasks", "Unit pipeline", "Archive" }, page.Tabs.Select(t => t.Title));
        Select(page, BoardTabKind.MyTasks);

        Assert.True(page.IsMyTasks);
        Assert.Equal(new[] { "To do", "In progress", "Review", "Done" }, page.Board.Columns.Select(c => c.Name));
        Assert.Equal(2, Column(page, "To do").Cards.Count);
        Assert.DoesNotContain(page.Board.Columns.SelectMany(c => c.Cards), c => c.Title == "Not mine");
        Assert.StartsWith("Project: To do", Card(page, "Project task").Detail);

        Assert.True(page.Board.Drop(Card(page, "Project task"), Column(page, "In progress"), 0));
        var moved = CalendarTaskRepository.GetTask(onProject)!;
        Assert.Equal(projectId, moved.BoardId);
        Assert.Equal(BoardColumnType.InProgress, moved.ColumnType);

        // The starter boards have no Review column: the move is refused and nothing changes.
        Assert.False(page.Board.Drop(Card(page, "Project task"), Column(page, "Review"), 0));
        Assert.Equal(BoardColumnType.InProgress, CalendarTaskRepository.GetTask(onProject)!.ColumnType);
    }

    [AvaloniaFact]
    public void Dropping_a_card_on_a_day_schedules_the_task_and_keeps_its_length()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var dated = AddTask(admin, admin, "Two hours");
        var undated = AddTask(admin, admin, "No date", dated: false);
        var page = new BoardsViewModel();
        page.NextWeekCommand.Execute(null);
        var day = page.WeekDays[2];

        Assert.True(page.DropOnDay(Card(page, "Two hours"), day));
        Assert.True(page.DropOnDay(Card(page, "No date"), day));

        var two = CalendarTaskRepository.GetTask(dated)!;
        Assert.Equal(day.Date.AddHours(9), two.StartAt);
        Assert.Equal(day.Date.AddHours(11), two.EndAt);
        var all = CalendarTaskRepository.GetTask(undated)!;
        Assert.True(all.IsScheduled);
        Assert.Equal(day.Date, all.StartAt);
        Assert.Equal(day.Date.AddDays(1), all.EndAt);
        Assert.Equal("2", page.WeekDays[2].CountText);
        Assert.Equal(0, page.UnscheduledCount);
        Assert.Equal(page.WeekStart, page.WeekDays[0].Date);
        Assert.Equal(DayOfWeek.Monday, page.WeekStart.DayOfWeek);

        // The days fold away to give the board more room, and the next page opens the same way.
        Assert.True(page.IsWeekStripOpen);
        page.ToggleWeekStripCommand.Execute(null);
        Assert.False(page.IsWeekStripOpen);
        Assert.False(new BoardsViewModel().IsWeekStripOpen);
        page.ToggleWeekStripCommand.Execute(null);
        Assert.True(new BoardsViewModel().IsWeekStripOpen);
    }

    [AvaloniaFact]
    public void A_completed_card_and_another_accounts_card_are_not_dropped_on_a_day()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        var physicist = AddAccount("bp-phys", AccessLevels.Physicist);
        AddTask(admin, admin, "Theirs");
        var done = AddTask(physicist, admin, "Done already");
        CalendarTaskRepository.MarkComplete(done, physicist.UserId!.Value);
        GlobalConfig.currentUser = physicist;
        var page = new BoardsViewModel();

        Assert.False(BoardsViewModel.CanDropOnDay(Card(page, "Theirs")));
        Assert.False(BoardsViewModel.CanDropOnDay(Card(page, "Done already")));
        Assert.False(page.DropOnDay(Card(page, "Theirs"), page.WeekDays[0]));
    }

    [AvaloniaFact]
    public void The_filter_hides_cards_and_the_task_limit_still_counts_every_card()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        var physicist = AddAccount("bp-phys", AccessLevels.Physicist);
        GlobalConfig.currentUser = admin;
        var board = TaskBoardManager.GetDefaultBoard()!;
        board.FirstOf(BoardColumnType.InProgress)!.TaskLimit = 2;
        TaskBoardManager.SaveBoard(board, admin);
        AddTask(admin, admin, "Calibrate ion chamber", column: BoardColumnType.InProgress);
        AddTask(physicist, admin, "Retest MRI", column: BoardColumnType.InProgress);
        var page = new BoardsViewModel();

        var inProgress = Column(page, "In progress");
        Assert.Equal("2 of 2", inProgress.CountText);
        Assert.True(inProgress.LimitReached);

        page.FilterText = "mri";
        Assert.Equal("Retest MRI", Assert.Single(Column(page, "In progress").Cards, c => c.IsShown).Title);   // hidden, not rebuilt (BRD-07)
        Assert.Equal("2 of 2", Column(page, "In progress").CountText);
        Assert.True(page.IsFiltering);

        page.ClearFilterCommand.Execute(null);
        page.SelectedAssignee = page.Assignees.Single(a => a.UserId == admin.UserId);
        Assert.Equal("Calibrate ion chamber", Assert.Single(Column(page, "In progress").Cards, c => c.IsShown).Title);
    }

    [AvaloniaFact]
    public void With_a_filter_on_a_card_lands_before_the_card_it_was_dropped_on_among_all_the_cards()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, admin, "Alpha hidden", column: BoardColumnType.InProgress);
        AddTask(admin, admin, "Beta MRI", column: BoardColumnType.InProgress);
        AddTask(admin, admin, "Gamma hidden", column: BoardColumnType.InProgress);
        AddTask(admin, admin, "Delta MRI", column: BoardColumnType.InProgress);
        AddTask(admin, admin, "Moved MRI");
        var page = new BoardsViewModel();

        page.FilterText = "mri";
        // Shown in In progress: Beta, Delta. Dropped on Delta (position 1 of the shown cards).
        Assert.True(page.Board.Drop(Card(page, "Moved MRI"), Column(page, "In progress"), 1));
        page.ClearFilterCommand.Execute(null);

        Assert.Equal(new[] { "Alpha hidden", "Beta MRI", "Gamma hidden", "Moved MRI", "Delta MRI" },
            Column(page, "In progress").Cards.Select(c => c.Title));
    }

    [AvaloniaFact]
    public void The_unit_pipeline_is_read_only_and_schedules_a_task_for_a_unit_that_is_due()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (_, unit) = db.AddSiteAndUnit("Providence Imaging Center", "DEMO-XR-102");   // never tested: overdue
        var page = new BoardsViewModel();
        (int SiteId, int? UnitId)? opened = null;
        var previous = Olympus_2.Services.SiteWorkspaceNavigator.OpenHandler;
        Olympus_2.Services.SiteWorkspaceNavigator.OpenHandler = r => opened = (r.SiteId, r.UnitId);

        Select(page, BoardTabKind.UnitPipeline);

        Assert.True(page.Board.IsReadOnly);
        Assert.Equal(UnitPipeline.States.Select(Olympus_2.Models.Testing.UnitWork.Text), page.Board.Columns.Select(c => c.Name));
        var card = Assert.Single(Column(page, "Overdue").Cards);
        Assert.Contains("S/N DEMO-XR-102", card.Detail);
        Assert.Contains("Providence Imaging Center", card.Detail);
        Assert.True(card.FlagIsFail);
        Assert.Equal("Schedule Task…", card.ActionText);
        Assert.False(page.Board.Drop(card, Column(page, "Being tested"), 0));

        // A pipeline card opens its unit in the Site Workspace (BRD-04), not in Equipment Manager.
        card.OpenCommand!.Execute(card);
        Olympus_2.Services.SiteWorkspaceNavigator.OpenHandler = previous;
        Assert.Equal((unit.SiteID!.Value, unit.id), opened);

        // Once a task is linked to the unit it is Scheduled and names its task.
        CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Annual survey", StartAt = DateTime.Today, EndAt = DateTime.Today.AddDays(1), AssignedUserId = admin.UserId!.Value, UnitId = unit.id
        }, [], [], admin);
        page.ReloadCommand.Execute(null);

        Assert.Empty(Column(page, "Overdue").Cards);
        var scheduled = Assert.Single(Column(page, "Scheduled").Cards);
        Assert.StartsWith("Task: Annual survey", scheduled.Footnote);
        Assert.False(scheduled.HasAction);
    }

    [AvaloniaFact]
    public void The_archive_lists_tasks_past_their_boards_period_and_an_administrator_reopens_one()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var board = TaskBoardManager.GetDefaultBoard()!;
        board.ArchiveAfterDays = 0;
        TaskBoardManager.SaveBoard(board, admin);
        var id = AddTask(admin, admin, "Renew certificate");
        CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);
        CalendarTaskRepository.Approve(id, admin);
        var page = new BoardsViewModel();

        Assert.Empty(page.Board.Columns.SelectMany(c => c.Cards));   // archived: no longer on the board
        Select(page, BoardTabKind.Archive);
        Assert.True(page.IsArchive);
        Assert.False(page.ShowsBoard);
        Assert.Equal("Renew certificate", Assert.Single(page.ArchivedTasks).Name);

        page.ArchiveSearch = "nothing";
        Assert.Empty(page.ArchivedTasks);
        page.ArchiveSearch = string.Empty;
        page.ReopenArchivedTaskCommand.Execute(page.ArchivedTasks.Single());

        Assert.Empty(page.ArchivedTasks);
        var task = CalendarTaskRepository.GetTask(id)!;
        Assert.False(task.IsCompleted);
        Assert.False(task.IsApproved);
        Assert.Equal(BoardColumnType.ToDo, task.ColumnType);
    }

    [AvaloniaFact]
    public void The_task_dialog_adds_an_undated_task_in_the_column_and_moves_a_card_when_the_column_changes()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit("Providence Imaging Center", "DEMO-CT-401");
        var board = TaskBoardManager.GetDefaultBoard()!;
        var inProgress = board.FirstOf(BoardColumnType.InProgress)!;

        var editor = new TaskEditorViewModel(null, DateTime.Today, new DialogManager(), null, inProgress.Id, startUndated: true) { Name = "Check shielding" };
        Assert.False(editor.HasDate);
        Assert.Equal("Practice · In progress", editor.SelectedColumn?.Label);
        Assert.DoesNotContain(editor.ColumnChoices, c => c.Label.EndsWith("· Done", StringComparison.Ordinal));   // a new task never starts in Done
        editor.SelectedSite = editor.SiteChoices.Single(c => c.Id == site.SiteID);
        editor.SelectedUnit = editor.UnitChoices.Single(c => c.Id == unit.id);
        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ErrorMessage);
        var saved = CalendarTaskRepository.GetTask(editor.SavedTaskId!.Value)!;
        Assert.False(saved.IsScheduled);
        Assert.Equal(inProgress.Id, saved.ColumnId);
        Assert.Equal(unit.id, saved.UnitId);
        Assert.Null(saved.SiteId);   // the unit already says which site
        Assert.Equal("DEMO-CT-401 · Providence Imaging Center", saved.LinkText);

        var again = new TaskEditorViewModel(saved, DateTime.Today, new DialogManager());
        Assert.True(again.HasHistory);
        Assert.Equal(unit.id, again.SelectedUnit.Id);
        again.HasDate = true;
        again.SelectedColumn = again.ColumnChoices.Single(c => c.Label == "Practice · Done");
        again.SaveCommand.Execute(null);

        Assert.Null(again.ErrorMessage);
        saved = CalendarTaskRepository.GetTask(saved.Id)!;
        Assert.True(saved.IsScheduled);
        Assert.True(saved.IsCompleted);                 // moved to Done by the dialog
        Assert.Equal(BoardColumnType.Done, saved.ColumnType);
    }

    [AvaloniaFact]
    public void The_task_dialog_shows_someone_elses_task_to_a_physicist_without_saving_it()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        var physicist = AddAccount("bp-phys", AccessLevels.Physicist);
        var id = AddTask(admin, admin, "Theirs");
        GlobalConfig.currentUser = physicist;

        var editor = new TaskEditorViewModel(CalendarTaskRepository.GetTask(id), DateTime.Today, new DialogManager()) { Name = "Renamed" };
        Assert.False(editor.CanSave);
        editor.SaveCommand.Execute(null);

        Assert.Equal(editor.ReadOnlyHint, editor.ErrorMessage);
        Assert.Equal("Theirs", CalendarTaskRepository.GetTask(id)!.Name);

        // Delete Task… is for an administrator, only where the host deletes, and never on a new task.
        Assert.False(new TaskEditorViewModel(CalendarTaskRepository.GetTask(id), DateTime.Today, new DialogManager()) { AllowDelete = true }.CanDelete);
        GlobalConfig.currentUser = admin;
        Assert.False(new TaskEditorViewModel(CalendarTaskRepository.GetTask(id), DateTime.Today, new DialogManager()).CanDelete);
        Assert.False(new TaskEditorViewModel(null, DateTime.Today, new DialogManager()) { AllowDelete = true }.CanDelete);
        var deleting = new TaskEditorViewModel(CalendarTaskRepository.GetTask(id), DateTime.Today, new DialogManager()) { AllowDelete = true, Name = "Edited, not saved" };
        Assert.True(deleting.CanDelete);
        deleting.RequestDeleteCommand.Execute(null);
        Assert.True(deleting.DeleteRequested);
        Assert.Equal("Theirs", CalendarTaskRepository.GetTask(id)!.Name);   // the dialog saves nothing; the host confirms and deletes
    }

    [AvaloniaFact]
    public void The_board_dialog_adds_a_board_and_shows_what_is_wrong_with_its_columns()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;

        var editor = new BoardEditorViewModel(new TaskBoard { Columns = BoardRules.StarterColumns() }, new DialogManager()) { Name = "CT project" };
        Assert.True(editor.IsNew);
        editor.RemoveColumnCommand.Execute(editor.Columns.Last());
        editor.SaveCommand.Execute(null);
        Assert.Contains("at least one To do and one Done", editor.ErrorMessage);

        editor.AddColumnCommand.Execute(null);
        editor.Columns.Last().Name = "Finished";
        editor.Columns.Last().Type = editor.Types.Single(t => t.Type == BoardColumnType.Done);
        editor.AddColumnCommand.Execute(null);
        editor.Columns.Last().Name = "Report check";
        editor.Columns.Last().Type = editor.Types.Single(t => t.Type == BoardColumnType.Review);
        editor.Columns.Last().LimitText = "2";
        editor.MoveColumnUpCommand.Execute(editor.Columns.Last());
        editor.ArchiveDaysText = "30";
        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ErrorMessage);
        var board = TaskBoardManager.GetBoard(editor.SavedBoardId!.Value)!;
        Assert.Equal("CT project", board.Name);
        Assert.Equal(30, board.ArchiveAfterDays);
        Assert.Equal(new[] { "To do", "In progress", "Report check", "Finished" }, board.Columns.Select(c => c.Name));
        Assert.Equal(2, board.Columns[2].TaskLimit);

        // A column that holds a task is not removed: the manager's sentence is shown.
        var task = CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Busy", StartAt = DateTime.Today, EndAt = DateTime.Today.AddDays(1), AssignedUserId = admin.UserId!.Value, ColumnId = board.Columns[1].Id
        }, [], [], admin);
        var edit = new BoardEditorViewModel(TaskBoardManager.GetBoard(board.Id)!, new DialogManager());
        edit.RemoveColumnCommand.Execute(edit.Columns[1]);
        edit.SaveCommand.Execute(null);
        Assert.Contains("still holds 1 task", edit.ErrorMessage);
        Assert.NotNull(CalendarTaskRepository.GetTask(task));
    }

    [AvaloniaFact]
    public void The_board_view_draws_a_column_per_column_and_a_card_per_card()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, admin, "Annual survey");
        AddTask(admin, admin, "Retest", column: BoardColumnType.InProgress);
        var page = new BoardsViewModel();
        var window = new Avalonia.Controls.Window { Width = 2200, Height = 1300, Content = new BoardsView { DataContext = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var board = window.GetVisualDescendants().OfType<BoardView>().Single();
        Assert.Equal(3, board.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("BoardColumn")));
        Assert.Equal(2, board.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("BoardCard")));
        Assert.Equal(BoardsViewModel.LaneDays, window.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("BoardDay")));
        // Every card and column says what it is to a screen reader.
        Assert.All(board.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("BoardCard") || b.Classes.Contains("BoardColumn")),
            b => Assert.False(string.IsNullOrWhiteSpace(Avalonia.Automation.AutomationProperties.GetName(b))));
        window.Close();
    }

    [AvaloniaFact]
    public void The_dashboard_schedule_names_each_tasks_column_filters_by_board_and_counts_undated_tasks()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var projectId = TaskBoardManager.SaveBoard(new TaskBoard { Name = "Project", Columns = BoardRules.StarterColumns() }, admin);
        var project = TaskBoardManager.GetBoard(projectId)!;
        AddTask(admin, admin, "On Practice", column: BoardColumnType.InProgress);
        CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "On Project", StartAt = DateTime.Today.AddHours(13), EndAt = DateTime.Today.AddHours(14),
            AssignedUserId = admin.UserId!.Value, ColumnId = project.FirstOf(BoardColumnType.ToDo)!.Id
        }, [], [], admin);
        AddTask(admin, admin, "No date", dated: false);

        var dashboard = new DashboardViewModel();
        var opened = false;
        dashboard.OpenBoards = () => opened = true;

        Assert.Equal(new[] { "On Practice", "On Project" }, dashboard.TasksForSelectedDate.Select(t => t.Name));
        Assert.Equal("Practice · In progress", dashboard.TasksForSelectedDate[0].BoardColumnText);
        Assert.Equal(new[] { "All boards", "Practice", "Project" }, dashboard.BoardFilters.Select(f => f.Label));
        Assert.True(dashboard.HasBoardFilters);
        Assert.Equal(1, dashboard.UnscheduledCount);
        Assert.StartsWith("1 task has no date yet", dashboard.UnscheduledText);

        dashboard.SelectedBoardFilter = dashboard.BoardFilters.Single(f => f.BoardId == projectId);
        Assert.Equal("On Project", Assert.Single(dashboard.TasksForSelectedDate).Name);
        dashboard.SelectedBoardFilter = dashboard.BoardFilters[0];
        Assert.Equal(2, dashboard.TasksForSelectedDate.Count);

        dashboard.OpenBoardsPageCommand.Execute(null);
        Assert.True(opened);
    }

    [AvaloniaFact]
    public void A_units_tasks_tab_shows_its_linked_tasks_by_type_and_moves_them()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var (_, unit) = db.AddSiteAndUnit("Providence Imaging Center", "DEMO-CT-401");
        var (_, other) = db.AddSiteAndUnit("Prov Test", "DEMO-CT-904");
        var linked = CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Annual survey", StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10),
            AssignedUserId = admin.UserId!.Value, UnitId = unit.id
        }, [], [], admin);
        AddTask(admin, admin, "Not about a unit");
        var toasts = new List<string>();
        var changed = 0;
        var tab = new UnitTasksViewModel(new DialogManager(), readOnly: false, (_, message, _) => toasts.Add(message));
        tab.Changed += () => changed++;

        tab.SetUnit(unit);
        Assert.False(tab.IsLoaded);
        Assert.Empty(tab.Board.Columns);
        tab.EnsureLoaded();

        Assert.True(tab.IsLoaded);
        Assert.Equal(new[] { "To do", "In progress", "Review", "Done" }, tab.Board.Columns.Select(c => c.Name));
        var card = Assert.Single(tab.Board.Columns[0].Cards);
        Assert.Equal("Annual survey", card.Title);
        Assert.Equal(1, tab.TaskCount);
        Assert.False(tab.ShowNoTasks);

        Assert.True(tab.Board.Drop(card, tab.Board.Columns[1], 0));
        Assert.Equal(BoardColumnType.InProgress, CalendarTaskRepository.GetTask(linked)!.ColumnType);
        Assert.Equal("Annual survey", Assert.Single(tab.Board.Columns[1].Cards).Title);
        Assert.Equal(1, changed);

        // The default board has no Review column: refused, with the reason as a toast.
        Assert.False(tab.Board.Drop(tab.Board.Columns[1].Cards[0], tab.Board.Columns[2], 0));
        Assert.Contains(toasts, t => t.Contains("has no Review column", StringComparison.Ordinal));

        tab.Load(other);
        Assert.True(tab.ShowNoTasks);
        Assert.All(tab.Board.Columns, c => Assert.Empty(c.Cards));

        var readOnly = new UnitTasksViewModel(new DialogManager(), readOnly: true, (_, _, _) => { });
        readOnly.Load(unit);
        Assert.True(readOnly.Board.IsReadOnly);
        Assert.False(readOnly.Board.Drop(readOnly.Board.Columns[1].Cards[0], readOnly.Board.Columns[0], 0));
    }

    [AvaloniaFact]
    public void A_card_dropped_at_a_point_of_the_board_lands_in_that_column_at_that_position()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, admin, "A");
        AddTask(admin, admin, "B");
        AddTask(admin, admin, "C");
        var dragged = AddTask(admin, admin, "Dragged", column: BoardColumnType.InProgress);
        var page = new BoardsViewModel();
        var window = new Avalonia.Controls.Window { Width = 2200, Height = 1300, Content = new BoardsView { DataContext = page } };
        window.Show();

        // The cards are rebuilt after every move; the points below are read from the laid-out cards.
        void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            // The drop is found by a hit test, which reads the last rendered frame: draw one, or the test depends on timing.
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        Settle();
        var board = window.GetVisualDescendants().OfType<BoardView>().Single();

        Avalonia.Point PointOn(string title, double fractionDown)
        {
            var item = board.GetVisualDescendants().OfType<ListBoxItem>().Single(i => (i.DataContext as BoardCardViewModel)?.Title == title);
            return item.TranslatePoint(new Avalonia.Point(item.Bounds.Width / 2, item.Bounds.Height * fractionDown), board)!.Value;
        }

        string ToDo() => string.Join(",", Column(page, "To do").Cards.Select(c => c.Title));

        // The lower half of B: after B, before C.
        Assert.True(board.DropAt(Card(page, "Dragged"), PointOn("B", 0.8)));
        Settle();
        Assert.Equal("A,B,Dragged,C", ToDo());
        Assert.Equal(BoardColumnType.ToDo, CalendarTaskRepository.GetTask(dragged)!.ColumnType);

        // The upper half of A: first. Within the same column the card is not counted against itself.
        Assert.True(board.DropAt(Card(page, "Dragged"), PointOn("A", 0.2)));
        Settle();
        Assert.Equal("Dragged,A,B,C", ToDo());

        // Below the last card of the column: the end.
        var last = PointOn("C", 0.5);
        Assert.True(board.DropAt(Card(page, "Dragged"), new Avalonia.Point(last.X, last.Y + 200)));
        Settle();
        Assert.Equal("A,B,C,Dragged", ToDo());

        // Outside every column nothing happens.
        Assert.False(board.DropAt(Card(page, "Dragged"), new Avalonia.Point(-50, -50)));
        window.Close();
    }

    [AvaloniaFact]
    public void A_dragged_card_has_a_picture_that_follows_the_pointer_and_goes_when_the_drag_ends()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        AddTask(admin, admin, "Dragged");
        var page = new BoardsViewModel();
        var window = new Avalonia.Controls.Window { Width = 1600, Height = 900, Content = new BoardsView { DataContext = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var item = window.GetVisualDescendants().OfType<ListBoxItem>().Single(i => (i.DataContext as BoardCardViewModel)?.Title == "Dragged");
        var layer = (Panel)GhostParent(item);

        static Avalonia.Visual GhostParent(Avalonia.Visual card) =>
            (Avalonia.Visual?)Avalonia.Controls.Primitives.OverlayLayer.GetOverlayLayer(card) ?? card.GetVisualAncestors().OfType<Panel>().Last();

        var ghost = BoardDragGhost.Show(item, new Avalonia.Point(10, 5), new Avalonia.Point(300, 200))!;
        Assert.Contains(ghost.Image, layer.Children);
        Assert.False(ghost.Image.IsHitTestVisible);                      // it never takes the drop from what is under it
        Assert.Equal(item.Bounds.Width, ghost.Image.Width);
        Assert.Equal(new Avalonia.Point(290, 195), ghost.Position);
        Assert.True(item.Opacity < 1);                                   // the card itself is dimmed meanwhile
        Assert.True(DragDrop.GetAllowDrop(window));                      // so the picture follows everywhere in the window

        ghost.MoveTo(new Avalonia.Point(500, 400));
        Assert.Equal(new Avalonia.Point(490, 395), ghost.Position);

        ghost.Dispose();
        Assert.DoesNotContain(ghost.Image, layer.Children);
        Assert.Equal(1, item.Opacity);
        Assert.False(DragDrop.GetAllowDrop(window));
        window.Close();
    }

    [Fact]
    public void Moving_a_task_to_a_day_keeps_its_time_and_length_and_gives_an_undated_task_the_whole_day()
    {
        var day = new DateTime(2026, 11, 20);
        Assert.Equal((day.AddHours(9), day.AddHours(11)),
            BoardRules.MoveToDay(true, new DateTime(2026, 11, 13, 9, 0, 0), new DateTime(2026, 11, 13, 11, 0, 0), day));
        Assert.Equal((day.AddHours(22), day.AddDays(2).AddHours(1)),
            BoardRules.MoveToDay(true, new DateTime(2026, 11, 13, 22, 0, 0), new DateTime(2026, 11, 15, 1, 0, 0), day));
        Assert.Equal((day, day.AddDays(1)), BoardRules.MoveToDay(false, DateTime.Now, DateTime.Now, day.AddHours(14)));
    }
}
