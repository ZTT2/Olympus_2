using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Admin page's lists keep their rows and show an error when a reload fails, and its dialogs report failures plainly.</summary>
public class AdminLoadFailureTests
{
    [AvaloniaFact]
    public void Admin_keeps_its_accounts_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            Assert.Single(page.Users);
            Assert.False(page.Loading.HasError);

            db.RenameTable("Users", "Users_x");
            page.RefreshCommand.Execute(null);

            Assert.Single(page.Users);
            Assert.Single(page.VisibleUsers);
            Assert.True(page.Loading.HasError);

            db.RenameTable("Users_x", "Users");
            page.Loading.RetryCommand.Execute(null);

            Assert.Single(page.Users);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Admin_retry_keeps_the_account_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var otherId = UserManager.AddUser(new User { Username = "jdoe", FirstName = "Jo", LastName = "Doe", AccessLevel = AccessLevels.Physicist }, "first-pass");
            var page = new AdminViewModel();
            page.SelectedUser = page.Users.Single(u => u.Username == "Admin");

            db.RenameTable("Users", "Users_x");
            page.RefreshCommand.Execute(null);
            Assert.True(page.Loading.HasError);

            page.SelectedUser = page.Users.Single(u => u.UserId == otherId);
            db.RenameTable("Users_x", "Users");
            page.Loading.RetryCommand.Execute(null);

            Assert.False(page.Loading.HasError);
            Assert.Equal(otherId, page.SelectedUser?.UserId);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Admin_keeps_its_test_intervals_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.PracticeTab;   // read when the tab opens (ADM-09)
            var count = page.Intervals.Count;
            Assert.True(count > 0);

            db.RenameTable("TestIntervals", "TestIntervals_x");
            page.RefreshCommand.Execute(null);

            Assert.Equal(count, page.Intervals.Count);
            Assert.True(page.Loading.HasError);

            db.RenameTable("TestIntervals_x", "TestIntervals");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(count, page.Intervals.Count);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Admin_system_counts_call_the_models_table_Reference_models()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.MaintenanceTab;
            Assert.Contains(page.Counts, c => c.Label == "Reference models");
            Assert.DoesNotContain(page.Counts, c => c.Label == "Reference unit models");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_account_editor_shows_the_message_of_a_refused_save()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var editor = new UserEditorViewModel(new ShadUI.DialogManager(), null)
            {
                Username = "Admin", FirstName = "Dup", Password = "first-pass", ConfirmPassword = "first-pass"
            };
            editor.SaveCommand.Execute(null);

            Assert.Equal("The username \"Admin\" is already taken.", editor.ValidationMessage);
            Assert.Null(editor.Result);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_account_editor_does_not_save_a_client_account_whose_sites_did_not_load()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var (site, _) = db.AddSiteAndUnit();
            var clientId = UserManager.AddUser(new User { Username = "acme", FirstName = "Ann", AccessLevel = AccessLevels.Client }, "first-pass");
            ClientAccess.SetSites(clientId, [site.SiteID!.Value]);
            var client = UserManager.GetUsers().Single(u => u.UserId == clientId);

            db.RenameTable("Sites", "Sites_x");
            var editor = new UserEditorViewModel(new ShadUI.DialogManager(), client);
            Assert.True(editor.Loading.HasError);
            editor.SaveCommand.Execute(null);

            Assert.True(editor.HasValidationMessage);
            Assert.Contains("not saved", editor.ValidationMessage);
            Assert.Null(editor.Result);

            db.RenameTable("Sites_x", "Sites");
            Assert.Equal([site.SiteID!.Value], ClientAccess.GetSiteIds(clientId));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
