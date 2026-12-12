using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Adding and changing tasks from the Dashboard's calendar: before this, the calendar had no way to add a task at all (the user's
/// bug report), and a task's only action was Open on Boards.
/// </summary>
public class DashboardCalendarEditTests
{
    private static DashboardViewModel SignedInDashboard(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        return new DashboardViewModel();
    }

    [AvaloniaFact]
    public void Add_Task_on_a_day_opens_the_task_editor_on_that_day_and_the_saved_task_shows_under_the_calendar()
    {
        using var db = TestDatabase.Create();
        try
        {
            var dashboard = SignedInDashboard(db);
            Assert.True(dashboard.CanAddCalendarTasks);
            var day = dashboard.CalendarDays.First(c => c.IsCurrentMonth && c.Date != DateTime.Today);

            dashboard.AddCalendarTaskCommand.Execute(day);

            var editor = Assert.IsType<TaskEditorViewModel>(dashboard.LastTaskEditor);
            Assert.True(editor.IsNew);
            Assert.Equal(day.Date, editor.StartDate?.Date);
            Assert.Equal(day.Date, dashboard.CalendarDay);
            editor.Name = "Calibrate the meter";
            editor.SaveCommand.Execute(null);
            Assert.Null(editor.ErrorMessage);

            var saved = CalendarTaskRepository.GetTasksInRange(day.Date, day.Date, GlobalConfig.currentUser!).Single();
            Assert.Equal("Calibrate the meter", saved.Name);
            dashboard.RefreshCommand.Execute(null);
            Assert.Contains(dashboard.SelectedDayTasks, t => t.Id == saved.Id);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_tasks_menu_marks_your_own_task_done_and_offers_delete_to_an_administrator()
    {
        using var db = TestDatabase.Create();
        try
        {
            var dashboard = SignedInDashboard(db);
            var admin = GlobalConfig.currentUser!;
            var board = TaskBoardManager.GetDefaultBoard()!;
            var id = CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Order toner", StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10), IsScheduled = true,
                AssignedUserId = admin.UserId!.Value, ColumnId = board.FirstOf(BoardColumnType.ToDo)!.Id
            }, [], [], admin);
            dashboard.RefreshCommand.Execute(null);

            var item = dashboard.SelectedDayTasks.Single(t => t.Id == id);
            Assert.True(item.CanMarkDone);
            Assert.True(item.CanDelete);

            dashboard.EditAgendaTaskCommand.Execute(item);
            Assert.False(Assert.IsType<TaskEditorViewModel>(dashboard.LastTaskEditor).IsNew);

            dashboard.MarkAgendaTaskDoneCommand.Execute(item);
            Assert.True(CalendarTaskRepository.GetTask(id)!.IsCompleted);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
