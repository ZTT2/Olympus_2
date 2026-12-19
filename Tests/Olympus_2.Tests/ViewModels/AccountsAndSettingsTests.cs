using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ViewModels;

public class UserModelTests
{
    [Fact]
    public void Display_names_and_access_levels()
    {
        Assert.Equal("Jane Doe", new User { FirstName = "Jane", LastName = "Doe", Username = "jdoe" }.DisplayName);
        Assert.Equal("jdoe", new User { Username = "jdoe" }.DisplayName);
        Assert.True(new User { AccessLevel = 0 }.IsAdministrator);
        Assert.False(new User { AccessLevel = 1 }.IsAdministrator);
        Assert.False(new User().IsAdministrator);
        Assert.Equal("Administrator", AccessLevels.Name(0));
        Assert.Equal("Physicist", AccessLevels.Name(1));
        Assert.Equal("Client", AccessLevels.Name(2));
        Assert.Equal("Trainee", AccessLevels.Name(3));
        Assert.Equal(new[] { "Administrator", "Physicist", "Client", "Trainee" }, AccessLevels.Names);
        Assert.True(new User { AccessLevel = 0 }.CanUsePhysicistApplications);
        Assert.True(new User { AccessLevel = 1 }.CanUsePhysicistApplications);
        Assert.False(new User { AccessLevel = 2 }.CanUsePhysicistApplications);
        Assert.False(new User { AccessLevel = 3 }.CanUsePhysicistApplications);
        Assert.False(new User { AccessLevel = 7 }.CanUsePhysicistApplications);   // unknown: least access
        Assert.False(new User().CanUsePhysicistApplications);
        Assert.Equal(AccessLevels.Client, AccessLevels.FromName("client"));
        Assert.Equal("Level 7", AccessLevels.Name(7));
        Assert.Equal(0, AccessLevels.FromName("administrator"));
        Assert.Equal(AccessLevels.Physicist, AccessLevels.FromName("nonsense"));   // new accounts default to physicist
        Assert.Equal("Never", new User().LastLoginDisplay);
    }

    [Fact]
    public void Initials_come_from_the_display_name()
    {
        Assert.Equal("JD", new User { FirstName = "jane", LastName = "Doe", Username = "jdoe" }.Initials);
        Assert.Equal("JS", new User { FirstName = "Jane Mary", LastName = "Smith" }.Initials);
        Assert.Equal("J", new User { Username = "jdoe" }.Initials);
        Assert.Equal("?", new User().Initials);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("abcd", false)]
    [InlineData(" abcde", false)]
    [InlineData("abcde", true)]
    [InlineData("correct horse", true)]
    public void Password_rules(string? password, bool ok) =>
        Assert.Equal(ok, UserManager.PasswordProblem(password) is null);
}

public class UserManagerTests
{
    private static User Person(string username, int level = AccessLevels.Physicist) =>
        new() { Username = username, FirstName = "Test", LastName = username, AccessLevel = level, Role = "Physicist" };

    [Fact]
    public void Only_administrators_manage_accounts_and_others_edit_only_their_own_profile()
    {
        using var db = TestDatabase.Create();
        var physicistId = UserManager.AddUser(Person("phys"), "first-pass");
        var clientId = UserManager.AddUser(Person("client", AccessLevels.Client), "first-pass");

        foreach (var (id, otherId) in new[] { (physicistId, clientId), (clientId, physicistId) })
        {
            GlobalConfig.currentUser = UserManager.GetUser(id);
            try
            {
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.AddUser(Person("newbie"), "first-pass"));
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.DeleteUser(otherId, signedInUserId: id));
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.SetPassword(otherId, "temp-pass"));
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.SetPassword(id, "temp-pass"));
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.UpdateUser(UserManager.GetUser(otherId)!));
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.ChangePassword(otherId, "first-pass", "other-pass"));
                Assert.Throws<UnauthorizedAccessException>(() => PracticeBrandManager.Save("Practice", Array.Empty<string>()));
                Assert.Throws<UnauthorizedAccessException>(() => PracticeBrandManager.SetLogo("logo.png"));
                Assert.Throws<UnauthorizedAccessException>(PracticeBrandManager.RemoveLogo);

                var promoted = UserManager.GetUser(id)!;
                promoted.AccessLevel = AccessLevels.Administrator;
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.UpdateUser(promoted));
                var renamed = UserManager.GetUser(id)!;
                renamed.Username += "x";
                Assert.Throws<UnauthorizedAccessException>(() => UserManager.UpdateUser(renamed));

                var profile = UserManager.GetUser(id)!;                          // own profile and password: allowed
                profile.FirstName = "Edited";
                UserManager.UpdateUser(profile);
                UserManager.ChangePassword(id, "first-pass", "own-pass");
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }

        Assert.Equal("Edited", UserManager.GetUser(physicistId)!.FirstName);
        Assert.Equal(AccessLevels.Client, UserManager.GetUser(clientId)!.AccessLevel);
        Assert.Equal("phys", UserManager.GetUser(physicistId)!.Username);
        Assert.DoesNotContain(UserManager.GetUsers(), u => u.Username == "newbie");

        GlobalConfig.currentUser = UserManager.GetUsers().First(u => u.IsAdministrator);   // administrators still can
        try
        {
            UserManager.AddUser(Person("byadmin"), "first-pass");
            UserManager.SetPassword(clientId, "temp-pass", requireChange: true);
            var promoted = UserManager.GetUser(physicistId)!;
            promoted.AccessLevel = AccessLevels.Administrator;
            UserManager.UpdateUser(promoted);
            UserManager.DeleteUser(clientId, signedInUserId: GlobalConfig.currentUser.UserId);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Contains(UserManager.GetUsers(), u => u.Username == "byadmin");
        Assert.Equal(AccessLevels.Administrator, UserManager.GetUser(physicistId)!.AccessLevel);
        Assert.Null(UserManager.GetUser(clientId));
    }

    [Fact]
    public void Accounts_are_added_listed_updated_and_deleted()
    {
        using var db = TestDatabase.Create();
        var id = UserManager.AddUser(Person("jdoe"), "first-pass");

        var list = UserManager.GetUsers();
        Assert.Equal(2, list.Count);                               // + the default Admin
        Assert.Equal("Admin", list[0].Username);                   // administrators first
        var jdoe = UserManager.GetUser(id)!;
        Assert.Equal("Physicist", jdoe.Role);
        Assert.False(jdoe.IsAdministrator);

        jdoe.Title = "MS, DABR";
        jdoe.AccessLevel = AccessLevels.Administrator;
        UserManager.UpdateUser(jdoe);
        Assert.Equal("MS, DABR", UserManager.GetUser(id)!.Title);
        Assert.Equal(2, UserManager.GetUsers().Count(u => u.IsAdministrator));

        UserManager.DeleteUser(id, signedInUserId: null);
        Assert.Null(UserManager.GetUser(id));
        Assert.Single(UserManager.GetUsers());
    }

    [Fact]
    public void Sign_in_checks_the_password_and_records_the_time()
    {
        using var db = TestDatabase.Create();
        var id = UserManager.AddUser(Person("jdoe"), "first-pass");
        Assert.Null(UserManager.Authenticate("jdoe", "wrong"));
        Assert.Null(UserManager.Authenticate("JDOE", "first-pass"));     // usernames are matched exactly, as before
        Assert.Null(UserManager.Authenticate("", ""));
        var signedIn = UserManager.Authenticate("jdoe", "first-pass")!;
        Assert.Equal(id, signedIn.UserId);
        Assert.NotNull(signedIn.LastLogin);
    }

    [Fact]
    public void Usernames_must_be_unique_and_valid()
    {
        using var db = TestDatabase.Create();
        UserManager.AddUser(Person("jdoe"), "first-pass");
        Assert.Throws<InvalidOperationException>(() => UserManager.AddUser(Person("JDoe"), "first-pass"));
        Assert.Throws<ArgumentException>(() => UserManager.AddUser(Person("j doe"), "first-pass"));
        Assert.Throws<ArgumentException>(() => UserManager.AddUser(new User { Username = "x", AccessLevel = 1 }, "first-pass")); // no name
        Assert.Throws<ArgumentException>(() => UserManager.AddUser(Person("short"), "abc"));
        Assert.Throws<ArgumentException>(() => UserManager.AddUser(Person("badlevel", 9), "first-pass"));

        var other = Person("other");
        UserManager.AddUser(other, "first-pass");
        other.Username = "JDOE";
        Assert.Throws<InvalidOperationException>(() => UserManager.UpdateUser(other));
    }

    [Fact]
    public void There_is_always_an_administrator_and_you_cannot_delete_yourself()
    {
        using var db = TestDatabase.Create();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");

        var demote = admin.Clone();
        demote.AccessLevel = AccessLevels.Physicist;
        Assert.Throws<InvalidOperationException>(() => UserManager.UpdateUser(demote));
        Assert.Throws<InvalidOperationException>(() => UserManager.DeleteUser(admin.UserId, signedInUserId: null));

        var second = Person("second", AccessLevels.Administrator);
        UserManager.AddUser(second, "first-pass");
        Assert.Throws<InvalidOperationException>(() => UserManager.DeleteUser(second.UserId, signedInUserId: second.UserId));
        UserManager.DeleteUser(admin.UserId, signedInUserId: second.UserId);   // another administrator remains
        Assert.Equal(1, UserManager.GetUsers().Count(u => u.IsAdministrator));
    }

    [Fact]
    public void Passwords_can_be_reset_and_changed()
    {
        using var db = TestDatabase.Create();
        var id = UserManager.AddUser(Person("jdoe"), "first-pass");

        UserManager.SetPassword(id, "temp-pass", requireChange: true);
        Assert.True(UserManager.GetUser(id)!.PasswordResetRequired);
        var held = UserManager.Authenticate("jdoe", "temp-pass")!;     // right password ...
        Assert.True(held.PasswordResetRequired);                  // ... but a new one is needed first
        Assert.Null(held.LastLogin);

        Assert.Throws<InvalidOperationException>(() => UserManager.ChangePassword(id, "wrong", "new-pass"));
        Assert.Throws<ArgumentException>(() => UserManager.ChangePassword(id, "temp-pass", "temp-pass"));
        UserManager.ChangePassword(id, "temp-pass", "new-pass");
        Assert.False(UserManager.GetUser(id)!.PasswordResetRequired);
        Assert.Null(UserManager.Authenticate("jdoe", "temp-pass"));
        Assert.NotNull(UserManager.Authenticate("jdoe", "new-pass"));
        Assert.Throws<InvalidOperationException>(() => UserManager.SetPassword(9999, "whatever"));
    }
}

public class LoginLogoutAndNavigationTests
{
    /// <summary>The app's page wiring without the DI container (same pages, same lifetimes for Home).</summary>
    private static MainViewModel NewMain()
    {
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            ApplicationPageNames.Dashboard => new DashboardViewModel(),
            ApplicationPageNames.Admin => new AdminViewModel(),
            ApplicationPageNames.Settings => new SettingsViewModel(),
            _ => new DashboardViewModel()
        });
        return new MainViewModel(factory);
    }

    [AvaloniaFact]
    public void Logging_out_clears_the_user_and_returns_to_the_login_screen()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var main = NewMain();
        Assert.IsType<LoginViewModel>(main.CurrentPage);
        Assert.False(main.IsSignedIn);

        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        var home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.True(main.IsSignedIn);
        Assert.True(main.IsAdministrator);
        Assert.Equal("System Administrator Account", main.UsersName);

        home.GoToSettingsCommand.Execute(null);
        Assert.IsType<SettingsViewModel>(home.CurrentView);

        main.LogoutCommand.Execute(null);
        Assert.Null(main.CurrentUser);
        Assert.Null(GlobalConfig.currentUser);
        Assert.False(main.IsAdministrator);
        Assert.Equal(string.Empty, main.UsersName);
        Assert.IsType<LoginViewModel>(main.CurrentPage);

        // The next sign-in starts on the Dashboard again, not the page the last person left open.
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        Assert.IsType<DashboardViewModel>(Assert.IsType<HomeViewModel>(main.CurrentPage).CurrentView);
    }

    [AvaloniaFact]
    public void Only_administrators_can_open_the_admin_page()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        UserManager.AddUser(new User { Username = "tech", FirstName = "Tech", AccessLevel = AccessLevels.Physicist }, "tech-pass");
        var main = NewMain();

        main.LoginCommand.Execute(new[] { "tech", "tech-pass" });
        var home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.False(main.IsAdministrator);
        home.GoToAdminCommand.Execute(null);
        Assert.IsType<DashboardViewModel>(home.CurrentView);       // refused
        Assert.False(new AdminViewModel().IsAuthorised);            // and the page itself shows nothing

        main.LogoutCommand.Execute(null);
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        home.GoToAdminCommand.Execute(null);
        var admin = Assert.IsType<AdminViewModel>(home.CurrentView);
        Assert.True(admin.IsAuthorised);
        Assert.Equal("Administration", home.ViewTitleName);
    }

    [AvaloniaFact]
    public void Editing_your_own_profile_updates_the_name_in_the_sidebar()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var main = NewMain();
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });

        var settings = new SettingsViewModel { FirstName = "Ada", LastName = "Lovelace", UserTitle = "PhD" };
        settings.SaveProfileCommand.Execute(null);
        Assert.Null(settings.ProfileMessage);
        Assert.Equal("Ada Lovelace, PhD", main.UsersName);
        Assert.True(main.IsAdministrator);   // access level is untouched by your own profile
    }

    [AvaloniaFact]
    public void About_shows_the_three_part_version_of_the_app()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        NewMain().LoginCommand.Execute(new[] { "Admin", "Admin" });

        var shown = new SettingsViewModel().Version;

        // major.minor.patch from <Version> in Olympus_2.csproj, without the "+commit" suffix.
        Assert.Equal(3, shown.Split('.').Length);
        Assert.True(Version.TryParse(shown, out var parsed));
        Assert.Equal(typeof(SettingsViewModel).Assembly.GetName().Version!.ToString(3), parsed!.ToString(3));
    }
}

public class ClientAccessTests
{
    private static MainViewModel NewMain()
    {
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            ApplicationPageNames.Dashboard => new DashboardViewModel(),
            ApplicationPageNames.Settings => new SettingsViewModel(),
            ApplicationPageNames.Admin => new AdminViewModel(),
            ApplicationPageNames.ClientReportViewer => new ClientReportViewerViewModel(),
            ApplicationPageNames.ClientDashboard => new ClientDashboardViewModel(),
            _ => new DashboardViewModel()
        });
        return new MainViewModel(factory);
    }

    [AvaloniaFact]
    public void Clients_only_get_the_client_applications_and_their_settings()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        UserManager.AddUser(new User { Username = "client", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass");
        var main = NewMain();

        main.LoginCommand.Execute(new[] { "client", "client-pass" });
        var home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.False(main.CanUsePhysicistApplications);
        Assert.False(main.IsAdministrator);
        Assert.IsType<ClientDashboardViewModel>(home.CurrentView);      // starts on the Client Dashboard (D296)
        Assert.Equal("Client Dashboard", home.ViewTitleName);

        // None of the physicist pages (or Admin) open, however they're asked for.
        home.GoToDashboardCommand.Execute(null);
        home.GoToEquipmentManagerCommand.Execute(null);
        home.GoToShieldingCommand.Execute(null);
        home.GoToResourcesCommand.Execute(null);
        home.GoToAdminCommand.Execute(null);
        Assert.IsType<ClientDashboardViewModel>(home.CurrentView);
        Assert.Equal("Client Dashboard", home.ViewTitleName);
        home.GoToClientReportViewerCommand.Execute(null);
        Assert.IsType<ClientReportViewerViewModel>(home.CurrentView);
        home.GoToSettingsCommand.Execute(null);
        Assert.IsType<SettingsViewModel>(home.CurrentView);           // and their own settings

        // A physicist signing in afterwards on the same window gets everything but Admin.
        main.LogoutCommand.Execute(null);
        UserManager.AddUser(new User { Username = "phys", FirstName = "Phil", AccessLevel = AccessLevels.Physicist }, "phys-pass");
        main.LoginCommand.Execute(new[] { "phys", "phys-pass" });
        home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.True(main.CanUsePhysicistApplications);
        Assert.IsType<DashboardViewModel>(home.CurrentView);
        home.GoToShieldingCommand.Execute(null);
        Assert.Equal("Shielding", home.ViewTitleName);
        home.GoToAdminCommand.Execute(null);
        Assert.Equal("Shielding", home.ViewTitleName);
    }

    [AvaloniaFact]
    public void The_sidebar_hides_physicist_applications_from_clients()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        UserManager.AddUser(new User { Username = "client", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass");
        var main = NewMain();
        var window = new MainWindow { DataContext = main, Width = 1800, Height = 1100 };
        window.Show();

        SidebarItem? Item(string name) => window.GetVisualDescendants().OfType<SidebarItem>()
            .FirstOrDefault(i => SidebarLabels.Of(i) == name);
        bool Shown(string name) => Item(name) is { } item && item.IsEffectivelyVisible;
        // Section labels (WORK…) are plain text over the pages; they open and close nothing.
        bool LabelShown(string text) => window.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.Text == text && t.Classes.Contains("SectionLabel") && t.IsEffectivelyVisible);
        // Footer and toolbar buttons only: a SidebarItem is a button too, and its tooltip is its page name.
        List<Button> Buttons() => window.GetVisualDescendants().OfType<Button>().Where(b => b is not SidebarItem).ToList();

        main.LoginCommand.Execute(new[] { "client", "client-pass" });
        Dispatcher.UIThread.RunJobs();
        Assert.True(Shown("Client Report Viewer"));
        Assert.True(LabelShown("CLIENT APPLICATIONS"));
        Assert.False(Shown("Dashboard"));
        Assert.False(Shown("Equipment Manager"));
        Assert.False(Shown("Shielding"));
        Assert.False(Shown("Resources"));
        Assert.False(LabelShown("WORK"));
        Assert.False(LabelShown("ACROSS ALL SITES"));
        Assert.False(LabelShown("PHYSICS TOOLS"));
        // One account button replaces the footer buttons; Settings and Administration are in its menu.
        Assert.True(Buttons().Single(b => ToolTip.GetTip(b) as string == "Account").IsEffectivelyVisible);
        Assert.DoesNotContain(Buttons(), b => ToolTip.GetTip(b) is "Settings" or "Administration");

        main.LogoutCommand.Execute(null);
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        Dispatcher.UIThread.RunJobs();
        // Practice, Physics tools and Education start collapsed for staff; expand them to check every page under its section.
        var adminHome = Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.False(adminHome.IsPracticeExpanded);
        Assert.False(adminHome.IsPhysicsToolsExpanded);
        Assert.False(adminHome.IsEducationExpanded);
        Assert.False(Shown("DICOM Viewer"));
        Assert.False(Shown("Test Suites"));
        adminHome.IsPracticeExpanded = true;
        adminHome.IsPhysicsToolsExpanded = true;
        adminHome.IsEducationExpanded = true;
        Dispatcher.UIThread.RunJobs();
        foreach (var page in new[]
                 {
                     "Dashboard", "Equipment Manager", "QC", "Follow-ups", "Test Equipment", "Shielding", "Dosimetry",
                     "Compliance", "Site Groups", "Agreements",
                     "DICOM Viewer", "Resources", "Test Suites", "Report Templates"
                 })
            Assert.True(Shown(page), page + " is not shown");
        foreach (var label in new[] { "WORK", "ACROSS ALL SITES", "PRACTICE", "PHYSICS TOOLS" })
            Assert.True(LabelShown(label), label + " is not shown");
        // Test Suites and Report Templates have one entry point each: the sidebar item, no footer button.
        Assert.DoesNotContain(Buttons(), b => ToolTip.GetTip(b) is "Test Suites" or "Report Templates");
        window.Close();
    }
}

public class AdminPageTests
{
    private static void SignInAsAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
    }

    [AvaloniaFact]
    public void Lists_accounts_and_database_counts()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        UserManager.AddUser(new User { Username = "jdoe", FirstName = "Jane", AccessLevel = 1 }, "first-pass");
        SignInAsAdmin(db);

        var admin = new AdminViewModel();
        Assert.Equal(2, admin.Users.Count);
        Assert.Equal("2 accounts · 1 administrator", admin.UserSummary);
        admin.SelectedTab = AdminViewModel.MaintenanceTab;   // the counts are read when the tab opens (ADM-09)
        Assert.Contains(admin.Counts, c => c.Label == "Sites" && c.Value == "1");
        Assert.Contains(admin.Counts, c => c.Label == "User accounts" && c.Value == "2");
        Assert.NotEqual("—", admin.DatabaseSize);

        admin.UserSource.RowSelection!.SelectedIndex = new IndexPath(0);   // Admin (you)
        Assert.True(admin.HasSelectedUser);
        Assert.True(admin.SelectedIsYou);
        Assert.False(admin.CanDeleteSelected);
    }

    [AvaloniaFact]
    public void The_database_can_be_backed_up()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Backed Up Site");
        var path = Path.Combine(TestEnvironment.Root, $"backup {Guid.NewGuid():N}.db");

        AdminViewModel.BackupTo(path);
        AdminViewModel.BackupTo(path);   // replaces an existing file

        using var copy = new SqliteConnection(TestEnvironment.ConnectionStringFor(path));
        copy.Open();
        using var cmd = copy.CreateCommand();
        cmd.CommandText = "SELECT SiteName FROM Sites";
        Assert.Equal("Backed Up Site", cmd.ExecuteScalar());
        Assert.StartsWith("Olympus backup 2026-01-02 0304", AdminViewModel.DefaultBackupName(new DateTime(2026, 1, 2, 3, 4, 5)));
        Assert.Equal("1.5 KB", AdminViewModel.FormatSize(1536));
    }

    [AvaloniaFact]
    public void The_account_editor_creates_and_edits_accounts()
    {
        using var db = TestDatabase.Create();
        var editor = new UserEditorViewModel(new DialogManager(), null)
        {
            Username = "jdoe", FirstName = "Jane", LastName = "Doe", Password = "first-pass", ConfirmPassword = "other"
        };
        editor.SaveCommand.Execute(null);
        Assert.Equal("The passwords don't match.", editor.ValidationMessage);

        editor.ConfirmPassword = "first-pass";
        editor.AccessLevelName = "Administrator";
        editor.SaveCommand.Execute(null);
        var saved = UserManager.GetUsers().Single(u => u.Username == "jdoe");
        Assert.True(saved.IsAdministrator);
        Assert.True(saved.PasswordResetRequired);   // asked to choose their own password

        var edit = new UserEditorViewModel(new DialogManager(), saved) { Role = "Physicist" };
        Assert.False(edit.IsNew);
        Assert.Equal("Administrator", edit.AccessLevelName);
        edit.SaveCommand.Execute(null);
        Assert.Equal("Physicist", UserManager.GetUser(saved.UserId)!.Role);

        var reset = new SetPasswordViewModel(new DialogManager(), saved) { Password = "temp-pass", ConfirmPassword = "temp-pass" };
        reset.SaveCommand.Execute(null);
        Assert.Null(reset.ValidationMessage);
        Assert.NotNull(UserManager.Authenticate("jdoe", "temp-pass"));
    }
}

public class SettingsPageTests
{
    /// <summary>Settings are app-wide; put them back after each test.</summary>
    private sealed class RestoreSettings : IDisposable
    {
        private readonly string _theme = UiScaleService.Settings.Theme;
        private readonly string _colours = UiScaleService.Settings.Colours;
        private readonly double _multiplier = UiScaleService.Settings.UserScaleMultiplier;
        private readonly double? _override = UiScaleService.Settings.ScaleOverride;
        private readonly bool _fullScreen = UiScaleService.Settings.StartFullScreen;

        public void Dispose()
        {
            var s = UiScaleService.Settings;
            s.Theme = _theme;
            s.Colours = _colours;
            s.UserScaleMultiplier = _multiplier;
            s.ScaleOverride = _override;
            s.StartFullScreen = _fullScreen;
            UiScaleService.Save();
            ThemeService.Apply(_theme, _colours);
        }
    }

    [Theory]
    [InlineData("light", "Light")]
    [InlineData("SYSTEM", "System")]
    [InlineData(null, "Dark")]
    [InlineData("purple", "Dark")]
    public void Theme_names_are_normalised(string? input, string expected) =>
        Assert.Equal(expected, ThemeService.Normalize(input));

    [AvaloniaFact]
    public void Choosing_a_mode_applies_and_saves_it()
    {
        using var restore = new RestoreSettings();
        var vm = new SettingsViewModel();
        Assert.Equal(["Dark", "Light", "System"], ThemeService.Modes);
        Assert.Equal("Olympus", ThemeService.ColourOptions[0]);
        vm.Mode = ThemeService.Light;
        Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
        Assert.Equal(ThemeVariant.Light, Application.Current.ActualThemeVariant);
        Assert.Equal("Light", UiScaleService.Settings.Theme);
        Assert.Contains("\"Theme\": \"Light\"",
            File.ReadAllText(Path.Combine(GlobalConfig.appFolder, "display-settings.json")));

        vm.Mode = ThemeService.Dark;
        Assert.Equal(ThemeVariant.Dark, Application.Current.RequestedThemeVariant);
    }

    [AvaloniaFact]
    public void Choosing_colours_applies_and_saves_both_choices()
    {
        using var restore = new RestoreSettings();
        var vm = new SettingsViewModel { Mode = ThemeService.Light };
        vm.Colours = "Nord";
        Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
        Assert.True(Application.Current.TryGetResource("WindowBackgroundColor", ThemeVariant.Light, out var window));
        Assert.Equal(Color.Parse("#FFECEFF4"), ((ISolidColorBrush)window!).Color);
        Assert.Equal("Light", UiScaleService.Settings.Theme);
        Assert.Equal("Nord", UiScaleService.Settings.Colours);
        var file = File.ReadAllText(Path.Combine(GlobalConfig.appFolder, "display-settings.json"));
        Assert.Contains("\"Theme\": \"Light\"", file);
        Assert.Contains("\"Colours\": \"Nord\"", file);

        vm.Colours = "nonsense";
        Assert.Equal("Olympus", UiScaleService.Settings.Colours);
    }

    [Theory]
    [InlineData("{\"Theme\": \"Nord Dark\"}", "Dark", "Nord")]
    [InlineData("{\"Theme\": \"Aurora Light\"}", "Light", "Aurora")]
    [InlineData("{\"Theme\": \"Light\"}", "Light", "Olympus")]
    [InlineData("{\"Theme\": \"System\", \"Colours\": \"synthwave\"}", "System", "Synthwave")]
    [InlineData("{\"Theme\": \"purple\", \"Colours\": \"plaid\"}", "Dark", "Olympus")]
    [InlineData("{}", "Dark", "Olympus")]
    public void Saved_theme_settings_load_as_mode_and_colours(string json, string mode, string colours)
    {
        var settings = UiScaleService.Sanitize(System.Text.Json.JsonSerializer.Deserialize<DisplaySettings>(json)!);
        Assert.Equal(mode, settings.Theme);
        Assert.Equal(colours, settings.Colours);
    }

    [AvaloniaFact]
    public void Display_changes_wait_for_apply()
    {
        using var restore = new RestoreSettings();
        var raised = 0;
        void OnChanged(object? s, EventArgs e) => raised++;
        UiScaleService.SettingsChanged += OnChanged;
        try
        {
            var vm = new SettingsViewModel();
            Assert.False(vm.HasDisplayChanges);

            vm.SizeAdjustment = 120;
            Assert.True(vm.HasDisplayChanges);
            Assert.Equal(1.0, UiScaleService.Settings.UserScaleMultiplier, 6);   // not yet
            vm.ApplyDisplayCommand.Execute(null);
            Assert.Equal(1.2, UiScaleService.Settings.UserScaleMultiplier, 6);
            Assert.False(vm.HasDisplayChanges);
            Assert.Equal(1, raised);   // open windows re-apply the scale

            vm.ScaleMode = SettingsViewModel.FixedScaleMode;
            vm.FixedScale = 90;
            vm.StartFullScreen = false;
            vm.ApplyDisplayCommand.Execute(null);
            Assert.Equal(0.9, UiScaleService.Settings.ScaleOverride!.Value, 6);
            Assert.False(UiScaleService.Settings.StartFullScreen);
            Assert.Equal(0.9, UiScaleService.ComputeScale(new Size(1920, 1080)), 6);

            vm.ResetDisplayCommand.Execute(null);
            Assert.Null(UiScaleService.Settings.ScaleOverride);
            Assert.Equal(1.0, UiScaleService.Settings.UserScaleMultiplier, 6);
            Assert.True(UiScaleService.Settings.StartFullScreen);
            Assert.True(vm.IsAutomaticScale);
        }
        finally
        {
            UiScaleService.SettingsChanged -= OnChanged;
        }
    }

    [AvaloniaFact]
    public void You_can_change_your_password()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        var vm = new SettingsViewModel();
        vm.ShowSection(SettingsViewModel.ProfileSection);
        Assert.True(vm.HasAccount);
        Assert.Equal("Admin", vm.Username);
        Assert.False(vm.PasswordChangeRequired);

        vm.ChangePasswordCommand.Execute(null);
        Assert.Equal("Enter your current password.", vm.PasswordMessage);
        vm.CurrentPassword = "wrong";
        vm.NewPassword = "new-admin-pass";
        vm.ConfirmPassword = "new-admin-pass";
        vm.ChangePasswordCommand.Execute(null);
        Assert.Equal("The current password is incorrect.", vm.PasswordMessage);

        vm.CurrentPassword = "Admin";
        vm.ConfirmPassword = "typo";
        vm.ChangePasswordCommand.Execute(null);
        Assert.Equal("The new passwords don't match.", vm.PasswordMessage);

        vm.ConfirmPassword = "new-admin-pass";
        vm.ChangePasswordCommand.Execute(null);
        Assert.Null(vm.PasswordMessage);
        Assert.False(vm.PasswordChangeRequired);
        Assert.Null(vm.CurrentPassword);
        Assert.False(TestUsers.TryLogin("Admin", "Admin"));
        Assert.True(TestUsers.TryLogin("Admin", "new-admin-pass"));
    }

    [AvaloniaFact]
    public void Without_an_account_the_profile_is_disabled()
    {
        UserAuthentication.Logout();
        var vm = new SettingsViewModel();
        Assert.False(vm.HasAccount);
        Assert.NotEqual("—", vm.Version);
    }
}

public class AccountPageViewTests
{
    private static Window Show(Control content)
    {
        var window = TestWindows.Show(content, 1800, 1200);
        return window;
    }

    [AvaloniaFact]
    public void Admin_settings_and_account_dialogs_render_in_both_themes()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        var original = Application.Current!.RequestedThemeVariant;
        try
        {
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                Application.Current.RequestedThemeVariant = theme;
                foreach (Control view in new Control[]
                         {
                             new AdminView { DataContext = new AdminViewModel() },
                             new SettingsView { DataContext = new SettingsViewModel() },
                             new UserEditorView { DataContext = new UserEditorViewModel(new DialogManager(), null) },
                             new SetPasswordView { DataContext = new SetPasswordViewModel(new DialogManager(), new User { Username = "x" }) },
                             new LoginView { DataContext = new LoginViewModel() },
                             new LoginView { DataContext = ChangingPassword() }
                         })
                {
                    var window = Show(view);
                    Assert.NotNull(window.CaptureRenderedFrame());
                    window.Close();
                    (view.DataContext as IDisposable)?.Dispose(); // the page was left: Settings stops following the compute state
                }
            }
        }
        finally
        {
            Application.Current.RequestedThemeVariant = original;
        }
    }

    [AvaloniaFact]
    public void Save_and_Sign_In_is_disabled_while_the_password_is_checked()
    {
        var login = ChangingPassword();
        var window = Show(new LoginView { DataContext = login });
        Button SaveAndSignIn() => window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Save and Sign In"));

        Assert.True(SaveAndSignIn().IsEnabled);
        login.IsCheckingPassword = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(SaveAndSignIn().IsEnabled);
        login.IsCheckingPassword = false;
        Dispatcher.UIThread.RunJobs();
        Assert.True(SaveAndSignIn().IsEnabled);
        window.Close();
    }

    private static LoginViewModel ChangingPassword()
    {
        var vm = new LoginViewModel { UsernameText = "jdoe" };
        vm.BeginPasswordChange(new User { Username = "jdoe", FirstName = "Jane", LastName = "Doe", PasswordResetRequired = true });
        vm.PasswordChangeMessage = "The new passwords don't match.";
        return vm;
    }

    [AvaloniaFact]
    public void The_light_theme_swaps_the_palette()
    {
        var original = Application.Current!.RequestedThemeVariant;
        try
        {
            var probe = new Border();
            var window = Show(probe);
            Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Assert.True(probe.TryFindResource("WindowBackgroundColor", probe.ActualThemeVariant, out var dark));
            Assert.True(probe.TryFindResource("IsDarkTheme", probe.ActualThemeVariant, out var isDark));

            Application.Current.RequestedThemeVariant = ThemeVariant.Light;
            Dispatcher.UIThread.RunJobs();
            Assert.True(probe.TryFindResource("WindowBackgroundColor", probe.ActualThemeVariant, out var light));
            Assert.True(probe.TryFindResource("IsDarkTheme", probe.ActualThemeVariant, out var isLight));

            Assert.Equal(Color.Parse("#FF0E1416"), ((ISolidColorBrush)dark!).Color);
            Assert.Equal(Color.Parse("#FFF3F6F6"), ((ISolidColorBrush)light!).Color);
            Assert.Equal(true, isDark);
            Assert.Equal(false, isLight);
            window.Close();
        }
        finally
        {
            Application.Current.RequestedThemeVariant = original;
        }
    }

    [AvaloniaFact]
    public void The_main_window_has_the_account_button_with_Settings_and_Administration_entries_for_either_role()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        UserManager.AddUser(new User { Username = "tech", FirstName = "Tech", AccessLevel = 1 }, "tech-pass");
        HomeViewModel? homeVm = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => homeVm ??= new HomeViewModel(factory!),
            _ => new DashboardViewModel()
        });
        var main = new MainViewModel(factory);
        var window = new MainWindow { DataContext = main, Width = 1800, Height = 1100 };
        window.Show();

        main.LoginCommand.Execute(new[] { "tech", "tech-pass" });
        Dispatcher.UIThread.RunJobs();
        // Settings and Administration are entries of the account menu. This checks only that they exist in the real
        // main window for either role (a popup cannot open in this headless main window). Per-role visibility (who
        // sees Administration, decided each time the menu opens) is asserted in HomeSidebarTests, which opens the menu
        // in a plain window.
        void AccountMenuIsThere()
        {
            var account = window.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) as string == "Account");
            var menu = Assert.IsType<MenuFlyout>(account.Flyout);
            Assert.Contains(menu.Items.OfType<MenuItem>(), m => m.Header as string == "Settings");
            Assert.Contains(menu.Items.OfType<MenuItem>(), m => m.Header as string == "Administration");
        }
        AccountMenuIsThere();
        Assert.False(main.IsAdministrator);

        main.LogoutCommand.Execute(null);
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        Dispatcher.UIThread.RunJobs();
        AccountMenuIsThere();
        Assert.True(main.IsAdministrator);
        window.Close();
    }
}

public class PasswordHashingTests
{
    [Fact]
    public void Hashes_are_salted_and_verify_only_the_right_password()
    {
        var a = PasswordHasher.Hash("correct horse");
        var b = PasswordHasher.Hash("correct horse");
        Assert.NotEqual(a, b);                                   // a new salt each time
        Assert.StartsWith(PasswordHasher.Prefix, a);
        Assert.DoesNotContain("correct horse", a);
        Assert.True(PasswordHasher.IsHash(a));
        Assert.True(PasswordHasher.Verify("correct horse", a));
        Assert.True(PasswordHasher.Verify("correct horse", b));
        Assert.False(PasswordHasher.Verify("Correct horse", a));
        Assert.False(PasswordHasher.Verify("", a));
        Assert.False(PasswordHasher.Verify(null, a));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Admin")]                                        // plain text from an old database
    [InlineData("pbkdf2-sha256$")]
    [InlineData("pbkdf2-sha256$abc$AAAA$AAAA")]
    [InlineData("pbkdf2-sha256$999999999$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAA==")] // absurd work factor
    [InlineData("pbkdf2-sha256$1000$not base64$AAAAAAAAAAAAAAAAAAAAAA==")]
    public void Malformed_or_plain_values_never_verify(string? stored)
    {
        Assert.False(PasswordHasher.IsHash(stored));
        Assert.False(PasswordHasher.Verify(stored ?? "x", stored));
        Assert.True(PasswordHasher.NeedsRehash(stored));
    }

    [Fact]
    public void The_app_uses_the_recommended_work_factor_and_older_hashes_are_upgraded_at_sign_in()
    {
        Assert.True(PasswordHasher.DefaultIterations >= 600_000);

        using var db = TestDatabase.Create();
        UserManager.AddUser(new User { Username = "jdoe", FirstName = "Jane", AccessLevel = 1 }, "first-pass");
        var weak = db.StoredPassword("jdoe")!;
        Assert.Contains("$1000$", weak);

        var previous = PasswordHasher.Iterations;
        try
        {
            PasswordHasher.Iterations = 2_000;                   // as if the app raised its work factor
            Assert.True(PasswordHasher.NeedsRehash(weak));
            Assert.NotNull(UserManager.Authenticate("jdoe", "first-pass"));
            var upgraded = db.StoredPassword("jdoe")!;
            Assert.Contains("$2000$", upgraded);
            Assert.True(PasswordHasher.Verify("first-pass", upgraded));
        }
        finally
        {
            PasswordHasher.Iterations = previous;
        }
    }

    [Fact]
    public void Every_way_of_setting_a_password_stores_a_hash()
    {
        using var db = TestDatabase.Create();
        var id = UserManager.AddUser(new User { Username = "jdoe", FirstName = "Jane", AccessLevel = 1 }, "first-pass");
        Assert.True(PasswordHasher.Verify("first-pass", db.StoredPassword("jdoe")));

        UserManager.SetPassword(id, "temp-pass", requireChange: true);
        Assert.True(PasswordHasher.Verify("temp-pass", db.StoredPassword("jdoe")));

        UserManager.ChangePassword(id, "temp-pass", "own-pass");
        Assert.True(PasswordHasher.Verify("own-pass", db.StoredPassword("jdoe")));
        Assert.False(PasswordHasher.Verify("temp-pass", db.StoredPassword("jdoe")));
    }
}

public class ForcedPasswordChangeTests
{
    private static MainViewModel NewMain()
    {
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new DashboardViewModel()
        });
        return new MainViewModel(factory);
    }

    private static void SignIn(MainViewModel main, string username, string password)
    {
        var login = Assert.IsType<LoginViewModel>(main.CurrentPage);
        login.UsernameText = username;
        login.PasswordText = password;
        main.LoginCommand.Execute(login.LoginParameters);
    }

    [AvaloniaFact]
    public void A_flagged_account_must_choose_a_new_password_before_the_app_opens()
    {
        using var db = TestDatabase.Create();
        UserAuthentication.Logout();
        var main = NewMain();

        SignIn(main, "Admin", "Admin");
        var login = Assert.IsType<LoginViewModel>(main.CurrentPage);   // still on the login screen
        Assert.True(login.IsPasswordChangeRequired);
        Assert.False(login.IsSigningIn);
        Assert.Equal("Choose a new password", login.Title);
        Assert.False(main.IsSignedIn);
        Assert.Null(GlobalConfig.currentUser);

        // Each problem is explained, and nothing opens until it's fixed.
        main.LoginCommand.Execute(login.LoginParameters);
        Assert.Equal("Enter a password.", login.PasswordChangeMessage);
        login.NewPassword = "abc";
        main.LoginCommand.Execute(login.LoginParameters);
        Assert.Equal("Passwords need at least 5 characters.", login.PasswordChangeMessage);
        login.NewPassword = "brand-new";
        login.ConfirmNewPassword = "brand-nwe";
        main.LoginCommand.Execute(login.LoginParameters);
        Assert.Equal("The new passwords don't match.", login.PasswordChangeMessage);
        login.NewPassword = login.ConfirmNewPassword = "Admin";
        main.LoginCommand.Execute(login.LoginParameters);
        Assert.Equal("Choose a password different from the current one.", login.PasswordChangeMessage);
        Assert.IsType<LoginViewModel>(main.CurrentPage);
        Assert.Null(GlobalConfig.currentUser);

        login.NewPassword = login.ConfirmNewPassword = "brand-new";
        main.LoginCommand.Execute(login.LoginParameters);
        Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.True(main.IsAdministrator);
        Assert.NotNull(GlobalConfig.currentUser);
        Assert.False(GlobalConfig.currentUser!.PasswordResetRequired);
        Assert.Equal(string.Empty, login.PasswordText);                // nothing left in memory on the old page

        // The old password no longer works and the new one goes straight in.
        main.LogoutCommand.Execute(null);
        SignIn(main, "Admin", "Admin");
        Assert.False(Assert.IsType<LoginViewModel>(main.CurrentPage).IsPasswordChangeRequired);
        Assert.False(main.IsSignedIn);
        SignIn(main, "Admin", "brand-new");
        Assert.IsType<HomeViewModel>(main.CurrentPage);
    }

    [AvaloniaFact]
    public void Going_back_leaves_nobody_signed_in_and_the_password_unchanged()
    {
        using var db = TestDatabase.Create();
        UserAuthentication.Logout();
        var main = NewMain();

        SignIn(main, "Admin", "Admin");
        var login = Assert.IsType<LoginViewModel>(main.CurrentPage);
        login.NewPassword = "half-typed";
        login.CancelPasswordChangeCommand.Execute(null);

        Assert.True(login.IsSigningIn);
        Assert.Equal(string.Empty, login.PasswordText);
        Assert.Null(login.NewPassword);
        Assert.Null(GlobalConfig.currentUser);
        Assert.True(PasswordHasher.Verify("Admin", db.StoredPassword("Admin")));
        Assert.True(UserManager.GetUsers().Single(u => u.Username == "Admin").PasswordResetRequired);
        Assert.Null(UserManager.GetUsers().Single(u => u.Username == "Admin").LastLogin);
    }

    [AvaloniaFact]
    public void An_administrator_reset_applies_at_the_next_sign_in()
    {
        using var db = TestDatabase.Create();
        UserAuthentication.Logout();
        var id = UserManager.AddUser(new User { Username = "tech", FirstName = "Tech", AccessLevel = 1 }, "tech-pass");
        var main = NewMain();

        SignIn(main, "tech", "tech-pass");                    // no flag: straight in
        Assert.IsType<HomeViewModel>(main.CurrentPage);
        main.LogoutCommand.Execute(null);

        UserManager.SetPassword(id, "temp-pass", requireChange: true);
        SignIn(main, "tech", "tech-pass");                    // the old password is gone
        Assert.False(main.IsSignedIn);
        Assert.False(Assert.IsType<LoginViewModel>(main.CurrentPage).IsPasswordChangeRequired);

        SignIn(main, "tech", "temp-pass");
        var login = Assert.IsType<LoginViewModel>(main.CurrentPage);
        Assert.True(login.IsPasswordChangeRequired);
        Assert.Contains("Tech", login.Description);
        login.NewPassword = login.ConfirmNewPassword = "tech-own-pass";
        main.LoginCommand.Execute(login.LoginParameters);
        Assert.IsType<HomeViewModel>(main.CurrentPage);
        Assert.False(main.IsAdministrator);
        Assert.False(UserManager.GetUser(id)!.PasswordResetRequired);
    }
}
