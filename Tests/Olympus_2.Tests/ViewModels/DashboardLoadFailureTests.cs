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
            Assert.DoesNotContain(home.SearchResults, hit => hit.Kind is SearchHit.Site or SearchHit.Unit or SearchHit.Test);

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
    public void Settings_shows_an_error_when_the_account_cannot_be_read_and_recovers_on_retry()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            db.RenameTable("Users", "Users_x");
            var page = new SettingsViewModel();
            page.ShowSection(SettingsViewModel.ProfileSection);   // the profile is read when its section is first shown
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
