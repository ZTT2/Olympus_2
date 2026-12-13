using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Boards as the planning page (wave 4): the header's view tabs and board picker, the task side sheet, and the jumps from other pages.</summary>
public class BoardsPlanningTests
{
    private static int AddTask(User user, string name)
    {
        var board = TaskBoardManager.GetDefaultBoard()!;
        return CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = name, StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10), IsScheduled = true,
            AssignedUserId = user.UserId!.Value, ColumnId = board.FirstOf(BoardColumnType.ToDo)!.Id
        }, [], [], user);
    }

    [AvaloniaFact]
    public void The_tabs_are_views_and_the_board_is_chosen_in_the_header()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = AddAccount("bpl-admin", AccessLevels.Administrator);
        var page = new BoardsViewModel();

        Assert.Equal(new[] { "Board", "My tasks", "Unit pipeline", "Archive", "Timeline", "Visit Deliverables" }, page.ViewTabs.Select(t => t.Title));
        Assert.Equal(new[] { "Practice" }, page.BoardChoices.Select(b => b.Title));
        Assert.Equal(BoardTabKind.Board, page.SelectedView?.Kind);
        Assert.Equal("Practice", page.SelectedBoardChoice?.Title);

        page.SelectedView = page.ViewTabs.Single(t => t.Kind == BoardTabKind.Archive);
        Assert.True(page.IsArchive);
        page.SelectedView = page.ViewTabs.Single(t => t.Kind == BoardTabKind.Board);
        Assert.True(page.IsTaskBoard);
        Assert.Equal("Practice", page.SelectedTab?.Title);
    }

    [AvaloniaFact]
    public void New_task_opens_in_the_side_sheet_and_saving_puts_the_card_on_the_board()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = AddAccount("bpl-admin", AccessLevels.Administrator);
        var page = new BoardsViewModel();

        page.AddTaskCommand.Execute(null);
        var editor = Assert.IsType<TaskEditorViewModel>(page.Sheet.Editor);
        Assert.True(editor.IsNew);
        Assert.False(editor.IsDirty);
        editor.Name = "Order phantom insert";
        Assert.True(editor.IsDirty);
        editor.SaveCommand.Execute(null);

        Assert.False(page.Sheet.IsOpen);
        Assert.Contains(page.Board.Columns.SelectMany(c => c.Cards), c => c.Title == "Order phantom insert");
    }

    [AvaloniaFact]
    public void A_task_asked_for_by_id_opens_in_the_sheet_and_delete_closes_it_without_deleting_until_confirmed()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bpl-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var id = AddTask(admin, "Annual survey");
        var page = new BoardsViewModel();
        page.SelectedView = page.ViewTabs.Single(t => t.Kind == BoardTabKind.Archive);

        page.Show(BoardsRequest.Task(id));

        Assert.True(page.IsTaskBoard);   // on the task's own board
        Assert.Equal(id, page.Sheet.Editor?.TaskId);
        Assert.Equal("Annual survey", page.Sheet.Editor?.SheetTitle);
        Assert.True(page.Sheet.Editor!.CanDelete);
        page.Sheet.Editor.RequestDeleteCommand.Execute(null);

        Assert.False(page.Sheet.IsOpen);
        Assert.NotNull(CalendarTaskRepository.GetTask(id));   // the confirmation deletes, not the sheet
    }

    [AvaloniaFact]
    public void A_week_asked_for_shows_on_the_week_strip_of_a_board_tab()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = AddAccount("bpl-admin", AccessLevels.Administrator);
        var page = new BoardsViewModel();
        page.SelectedView = page.ViewTabs.Single(t => t.Kind == BoardTabKind.UnitPipeline);

        page.OpenWeek(new DateTime(2027, 3, 12));   // a Friday

        Assert.True(page.ShowsTaskTools);
        Assert.Equal(new DateTime(2027, 3, 8), page.WeekStart);
        Assert.True(page.CanPlanWeek);
    }
}
