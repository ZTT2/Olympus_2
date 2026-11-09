using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// A failed read on the Dashboard, Home or Settings shows the error banner and keeps what was on screen: a failure no
/// longer looks like an empty page.
/// </summary>
public class DashboardLoadFailureTests
{
    private static User SignInAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        return admin;
    }

    private static void AddTask(User assignee, DateTime day, string name) =>
        CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = name, StartAt = day.AddHours(9), EndAt = day.AddHours(10), AssignedUserId = assignee.UserId!.Value
        }, [], [], assignee);

    [AvaloniaFact]
    public void Dashboard_keeps_its_day_tasks_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        var admin = SignInAdmin(db);
        try
        {
            AddTask(admin, DateTime.Today, "First");
            var page = new DashboardViewModel();
            Assert.Single(page.TasksForSelectedDate);
            Assert.False(page.Loading.HasError);

            db.RenameTable("CalendarTasks", "CalendarTasks_x");
            page.RefreshSchedule();

            Assert.Single(page.TasksForSelectedDate);
            Assert.Equal(42, page.CalendarDays.Count);
            Assert.True(page.Loading.HasError);

            db.RenameTable("CalendarTasks_x", "CalendarTasks");
            page.Loading.RetryCommand.Execute(null);

            Assert.Single(page.TasksForSelectedDate);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Dashboard_retry_keeps_the_task_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        var admin = SignInAdmin(db);
        try
        {
            AddTask(admin, DateTime.Today, "First");
            AddTask(admin, DateTime.Today.AddHours(2), "Second");
            var page = new DashboardViewModel();
            Assert.Equal(2, page.TasksForSelectedDate.Count);

            db.RenameTable("CalendarTasks", "CalendarTasks_x");
            page.RefreshSchedule();
            Assert.True(page.Loading.HasError);

            var chosen = page.TasksForSelectedDate.Last();
            page.SelectedTask = chosen;
            db.RenameTable("CalendarTasks_x", "CalendarTasks");
            page.Loading.RetryCommand.Execute(null);

            Assert.False(page.Loading.HasError);
            Assert.Equal(chosen.Id, page.SelectedTask?.Id);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Dashboard_clears_the_day_and_the_month_when_another_one_fails_to_load()
    {
        using var db = TestDatabase.Create();
        var admin = SignInAdmin(db);
        try
        {
            AddTask(admin, DateTime.Today, "First");
            var page = new DashboardViewModel();
            Assert.Single(page.TasksForSelectedDate);
            Assert.Equal(42, page.CalendarDays.Count);

            db.RenameTable("CalendarTasks", "CalendarTasks_x");
            page.SelectedDate = DateTime.Today.AddMonths(1);

            Assert.Empty(page.TasksForSelectedDate);
            Assert.Empty(page.CalendarDays);
            Assert.Null(page.SelectedTask);
            Assert.True(page.Loading.HasError);

            db.RenameTable("CalendarTasks_x", "CalendarTasks");
            page.Loading.RetryCommand.Execute(null);

            Assert.False(page.Loading.HasError);
            Assert.Equal(42, page.CalendarDays.Count);
            Assert.Equal("Nothing scheduled", page.TaskSummary);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Dashboard_shows_an_error_and_recovers_when_the_units_cannot_be_read()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            db.AddSiteAndUnit("Site 1", "SN-1");
            db.RenameTable("Units", "Units_x");
            var page = new DashboardViewModel();

            Assert.True(page.Loading.HasError);
            Assert.Equal(0, page.UnitCount);

            db.RenameTable("Units_x", "Units");
            page.Loading.RetryCommand.Execute(null);

            Assert.False(page.Loading.HasError);
            Assert.Equal(1, page.UnitCount);
            Assert.Equal(1, page.SiteCount);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Home_does_not_rebuild_a_failed_search_index_on_every_keystroke()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            db.AddSiteAndUnit("Searchable Site", "SN-1");
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));

            db.RenameTable("Sites", "Sites_x");
            home.SearchText = "S";
            Assert.True(home.Loading.HasError);

            // The read works again, but only focus or Retry may re-run the build: typing must not.
            db.RenameTable("Sites_x", "Sites");
            home.SearchText = "Se";
            home.SearchText = "Sea";

            Assert.True(home.Loading.HasError);
            Assert.Empty(home.SearchResults);

            home.Loading.RetryCommand.Execute(null);
            home.SearchText = "Searchable";
            Assert.Contains(home.SearchResults, hit => hit.Kind == SearchHit.Site);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Home_shows_an_error_when_the_search_index_cannot_be_read_and_recovers_on_retry()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            db.AddSiteAndUnit("Searchable Site", "SN-1");
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            home.RefreshSearchIndex();
            Assert.False(home.Loading.HasError);

            db.RenameTable("Sites", "Sites_x");
            home.RefreshSearchIndex();
            Assert.True(home.Loading.HasError);

            db.RenameTable("Sites_x", "Sites");
            home.Loading.RetryCommand.Execute(null);
            Assert.False(home.Loading.HasError);

            home.SearchText = "Searchable";
            Assert.Contains(home.SearchResults, hit => hit.Kind == SearchHit.Site);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Home_search_finds_nothing_but_does_not_crash_while_the_index_cannot_be_read()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            db.AddSiteAndUnit("Searchable Site", "SN-1");
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            db.RenameTable("Sites", "Sites_x");

            home.SearchText = "Searchable";

            Assert.Empty(home.SearchResults);
            Assert.True(home.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Settings_shows_an_error_when_the_account_cannot_be_read_and_recovers_on_retry()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            db.RenameTable("Users", "Users_x");
            var page = new SettingsViewModel();
            Assert.True(page.Loading.HasError);

            db.RenameTable("Users_x", "Users");
            page.Loading.RetryCommand.Execute(null);

            Assert.False(page.Loading.HasError);
            Assert.Equal("Admin", page.Username);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
