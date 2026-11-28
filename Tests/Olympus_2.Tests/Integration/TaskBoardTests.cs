using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Integration;

/// <summary>Task boards in the database: the default board, moves, undated tasks, links, the archive and board management.</summary>
public class TaskBoardTests
{
    private static CalendarTask NewTask(User assignee, string name = "Check linac output", int columnId = 0) => new()
    {
        Name = name, StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10),
        AssignedUserId = assignee.UserId!.Value, ColumnId = columnId
    };

    private static TaskBoardColumn Column(TaskBoard board, BoardColumnType type) => board.FirstOf(type)!;

    [Fact]
    public void Every_database_starts_with_one_default_board_and_a_second_start_adds_nothing()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        CalendarTaskRepository.EnsureTables();

        var board = Assert.Single(TaskBoardManager.GetBoards(includeClosed: true));
        Assert.True(board.IsDefault);
        Assert.Equal(TaskBoard.DefaultName, board.Name);
        Assert.Equal(TaskBoard.DefaultArchiveAfterDays, board.ArchiveAfterDays);
        Assert.Equal(new[] { BoardColumnType.ToDo, BoardColumnType.InProgress, BoardColumnType.Done }, board.Columns.Select(c => c.Type));
        Assert.Equal(new[] { "To do", "In progress", "Done" }, board.Columns.Select(c => c.Name));
    }

    [Fact]
    public void The_default_board_and_its_seeded_columns_have_the_uids_every_installation_computes()
    {
        using var db = TestDatabase.Create();
        Assert.Equal(TaskBoardManager.DefaultBoardUid(),
            Db.Query("SELECT Uid FROM TaskBoards WHERE IsDefault = 1", r => r.Str(0)).Single());
        var columns = Db.Query("SELECT SeedKey, Uid FROM TaskBoardColumns ORDER BY SortOrder", r => (Key: r.Str(0)!, Uid: r.Str(1)));
        Assert.Equal(3, columns.Count);
        Assert.All(columns, c => Assert.Equal(TaskBoardManager.SeededColumnUid(c.Key), c.Uid));
    }

    [Fact]
    public void Tasks_from_before_boards_are_put_on_the_default_board_by_their_state()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var open = CalendarTaskRepository.SaveTask(NewTask(admin, "Open"), [], [], admin);
        var done = CalendarTaskRepository.SaveTask(NewTask(admin, "Done"), [], [], admin);
        Db.Execute("UPDATE CalendarTasks SET IsCompleted = 1, CompletedAt = StartAt WHERE ID = $id", ("$id", done));
        Db.Execute("UPDATE CalendarTasks SET BoardID = NULL, ColumnID = NULL");   // as an older version left them

        CalendarTaskRepository.EnsureTables();

        var board = TaskBoardManager.GetDefaultBoard()!;
        Assert.Equal(Column(board, BoardColumnType.ToDo).Id, CalendarTaskRepository.GetTask(open)!.ColumnId);
        Assert.Equal(Column(board, BoardColumnType.Done).Id, CalendarTaskRepository.GetTask(done)!.ColumnId);
        Assert.Equal(board.Id, CalendarTaskRepository.GetTask(open)!.BoardId);
    }

    [Fact]
    public void A_new_task_goes_to_the_end_of_the_first_to_do_column_and_never_starts_in_done()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var board = TaskBoardManager.GetDefaultBoard()!;

        var first = CalendarTaskRepository.GetTask(CalendarTaskRepository.SaveTask(NewTask(admin, "First"), [], [], admin))!;
        var second = CalendarTaskRepository.GetTask(CalendarTaskRepository.SaveTask(NewTask(admin, "Second"), [], [], admin))!;
        var inProgress = CalendarTaskRepository.GetTask(
            CalendarTaskRepository.SaveTask(NewTask(admin, "Started", Column(board, BoardColumnType.InProgress).Id), [], [], admin))!;
        var askedForDone = CalendarTaskRepository.GetTask(
            CalendarTaskRepository.SaveTask(NewTask(admin, "Not yet", Column(board, BoardColumnType.Done).Id), [], [], admin))!;

        Assert.Equal(Column(board, BoardColumnType.ToDo).Id, first.ColumnId);
        Assert.True(second.CardOrder > first.CardOrder);
        Assert.Equal(BoardColumnType.InProgress, inProgress.ColumnType);
        Assert.Equal(BoardColumnType.ToDo, askedForDone.ColumnType);
        Assert.False(askedForDone.IsCompleted);
        Assert.Equal("Practice", first.BoardName);
        Assert.Equal("To do", first.ColumnName);
    }

    [Fact]
    public void Moving_a_card_to_done_completes_it_and_moving_it_back_reopens_it()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var physicist = AddAccount("b-phys", AccessLevels.Physicist);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var id = CalendarTaskRepository.SaveTask(NewTask(physicist), [], [], admin);

        var toDone = CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.Done).Id, 0, physicist);
        Assert.True(toDone.Moved);
        Assert.Equal(MoveEffect.Complete, toDone.Effect);
        var task = CalendarTaskRepository.GetTask(id)!;
        Assert.True(task.IsCompleted);
        Assert.NotNull(task.CompletedAt);
        Assert.True(task.IsAwaitingApproval);

        var back = CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.InProgress).Id, 0, physicist);
        Assert.Equal(MoveEffect.Reopen, back.Effect);
        task = CalendarTaskRepository.GetTask(id)!;
        Assert.False(task.IsCompleted);
        Assert.Null(task.CompletedAt);

        var audit = AuditTrail.For(CalendarTaskRepository.Entity, id.ToString());
        Assert.Contains(audit, e => e.Field == "Column" && e.OldValue == "To do" && e.NewValue == "Done");
        Assert.Contains(audit, e => e.Field == "Completed" && e.NewValue == "Yes");
        Assert.Contains(audit, e => e.Field == "Completed" && e.NewValue == "No");
        Assert.Contains(audit, e => e.Field == "Column" && e.OldValue == "Done" && e.NewValue == "In progress");
    }

    [Fact]
    public void An_approved_task_is_reopened_only_by_an_administrator_and_loses_its_approval()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var physicist = AddAccount("b-phys", AccessLevels.Physicist);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var id = CalendarTaskRepository.SaveTask(NewTask(physicist), [], [], admin);
        CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.Done).Id, 0, physicist);
        Assert.True(CalendarTaskRepository.Approve(id, admin));

        var refused = CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.ToDo).Id, 0, physicist);
        Assert.False(refused.Moved);
        Assert.Equal(BoardRules.ApprovedRefusal, refused.Refusal);
        Assert.True(CalendarTaskRepository.GetTask(id)!.IsFinished);

        Assert.True(CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.ToDo).Id, 0, admin).Moved);
        var task = CalendarTaskRepository.GetTask(id)!;
        Assert.False(task.IsCompleted);
        Assert.False(task.IsApproved);
        Assert.Null(task.ApprovedAt);
        Assert.Null(task.ApprovedByUserId);
    }

    [Fact]
    public void A_refused_move_changes_nothing()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var physicist = AddAccount("b-phys", AccessLevels.Physicist);
        var other = AddAccount("b-other", AccessLevels.Physicist);
        var client = AddAccount("b-client", AccessLevels.Client);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var id = CalendarTaskRepository.SaveTask(NewTask(physicist), [], [], admin);
        var before = CalendarTaskRepository.GetTask(id)!;

        Assert.Equal(BoardRules.NotYoursRefusal, CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.Done).Id, 0, other).Refusal);
        Assert.Equal(BoardRules.ClientRefusal, CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.Done).Id, 0, client).Refusal);
        Assert.False(CalendarTaskRepository.MoveTask(id, 987654, 0, admin).Moved);
        Assert.False(CalendarTaskRepository.MoveTask(987654, Column(board, BoardColumnType.Done).Id, 0, admin).Moved);

        var after = CalendarTaskRepository.GetTask(id)!;
        Assert.Equal(before.ColumnId, after.ColumnId);
        Assert.False(after.IsCompleted);
        Assert.Throws<UnauthorizedAccessException>(() => CalendarTaskRepository.SaveTask(NewTask(client), [], [], client));
    }

    [Fact]
    public void A_card_is_placed_at_the_position_it_is_dropped_on()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var toDo = Column(board, BoardColumnType.ToDo).Id;
        var a = CalendarTaskRepository.SaveTask(NewTask(admin, "A"), [], [], admin);
        var b = CalendarTaskRepository.SaveTask(NewTask(admin, "B"), [], [], admin);
        var c = CalendarTaskRepository.SaveTask(NewTask(admin, "C"), [], [], admin);

        string Order() => string.Concat(CalendarTaskRepository.GetBoardTasks(board.Id, DateTime.Now).Where(t => t.ColumnId == toDo).Select(t => t.Name));

        Assert.Equal("ABC", Order());
        CalendarTaskRepository.MoveTask(c, toDo, 0, admin);
        Assert.Equal("CAB", Order());
        CalendarTaskRepository.MoveTask(c, toDo, 1, admin);
        Assert.Equal("ACB", Order());
        CalendarTaskRepository.MoveTask(a, toDo, -1, admin);   // the end
        Assert.Equal("CBA", Order());

        var inProgress = Column(board, BoardColumnType.InProgress).Id;
        CalendarTaskRepository.MoveTask(b, inProgress, 0, admin);
        Assert.Equal("CA", Order());
        Assert.Equal(inProgress, CalendarTaskRepository.GetTask(b)!.ColumnId);
    }

    [Fact]
    public void Completing_from_the_calendar_moves_the_card_to_the_top_of_done()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var done = Column(board, BoardColumnType.Done).Id;
        var first = CalendarTaskRepository.SaveTask(NewTask(admin, "First"), [], [], admin);
        var second = CalendarTaskRepository.SaveTask(NewTask(admin, "Second"), [], [], admin);

        CalendarTaskRepository.MarkComplete(first, admin.UserId!.Value);
        CalendarTaskRepository.MarkComplete(second, admin.UserId.Value);

        var cards = CalendarTaskRepository.GetBoardTasks(board.Id, DateTime.Now).Where(t => t.ColumnId == done).Select(t => t.Name).ToList();
        Assert.Equal(new[] { "Second", "First" }, cards);
    }

    [Fact]
    public void A_finished_task_is_archived_after_the_boards_archive_period_and_the_sql_agrees_with_the_rule()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var id = CalendarTaskRepository.SaveTask(NewTask(admin, "Send signed report"), [], [], admin);
        var waiting = CalendarTaskRepository.SaveTask(NewTask(admin, "Awaiting approval"), [], [], admin);
        CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);
        CalendarTaskRepository.Approve(id, admin);
        CalendarTaskRepository.MarkComplete(waiting, admin.UserId.Value);
        var task = CalendarTaskRepository.GetTask(id)!;
        var finished = BoardRules.FinishedAt(true, true, task.CompletedAt, task.ApprovedAt)!.Value;

        foreach (var now in new[] { finished, finished.AddDays(13.99), finished.AddDays(14), finished.AddDays(14.01), finished.AddDays(400) })
        {
            var archived = BoardRules.IsArchived(true, true, task.CompletedAt, task.ApprovedAt, board.ArchiveAfterDays, now);
            Assert.Equal(!archived, CalendarTaskRepository.GetBoardTasks(board.Id, now).Any(t => t.Id == id));
            Assert.Equal(archived, CalendarTaskRepository.GetArchivedTasks(board.Id, null, now).Any(t => t.Id == id));
            Assert.Contains(CalendarTaskRepository.GetBoardTasks(board.Id, now), t => t.Id == waiting);   // never archived unapproved
        }

        var later = finished.AddDays(30);
        Assert.Single(CalendarTaskRepository.GetArchivedTasks(null, "signed", later));
        Assert.Empty(CalendarTaskRepository.GetArchivedTasks(null, "nothing like it", later));
        Assert.Empty(CalendarTaskRepository.GetArchivedTasks(board.Id + 50, null, later));
        Assert.Equal(finished.AddDays(14), task.ArchivesOn);
    }

    [Fact]
    public void A_task_without_a_date_is_on_its_board_and_not_on_the_calendar_until_it_is_scheduled()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var physicist = AddAccount("b-phys", AccessLevels.Physicist);
        var other = AddAccount("b-other", AccessLevels.Physicist);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var undated = NewTask(physicist, "Order phantom insert");
        undated.IsScheduled = false;
        var id = CalendarTaskRepository.SaveTask(undated, [], [], admin);

        var today = DateTime.Today;
        Assert.False(CalendarTaskRepository.GetTask(id)!.IsScheduled);
        Assert.False(CalendarTaskRepository.GetTask(id)!.IsOverdue);
        Assert.Equal("Not scheduled", CalendarTaskRepository.GetTask(id)!.CardDateText);
        Assert.Empty(CalendarTaskRepository.GetTasksForDay(today, admin));
        Assert.Empty(CalendarTaskRepository.GetTaskCountsByDay(today.AddDays(-40), today.AddDays(40), admin));
        Assert.Empty(CalendarTaskRepository.GetTasksInRange(today.AddDays(-40), today.AddDays(40), admin));
        Assert.Contains(CalendarTaskRepository.GetBoardTasks(board.Id, DateTime.Now), t => t.Id == id);
        Assert.Equal(1, CalendarTaskRepository.CountUnscheduled(admin));
        Assert.Equal(1, CalendarTaskRepository.CountUnscheduled(physicist));
        Assert.Equal(0, CalendarTaskRepository.CountUnscheduled(other));

        var day = today.AddDays(3);
        Assert.Throws<UnauthorizedAccessException>(() => CalendarTaskRepository.SetSchedule(id, day, day.AddDays(1), other));
        Assert.Throws<ArgumentException>(() => CalendarTaskRepository.SetSchedule(id, day, day, physicist));
        CalendarTaskRepository.SetSchedule(id, day, day.AddDays(1), physicist);
        Assert.Equal("Order phantom insert", Assert.Single(CalendarTaskRepository.GetTasksForDay(day, physicist)).Name);
        Assert.Single(CalendarTaskRepository.GetTasksInRange(day, day, admin));
        Assert.Equal(0, CalendarTaskRepository.CountUnscheduled(admin));

        CalendarTaskRepository.SetSchedule(id, null, null, physicist);
        Assert.Empty(CalendarTaskRepository.GetTasksForDay(day, admin));
        var audit = AuditTrail.For(CalendarTaskRepository.Entity, id.ToString());
        Assert.Contains(audit, e => e.Field == "Scheduled" && e.OldValue == "No" && e.NewValue == "Yes");
        Assert.Contains(audit, e => e.Field == "Scheduled" && e.OldValue == "Yes" && e.NewValue == "No");
    }

    [Fact]
    public void Shared_boards_show_everyones_cards_and_my_tasks_shows_only_mine()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var physicist = AddAccount("b-phys", AccessLevels.Physicist);
        var board = TaskBoardManager.GetDefaultBoard()!;
        CalendarTaskRepository.SaveTask(NewTask(physicist, "Mine"), [], [], admin);
        CalendarTaskRepository.SaveTask(NewTask(admin, "Theirs"), [], [], admin);

        Assert.Equal(2, CalendarTaskRepository.GetBoardTasks(board.Id, DateTime.Now).Count);
        Assert.Equal("Mine", Assert.Single(CalendarTaskRepository.GetTasksAssignedTo(physicist.UserId!.Value, DateTime.Now)).Name);
        Assert.Equal("Mine", Assert.Single(CalendarTaskRepository.GetTasksForDay(DateTime.Today, physicist)).Name);   // the calendar keeps its rule
    }

    [Fact]
    public void A_task_keeps_its_links_and_loses_one_when_the_unit_is_deleted()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var (site, unit) = db.AddSiteAndUnit("Providence Imaging Center", "DEMO-CT-401");
        var task = NewTask(admin, "Annual survey");
        task.UnitId = unit.id;
        var id = CalendarTaskRepository.SaveTask(task, [], [], admin);
        var siteTask = NewTask(admin, "Site visit");
        siteTask.SiteId = site.SiteID;
        var siteTaskId = CalendarTaskRepository.SaveTask(siteTask, [], [], admin);

        var read = CalendarTaskRepository.GetTask(id)!;
        Assert.Equal("DEMO-CT-401 · Providence Imaging Center", read.LinkText);
        Assert.Equal("Providence Imaging Center", CalendarTaskRepository.GetTask(siteTaskId)!.LinkText);
        Assert.Contains(unit.id!.Value, CalendarTaskRepository.OpenTaskUnitIds());
        Assert.Equal("Annual survey", Assert.Single(CalendarTaskRepository.GetTasksForUnit(unit.id.Value, DateTime.Now)).Name);
        Assert.Equal("Annual survey", Assert.Single(CalendarTaskRepository.GetOpenUnitTasks()).Name);
        Assert.Contains(AuditTrail.For(CalendarTaskRepository.Entity, id.ToString()), e => e.Action == AuditTrail.Created);

        EquipmentManager.DeleteUnit(unit.id);
        EquipmentManager.DeleteSite(site.SiteID);

        read = CalendarTaskRepository.GetTask(id)!;
        Assert.Null(read.UnitId);
        Assert.False(read.HasLink);
        Assert.Null(CalendarTaskRepository.GetTask(siteTaskId)!.SiteId);
        Assert.Empty(CalendarTaskRepository.OpenTaskUnitIds());
        DeleteChecks.AssertNoOrphans(db);
    }

    [Fact]
    public void A_unit_with_a_linked_open_task_is_scheduled_whatever_the_task_is_called()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var (_, unit) = db.AddSiteAndUnit();
        var schedule = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), DateTime.Today);
        Assert.NotEqual(WorkState.Scheduled, UnitWork.For(schedule)[unit.id!.Value]);

        var task = NewTask(admin, "Go and test that room");
        task.UnitId = unit.id;
        var id = CalendarTaskRepository.SaveTask(task, [], [], admin);
        Assert.Equal(WorkState.Scheduled, UnitWork.For(schedule)[unit.id.Value]);

        CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);
        Assert.NotEqual(WorkState.Scheduled, UnitWork.For(schedule)[unit.id.Value]);
    }

    [Fact]
    public void Only_an_administrator_changes_boards_and_a_board_keeps_a_valid_set_of_columns()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var physicist = AddAccount("b-phys", AccessLevels.Physicist);
        var project = new TaskBoard { Name = "CT replacement project", Columns = BoardRules.StarterColumns() };

        Assert.Throws<UnauthorizedAccessException>(() => TaskBoardManager.SaveBoard(project, physicist));
        var id = TaskBoardManager.SaveBoard(project, admin);
        var saved = TaskBoardManager.GetBoard(id)!;
        Assert.False(saved.IsDefault);
        Assert.Equal(3, saved.Columns.Count);
        Assert.Equal(2, TaskBoardManager.GetBoards().Count);
        Assert.True(TaskBoardManager.GetBoards()[0].IsDefault);   // the default board leads

        Assert.Throws<ArgumentException>(() => TaskBoardManager.SaveBoard(new TaskBoard { Name = "ct REPLACEMENT project", Columns = BoardRules.StarterColumns() }, admin));
        saved.Columns.RemoveAll(c => c.Type == BoardColumnType.Done);
        Assert.Throws<ArgumentException>(() => TaskBoardManager.SaveBoard(saved, admin));

        saved = TaskBoardManager.GetBoard(id)!;
        saved.Name = "CT project";
        saved.ArchiveAfterDays = 30;
        saved.Columns[1].Name = "Doing";
        saved.Columns[1].TaskLimit = 3;
        saved.Columns.Insert(2, new TaskBoardColumn { Name = "Report check", Type = BoardColumnType.Review });
        TaskBoardManager.SaveBoard(saved, admin);

        var again = TaskBoardManager.GetBoard(id)!;
        Assert.Equal("CT project", again.Name);
        Assert.Equal(30, again.ArchiveAfterDays);
        Assert.Equal(new[] { "To do", "Doing", "Report check", "Done" }, again.Columns.Select(c => c.Name));
        Assert.Equal(3, again.Columns[1].TaskLimit);
        var audit = AuditTrail.For(TaskBoardManager.Entity, id.ToString());
        Assert.Contains(audit, e => e.Action == AuditTrail.Created && e.NewValue == "CT replacement project");
        Assert.Contains(audit, e => e.Field == "Name" && e.NewValue == "CT project");
        Assert.Contains(audit, e => e.Field == "Column added" && e.NewValue == "Report check");
    }

    [Fact]
    public void A_column_that_holds_tasks_is_not_removed_and_does_not_change_between_done_and_another_type()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var inProgress = Column(board, BoardColumnType.InProgress);
        var id = CalendarTaskRepository.SaveTask(NewTask(admin, "Busy", inProgress.Id), [], [], admin);

        var without = TaskBoardManager.GetDefaultBoard()!;
        without.Columns.RemoveAll(c => c.Id == inProgress.Id);
        var error = Assert.Throws<InvalidOperationException>(() => TaskBoardManager.SaveBoard(without, admin));
        Assert.Contains("still holds 1 task", error.Message);

        var retyped = TaskBoardManager.GetDefaultBoard()!;
        retyped.Columns.Single(c => c.Id == inProgress.Id).Type = BoardColumnType.Done;
        Assert.Throws<InvalidOperationException>(() => TaskBoardManager.SaveBoard(retyped, admin));
        Assert.Equal(3, TaskBoardManager.GetDefaultBoard()!.Columns.Count);   // nothing half-saved

        CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.ToDo).Id, 0, admin);
        TaskBoardManager.SaveBoard(without, admin);
        Assert.Equal(2, TaskBoardManager.GetDefaultBoard()!.Columns.Count);
        DeleteChecks.AssertNoOrphans(db);
    }

    [Fact]
    public void A_board_is_closed_only_when_it_is_not_the_default_and_has_no_open_tasks()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var physicist = AddAccount("b-phys", AccessLevels.Physicist);
        var defaultBoard = TaskBoardManager.GetDefaultBoard()!;
        var id = TaskBoardManager.SaveBoard(new TaskBoard { Name = "Project", Columns = BoardRules.StarterColumns() }, admin);
        var project = TaskBoardManager.GetBoard(id)!;
        var task = CalendarTaskRepository.SaveTask(NewTask(admin, "On the project", Column(project, BoardColumnType.ToDo).Id), [], [], admin);

        Assert.Throws<InvalidOperationException>(() => TaskBoardManager.SetClosed(defaultBoard.Id, true, admin));
        Assert.Throws<UnauthorizedAccessException>(() => TaskBoardManager.SetClosed(id, true, physicist));
        Assert.Contains("1 task that is open or not approved yet", Assert.Throws<InvalidOperationException>(() => TaskBoardManager.SetClosed(id, true, admin)).Message);

        // A card can move to another board; then the empty board closes.
        CalendarTaskRepository.MoveTask(task, Column(defaultBoard, BoardColumnType.ToDo).Id, -1, admin);
        Assert.Equal(defaultBoard.Id, CalendarTaskRepository.GetTask(task)!.BoardId);
        TaskBoardManager.SetClosed(id, true, admin);
        Assert.Single(TaskBoardManager.GetBoards());
        Assert.Equal(2, TaskBoardManager.GetBoards(includeClosed: true).Count);
        TaskBoardManager.SetClosed(id, false, admin);
        Assert.Equal(2, TaskBoardManager.GetBoards().Count);
    }

    [Fact]
    public void A_board_with_a_task_waiting_for_approval_stays_open_and_a_closed_board_takes_no_cards()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var id = TaskBoardManager.SaveBoard(new TaskBoard { Name = "Project", Columns = BoardRules.StarterColumns() }, admin);
        var project = TaskBoardManager.GetBoard(id)!;
        var task = CalendarTaskRepository.SaveTask(NewTask(admin, "On the project", Column(project, BoardColumnType.ToDo).Id), [], [], admin);

        // Completed but not approved: on a hidden board nobody could approve it.
        CalendarTaskRepository.MarkComplete(task, admin.UserId!.Value);
        Assert.Throws<InvalidOperationException>(() => TaskBoardManager.SetClosed(id, true, admin));
        Assert.True(CalendarTaskRepository.Approve(task, admin));
        TaskBoardManager.SetClosed(id, true, admin);

        var other = CalendarTaskRepository.SaveTask(NewTask(admin, "Elsewhere"), [], [], admin);
        var before = CalendarTaskRepository.GetTask(other)!;
        var move = CalendarTaskRepository.MoveTask(other, Column(project, BoardColumnType.ToDo).Id, -1, admin);
        Assert.False(move.Moved);
        Assert.Contains("closed", move.Refusal);
        Assert.Equal(before.ColumnId, CalendarTaskRepository.GetTask(other)!.ColumnId);
    }

    [Fact]
    public void A_closed_boards_name_is_free_and_the_board_opens_again_only_while_the_name_is_still_free()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var id = TaskBoardManager.SaveBoard(new TaskBoard { Name = "Project", Columns = BoardRules.StarterColumns() }, admin);
        TaskBoardManager.SetClosed(id, true, admin);

        var second = TaskBoardManager.SaveBoard(new TaskBoard { Name = "Project", Columns = BoardRules.StarterColumns() }, admin);
        Assert.Contains("Project", Assert.Throws<InvalidOperationException>(() => TaskBoardManager.SetClosed(id, false, admin)).Message);

        var renamed = TaskBoardManager.GetBoard(second)!;
        renamed.Name = "Project 2";
        TaskBoardManager.SaveBoard(renamed, admin);
        TaskBoardManager.SetClosed(id, false, admin);
        Assert.Equal(3, TaskBoardManager.GetBoards().Count);
    }

    [Fact]
    public void Completing_from_the_calendar_records_the_column_change()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var task = CalendarTaskRepository.SaveTask(NewTask(admin), [], [], admin);

        CalendarTaskRepository.MarkComplete(task, admin.UserId!.Value);

        var change = Assert.Single(AuditTrail.For(CalendarTaskRepository.Entity, task.ToString()), e => e.Field == "Column");
        Assert.Equal("To do", change.OldValue);
        Assert.Equal("Done", change.NewValue);
    }

    [Fact]
    public void Only_an_administrator_can_approve_a_task()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var physicist = AddAccount("b-phys", AccessLevels.Physicist);
        var client = AddAccount("b-client", AccessLevels.Client);
        var board = TaskBoardManager.GetDefaultBoard()!;
        var id = CalendarTaskRepository.SaveTask(NewTask(physicist), [], [], admin);
        CalendarTaskRepository.MoveTask(id, Column(board, BoardColumnType.Done).Id, 0, physicist);

        var refused = Assert.Throws<UnauthorizedAccessException>(() => CalendarTaskRepository.Approve(id, physicist));
        Assert.Equal(CalendarTaskRepository.ApproveRefusal, refused.Message);
        Assert.Equal(BoardRules.ClientRefusal, Assert.Throws<UnauthorizedAccessException>(() => CalendarTaskRepository.Approve(id, client)).Message);
        var task = CalendarTaskRepository.GetTask(id)!;
        Assert.False(task.IsApproved);
        Assert.Null(task.ApprovedByUserId);

        Assert.True(CalendarTaskRepository.Approve(id, admin));
        Assert.Equal(admin.UserId, CalendarTaskRepository.GetTask(id)!.ApprovedByUserId);
    }

    [Fact]
    public void Approving_with_no_actor_is_refused_with_the_sentence()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var id = CalendarTaskRepository.SaveTask(NewTask(admin), [], [], admin);
        Assert.Equal(CalendarTaskRepository.ApproveRefusal,
            Assert.Throws<UnauthorizedAccessException>(() => CalendarTaskRepository.Approve(id, null!)).Message);
    }

    [Fact]
    public void A_board_save_that_fails_leaves_the_callers_board_and_columns_as_they_were()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("b-admin", AccessLevels.Administrator);
        var foreign = TaskBoardManager.GetDefaultBoard()!.Columns[0];   // a column of another board
        var project = new TaskBoard { Name = "Failing project", Columns = BoardRules.StarterColumns() };
        project.Columns.Add(new TaskBoardColumn { Id = foreign.Id, Name = "Foreign", Type = BoardColumnType.Review });

        Assert.Throws<InvalidOperationException>(() => TaskBoardManager.SaveBoard(project, admin));

        Assert.Equal(0, project.Id);
        Assert.All(project.Columns.Take(3), c => { Assert.Equal(0, c.Id); Assert.Equal(0, c.BoardId); });
        Assert.Single(TaskBoardManager.GetBoards(includeClosed: true));

        project.Columns.RemoveAt(3);
        var id = TaskBoardManager.SaveBoard(project, admin);   // the dialog's second attempt adds the board, not "no longer exists"
        Assert.Equal(id, project.Id);
        Assert.Equal(2, TaskBoardManager.GetBoards().Count);
    }
}
