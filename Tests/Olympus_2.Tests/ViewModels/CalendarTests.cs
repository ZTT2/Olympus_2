using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Dashboard calendar: the task editor dialog, task visibility, marked days and the task lifecycle.</summary>
public class CalendarTests
{
    private static TestDatabase NewDatabase()
    {
        var db = TestDatabase.Create();
        return db;
    }

    private static CalendarTask NewTask(User assignee, DateTime start, DateTime end, string name = "Check linac output") => new()
    {
        Name = name, StartAt = start, EndAt = end, AssignedUserId = assignee.UserId!.Value
    };

    private static (Avalonia.Controls.Window Window, ShadUI.DialogHost Host) ShowDialogs(DashboardViewModel page)
    {
        var host = new ShadUI.DialogHost { Manager = page.Dialog };
        var window = new Avalonia.Controls.Window
        {
            Width = 1600, Height = 1000, Content = new Avalonia.Controls.Grid { Children = { host } }
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, host);
    }

    /// <summary>The task editor shown by the host's open dialog (null when none).</summary>
    private static TaskEditorViewModel? OpenEditor(ShadUI.DialogHost host)
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Avalonia.Controls.Control>().Select(c => c.DataContext)
            .OfType<TaskEditorViewModel>().FirstOrDefault();
    }

    [AvaloniaFact]
    public void Add_task_opens_the_editor_dialog_without_crashing()
    {
        // Regression: the dashboard never registered TaskEditorViewModel, so opening it threw
        // "Custom dialog with ... TaskEditorViewModel is not registered".
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;

        var dashboard = new DashboardViewModel();
        var (window, host) = ShowDialogs(dashboard);

        dashboard.AddTaskCommand.Execute(null);

        var editor = OpenEditor(host);
        Assert.NotNull(editor);
        Assert.Equal(DateTime.Today, editor.StartDate?.Date);
        window.Close();
    }

    [AvaloniaFact]
    public void Edit_task_opens_the_editor_dialog_for_admins()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin2", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var day = DateTime.Today;
        CalendarTaskRepository.SaveTask(NewTask(admin, day.AddHours(9), day.AddHours(10)), [], [], admin);

        var dashboard = new DashboardViewModel { SelectedDate = day };
        dashboard.SelectedTask = dashboard.TasksForSelectedDate.Single();
        var (window, host) = ShowDialogs(dashboard);

        dashboard.EditSelectedTaskCommand.Execute(null);

        var editor = OpenEditor(host);
        Assert.NotNull(editor);
        Assert.Equal("Check linac output", editor.Name);
        window.Close();
    }

    [AvaloniaFact]
    public void Saving_a_task_from_the_editor_puts_it_on_the_calendar()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin3", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var day = DateTime.Today.AddDays(2);

        var dashboard = new DashboardViewModel { SelectedDate = day };
        var editor = new TaskEditorViewModel(null, day, dashboard.Dialog)
        {
            Name = "Annual survey",
            StartDate = day,
            StartTime = TimeSpan.FromHours(13),
            EndDate = day,
            EndTime = TimeSpan.FromHours(15),
        };
        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ErrorMessage);
        Assert.Equal(day.AddHours(13), editor.SavedStartAt);

        var saved = CalendarTaskRepository.GetTasksForDay(day, admin);
        Assert.Equal("Annual survey", Assert.Single(saved).Name);
        Assert.Contains(day, CalendarTaskRepository.GetTaskCountsByDay(day, day, admin).Keys);
    }

    [AvaloniaFact]
    public void Editor_rejects_a_task_that_ends_before_it_starts()
    {
        using var db = NewDatabase();
        GlobalConfig.currentUser = AddAccount("cal-admin4", AccessLevels.Administrator);
        var day = DateTime.Today;

        var editor = new TaskEditorViewModel(null, day, new ShadUI.DialogManager())
        {
            Name = "Backwards",
            StartDate = day, StartTime = TimeSpan.FromHours(10),
            EndDate = day, EndTime = TimeSpan.FromHours(9),
        };
        editor.SaveCommand.Execute(null);

        Assert.Equal("The end must be after the start.", editor.ErrorMessage);
        Assert.Empty(CalendarTaskRepository.GetTasksForDay(day, GlobalConfig.currentUser!));
    }

    [Fact]
    public void Multi_day_tasks_mark_every_day_they_cover_but_not_the_midnight_they_end_on()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin5", AccessLevels.Administrator);
        var first = new DateTime(2026, 11, 10);
        CalendarTaskRepository.SaveTask(NewTask(admin, first.AddHours(15), first.AddDays(2)), [], [], admin);

        var days = CalendarTaskRepository.GetTaskCountsByDay(first.AddDays(-5), first.AddDays(10), admin).Keys;

        Assert.Equal(new[] { first, first.AddDays(1) }, days.OrderBy(d => d).ToArray());
        Assert.Empty(CalendarTaskRepository.GetTasksForDay(first.AddDays(2), admin));
    }

    [Fact]
    public void Non_admins_see_only_their_tasks_and_cannot_assign_or_edit_others()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin6", AccessLevels.Administrator);
        var physicist = AddAccount("cal-phys", AccessLevels.Physicist);
        var other = AddAccount("cal-phys2", AccessLevels.Physicist);
        var day = DateTime.Today;

        CalendarTaskRepository.SaveTask(NewTask(physicist, day.AddHours(9), day.AddHours(10), "Mine"), [], [], physicist);
        CalendarTaskRepository.SaveTask(NewTask(other, day.AddHours(11), day.AddHours(12), "Theirs"), [], [], admin);

        Assert.Equal("Mine", Assert.Single(CalendarTaskRepository.GetTasksForDay(day, physicist)).Name);
        Assert.Equal(2, CalendarTaskRepository.GetTasksForDay(day, admin).Count);

        // Assigning to someone else, or editing someone else's task, is admin-only. A physicist edits their own.
        Assert.Throws<UnauthorizedAccessException>(() =>
            CalendarTaskRepository.SaveTask(NewTask(other, day.AddHours(13), day.AddHours(14)), [], [], physicist));
        var theirs = CalendarTaskRepository.GetTasksForDay(day, admin).Single(t => t.Name == "Theirs");
        Assert.Throws<UnauthorizedAccessException>(() =>
            CalendarTaskRepository.SaveTask(theirs, [], [], physicist));
        theirs.AssignedUserId = physicist.UserId!.Value;   // nor may a physicist take over someone else's task
        Assert.Throws<UnauthorizedAccessException>(() =>
            CalendarTaskRepository.SaveTask(theirs, [], [], physicist));

        var mine = CalendarTaskRepository.GetTasksForDay(day, physicist).Single();
        mine.Name = "Mine, renamed";
        CalendarTaskRepository.SaveTask(mine, [], [], physicist);
        Assert.Equal("Mine, renamed", CalendarTaskRepository.GetTask(mine.Id)!.Name);
    }

    [Fact]
    public void A_finished_task_leaves_the_calendar_and_stays_on_its_board()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin7", AccessLevels.Administrator);
        var physicist = AddAccount("cal-phys3", AccessLevels.Physicist);
        var day = DateTime.Today;

        var a = CalendarTaskRepository.SaveTask(NewTask(physicist, day.AddHours(9), day.AddHours(10), "A"), [], [], admin);
        Assert.False(CalendarTaskRepository.MarkComplete(a, physicist.UserId!.Value));
        Assert.True(CalendarTaskRepository.Approve(a, admin));
        var finished = CalendarTaskRepository.GetTask(a);
        Assert.NotNull(finished);                                            // kept: no task is deleted for being finished
        Assert.True(finished.IsFinished);
        Assert.Equal(Olympus_2.Models.Boards.BoardColumnType.Done, finished.ColumnType);
        Assert.DoesNotContain(CalendarTaskRepository.GetTasksForDay(day, admin), t => t.Id == a);
        Assert.Contains(CalendarTaskRepository.GetBoardTasks(finished.BoardId, DateTime.Now), t => t.Id == a);

        var b = CalendarTaskRepository.SaveTask(NewTask(physicist, day.AddHours(11), day.AddHours(12), "B"), [], [], admin);
        Assert.False(CalendarTaskRepository.Approve(b, admin));   // not completed yet: no effect
        Assert.NotNull(CalendarTaskRepository.GetTask(b));
        Assert.False(CalendarTaskRepository.MarkComplete(b, physicist.UserId!.Value));
        Assert.True(CalendarTaskRepository.Approve(b, admin));
        Assert.True(CalendarTaskRepository.GetTask(b)!.IsFinished);
        Assert.Empty(CalendarTaskRepository.GetTasksForDay(day, admin));
        Assert.Empty(CalendarTaskRepository.GetTaskCountsByDay(day, day, admin));
    }

    [Fact]
    public void Only_the_assigned_user_can_complete_a_task()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin8", AccessLevels.Administrator);
        var physicist = AddAccount("cal-phys4", AccessLevels.Physicist);
        var day = DateTime.Today;

        var id = CalendarTaskRepository.SaveTask(NewTask(physicist, day.AddHours(9), day.AddHours(10)), [], [], admin);
        CalendarTaskRepository.MarkComplete(id, admin.UserId!.Value);   // not the assignee

        Assert.False(CalendarTaskRepository.GetTask(id)!.IsCompleted);
    }

    [AvaloniaFact]
    public void Dashboard_opens_on_today_with_its_tasks_loaded_and_selected()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin9", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var today = DateTime.Today;
        CalendarTaskRepository.SaveTask(NewTask(admin, today.AddHours(9), today.AddHours(10), "Morning QC"), [], [], admin);

        var dashboard = new DashboardViewModel();

        Assert.Equal("Morning QC", Assert.Single(dashboard.TasksForSelectedDate).Name);
        Assert.Equal("Morning QC", dashboard.SelectedTask?.Name);
        Assert.True(dashboard.HasTasksForSelectedDate);
    }

    [AvaloniaFact]
    public void Month_grid_has_six_weeks_starting_sunday_and_counts_tasks_per_day()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin10", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var day = new DateTime(2026, 11, 18);
        CalendarTaskRepository.SaveTask(NewTask(admin, day.AddHours(9), day.AddHours(10), "A"), [], [], admin);
        CalendarTaskRepository.SaveTask(NewTask(admin, day.AddHours(13), day.AddDays(1).AddHours(12), "B"), [], [], admin);

        var dashboard = new DashboardViewModel { SelectedDate = day };

        Assert.Equal(42, dashboard.CalendarDays.Count);
        Assert.Equal(DayOfWeek.Sunday, dashboard.CalendarDays[0].Date.DayOfWeek);
        Assert.Equal(new DateTime(2026, 11, 1), dashboard.CalendarDays[0].Date);   // 1 Nov 2026 is a Sunday
        Assert.Equal(new DateTime(2026, 12, 12), dashboard.CalendarDays[41].Date);
        Assert.Equal("November 2026", dashboard.MonthTitle);
        Assert.Equal(2, dashboard.CalendarDays.Single(c => c.Date == day).TaskCount);
        Assert.Equal(1, dashboard.CalendarDays.Single(c => c.Date == day.AddDays(1)).TaskCount);
        Assert.True(dashboard.CalendarDays.Single(c => c.Date == day).IsSelected);
        Assert.Equal(1, dashboard.CalendarDays.Count(c => c.IsSelected));
        Assert.True(dashboard.CalendarDays[0].IsCurrentMonth);
        Assert.False(dashboard.CalendarDays[41].IsCurrentMonth);
    }

    [AvaloniaFact]
    public void Month_navigation_and_day_selection_keep_grid_and_agenda_in_step()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin11", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var dashboard = new DashboardViewModel { SelectedDate = new DateTime(2026, 11, 6) };

        dashboard.NextMonthCommand.Execute(null);
        Assert.Equal("December 2026", dashboard.MonthTitle);
        Assert.Equal(new DateTime(2026, 11, 6), dashboard.SelectedDate);   // browsing doesn't change the day

        var dec24 = dashboard.CalendarDays.Single(c => c.Date == new DateTime(2026, 12, 24));
        dashboard.SelectDayCommand.Execute(dec24);
        Assert.Equal(dec24.Date, dashboard.SelectedDate);
        Assert.True(dashboard.CalendarDays.Single(c => c.Date == dec24.Date).IsSelected);

        // Picking a grey day from the next month moves the grid to that month.
        var jan2 = dashboard.CalendarDays.Single(c => c.Date == new DateTime(2027, 1, 2));
        dashboard.SelectDayCommand.Execute(jan2);
        Assert.Equal("January 2027", dashboard.MonthTitle);

        dashboard.GoToTodayCommand.Execute(null);
        Assert.Equal(DateTime.Today, dashboard.SelectedDate);
    }

    [AvaloniaFact]
    public void All_day_tasks_cover_whole_days_and_reopen_as_all_day()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin12", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var day = new DateTime(2026, 12, 1);

        var editor = new TaskEditorViewModel(null, day, new ShadUI.DialogManager())
        {
            Name = "Site visit", IsAllDay = true, StartDate = day, EndDate = day.AddDays(1),
        };
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ErrorMessage);

        var task = CalendarTaskRepository.GetTask(editor.SavedTaskId!.Value)!;
        Assert.Equal(day, task.StartAt);
        Assert.Equal(day.AddDays(2), task.EndAt);
        Assert.Equal(new[] { day, day.AddDays(1) }, CalendarTaskRepository.GetTaskCountsByDay(day, day.AddDays(5), admin).Keys.OrderBy(d => d));

        var reopened = new TaskEditorViewModel(task, day, new ShadUI.DialogManager());
        Assert.True(reopened.IsAllDay);
        Assert.Equal(day.AddDays(1), reopened.EndDate);
    }

    [AvaloniaFact]
    public void Moving_the_start_keeps_the_task_length()
    {
        using var db = NewDatabase();
        GlobalConfig.currentUser = AddAccount("cal-admin13", AccessLevels.Administrator);
        var day = new DateTime(2026, 12, 3);

        var editor = new TaskEditorViewModel(null, day, new ShadUI.DialogManager());   // 9:00 – 10:00
        editor.StartTime = TimeSpan.FromHours(14);
        Assert.Equal(TimeSpan.FromHours(15), editor.EndTime);

        editor.StartDate = day.AddDays(2);
        Assert.Equal(day.AddDays(2), editor.EndDate);
        Assert.Equal("2:00 PM", editor.StartTimeOption?.Label);
    }

    [AvaloniaFact]
    public void Deleting_a_task_removes_it_and_is_admin_only()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin14", AccessLevels.Administrator);
        var physicist = AddAccount("cal-phys5", AccessLevels.Physicist);
        var day = DateTime.Today;
        var id = CalendarTaskRepository.SaveTask(NewTask(physicist, day.AddHours(9), day.AddHours(10)), [], [], admin);

        Assert.Throws<UnauthorizedAccessException>(() => CalendarTaskRepository.DeleteTask(id, physicist));
        CalendarTaskRepository.DeleteTask(id, admin);
        Assert.Null(CalendarTaskRepository.GetTask(id));
    }

    [Fact]
    public void Client_accounts_are_not_offered_as_assignees()
    {
        using var db = NewDatabase();
        AddAccount("cal-admin15", AccessLevels.Administrator);
        AddAccount("cal-phys6", AccessLevels.Physicist);
        AddAccount("cal-client", AccessLevels.Client);

        var names = CalendarTaskRepository.GetUsers().Select(u => u.Username).ToList();
        Assert.Contains("cal-phys6", names);
        Assert.DoesNotContain("cal-client", names);
    }

    [AvaloniaFact]
    public void Selecting_a_task_whose_images_cannot_be_read_shows_the_load_error_instead_of_throwing()
    {
        using var db = NewDatabase();
        var admin = AddAccount("cal-admin-att", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var day = DateTime.Today;
        CalendarTaskRepository.SaveTask(NewTask(admin, day.AddHours(9), day.AddHours(10)), [], [], admin);
        var dashboard = new DashboardViewModel { SelectedDate = day };
        var task = dashboard.TasksForSelectedDate.Single();
        Assert.False(dashboard.Loading.HasError);

        db.RenameTable("CalendarTaskAttachments", "CalendarTaskAttachments_x");
        dashboard.SelectedTask = null;
        dashboard.SelectedTask = task;

        Assert.True(dashboard.Loading.HasError);
        Assert.Empty(dashboard.SelectedTaskAttachments);

        db.RenameTable("CalendarTaskAttachments_x", "CalendarTaskAttachments");
        dashboard.Loading.RetryCommand.Execute(null);
        Assert.False(dashboard.Loading.HasError);
    }
}
