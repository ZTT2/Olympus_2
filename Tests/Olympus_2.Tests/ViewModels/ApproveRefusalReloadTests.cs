using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>WP-74: after Approve refuses a task approved or deleted elsewhere, the Boards page and the Dashboard read their tasks again.</summary>
public class ApproveRefusalReloadTests
{
    private static int CompletedTask(User admin, string name)
    {
        var board = TaskBoardManager.GetDefaultBoard()!;
        var id = CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = name, StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10),
            AssignedUserId = admin.UserId!.Value, ColumnId = board.FirstOf(BoardColumnType.ToDo)!.Id,
        }, [], [], admin);
        CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);
        return id;
    }

    private static BoardCardViewModel Card(BoardsViewModel page, string title) =>
        page.Board.Columns.SelectMany(c => c.Cards).Single(c => c.Title == title);

    [AvaloniaFact]
    public void The_boards_page_shows_a_card_approved_elsewhere_as_approved()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = AddAccount("reload-admin1", AccessLevels.Administrator);
        var other = AddAccount("reload-admin2", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var id = CompletedTask(admin, "Send report");
        var page = new BoardsViewModel();
        var stale = Card(page, "Send report");
        Assert.NotEqual("Approved", stale.Flag);
        CalendarTaskRepository.Approve(id, other);                       // approved elsewhere after the page loaded

        page.ApproveCardCommand.Execute(stale);

        Assert.Equal("Approved", Card(page, "Send report").Flag);
        Assert.Equal(other.UserId, CalendarTaskRepository.GetTask(id)!.ApprovedByUserId);
    }

    [AvaloniaFact]
    public void The_dashboard_drops_a_task_deleted_elsewhere_from_the_day()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var admin = AddAccount("reload-admin3", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var id = CompletedTask(admin, "Check linac output");
        var dashboard = new DashboardViewModel { SelectedDate = DateTime.Today };
        dashboard.SelectedTask = dashboard.TasksForSelectedDate.Single();
        Assert.True(dashboard.CanApproveSelectedTask);
        CalendarTaskRepository.DeleteTask(id, admin);                    // deleted elsewhere after the dashboard loaded

        dashboard.ApproveSelectedCommand.Execute(null);

        Assert.Empty(dashboard.TasksForSelectedDate);
    }
}
