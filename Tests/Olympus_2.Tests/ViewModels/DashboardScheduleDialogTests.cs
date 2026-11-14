using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Hosts a Dashboard's dialogs in a plain window and finds the task editor it shows.</summary>
internal static class ScheduleDialogs
{
    public static (Window Window, ShadUI.DialogHost Host) Show(DashboardViewModel page)
    {
        var host = new ShadUI.DialogHost { Manager = page.Dialog };
        var window = new Window { Width = 1600, Height = 1000, Content = new Grid { Children = { host } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, host);
    }

    /// <summary>The task editor shown by the host's open dialog (null when none).</summary>
    public static TaskEditorViewModel? Editor(ShadUI.DialogHost host)
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext)
            .OfType<TaskEditorViewModel>().FirstOrDefault();
    }
}

/// <summary>
/// The worklist's Schedule button (and the overdue row's calendar button) opens the same New task dialog as the
/// Schedule panel's New task, pre-filled from the row; nothing is saved until Add task.
/// </summary>
public class DashboardScheduleDialogTests
{
    private static User SignInAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        return admin;
    }

    /// <summary>One unit due soon, one overdue and one never tested.</summary>
    private static void SeedUnits()
    {
        var today = DateTime.Today;
        var site = TestingTestData.AddSite("Schedule Site");
        var soon = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-SOON", null);
        var late = TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-LATE", null);
        TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-NEVER", null);
        TestingTestData.CompleteSession(soon, today.AddMonths(-12).AddDays(5));
        TestingTestData.CompleteSession(late, today.AddMonths(-14));
    }

    private static DueItem Due(DashboardViewModel dashboard, string serial) =>
        dashboard.DueUnits.Single(i => i.Unit.SerialNumber == serial);

    [AvaloniaFact]
    public void Schedule_opens_the_task_dialog_and_creates_nothing_yet()
    {
        using var db = TestDatabase.Create();
        var admin = SignInAdmin(db);
        try
        {
            SeedUnits();
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);
            var soon = Due(dashboard, "SN-SOON");
            var row = dashboard.WorklistItems.Single(i => i.Unit?.Unit.SerialNumber == "SN-SOON");

            dashboard.RunWorkActionCommand.Execute(row);

            Assert.NotNull(ScheduleDialogs.Editor(host));
            Assert.False(TestSchedule.HasOpenTask(soon.TaskName));
            Assert.Empty(CalendarTaskRepository.GetTasksForDay(soon.NextDue!.Value.Date, admin));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_dialog_is_pre_filled_from_the_row_with_the_due_date()
    {
        using var db = TestDatabase.Create();
        var admin = SignInAdmin(db);
        try
        {
            SeedUnits();
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);
            var soon = Due(dashboard, "SN-SOON");

            dashboard.ScheduleDueTestCommand.Execute(soon);

            var editor = ScheduleDialogs.Editor(host)!;
            Assert.True(editor.IsNew);
            Assert.Equal("New task", editor.Title);
            Assert.Equal(soon.TaskName, editor.Name);
            Assert.True(editor.IsNameLocked);   // renaming it would break the link to the unit's test
            Assert.Equal($"{soon.Detail} · {soon.StateText}", editor.Description);
            Assert.True(editor.IsAllDay);
            Assert.Equal(soon.NextDue!.Value.Date, editor.StartDate);
            Assert.Equal(soon.NextDue.Value.Date, editor.EndDate);
            Assert.Equal(admin.UserId, editor.AssignedUser?.UserId);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void An_overdue_or_never_tested_unit_defaults_to_today()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            SeedUnits();
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);

            foreach (var serial in new[] { "SN-LATE", "SN-NEVER" })
            {
                var item = Due(dashboard, serial);
                dashboard.ScheduleDueTestCommand.Execute(item);
                var editor = ScheduleDialogs.Editor(host)!;
                Assert.Equal(item.TaskName, editor.Name);
                Assert.Equal(DateTime.Today, editor.StartDate);
                Assert.Equal(DateTime.Today, editor.EndDate);
                editor.CancelCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
            }
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Adding_the_task_creates_exactly_one_task_like_the_old_direct_path()
    {
        using var db = TestDatabase.Create();
        var admin = SignInAdmin(db);
        try
        {
            SeedUnits();
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);
            var soon = Due(dashboard, "SN-SOON");
            var day = soon.NextDue!.Value.Date;

            dashboard.ScheduleDueTestCommand.Execute(soon);
            ScheduleDialogs.Editor(host)!.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var task = Assert.Single(CalendarTaskRepository.GetTasksForDay(day, admin));
            Assert.Equal(soon.TaskName, task.Name);
            Assert.Equal($"{soon.Detail} · {soon.StateText}", task.Description);
            Assert.Equal(day, task.StartAt);
            Assert.Equal(day.AddDays(1), task.EndAt);
            Assert.Equal(admin.UserId, task.AssignedUserId);
            Assert.True(TestSchedule.HasOpenTask(soon.TaskName));
            Assert.Equal(day, dashboard.SelectedDate);
            Assert.Contains(dashboard.TasksForSelectedDate, t => t.Name == soon.TaskName);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Cancelling_the_dialog_creates_no_task()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            SeedUnits();
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);
            var soon = Due(dashboard, "SN-SOON");

            dashboard.ScheduleDueTestCommand.Execute(soon);
            ScheduleDialogs.Editor(host)!.CancelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(TestSchedule.HasOpenTask(soon.TaskName));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_test_already_on_the_schedule_does_not_open_the_dialog()
    {
        using var db = TestDatabase.Create();
        var admin = SignInAdmin(db);
        try
        {
            SeedUnits();
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);
            var soon = Due(dashboard, "SN-SOON");
            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = soon.TaskName, StartAt = DateTime.Today, EndAt = DateTime.Today.AddDays(1),
                AssignedUserId = admin.UserId!.Value, AssignedUserName = admin.DisplayName
            }, [], [], admin);

            dashboard.ScheduleDueTestCommand.Execute(soon);

            Assert.Null(ScheduleDialogs.Editor(host));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void New_task_still_opens_an_empty_dialog()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);

            dashboard.AddTaskCommand.Execute(null);

            var editor = ScheduleDialogs.Editor(host)!;
            Assert.True(editor.IsNew);
            Assert.Equal(string.Empty, editor.Name);
            Assert.False(editor.IsNameLocked);
            Assert.Null(editor.Description);
            Assert.False(editor.IsAllDay);
            Assert.Equal(DateTime.Today, editor.StartDate);
            Assert.Equal(TimeSpan.FromHours(9), editor.StartTime);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
