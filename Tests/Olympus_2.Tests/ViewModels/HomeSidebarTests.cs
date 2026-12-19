using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The flat sidebar (every page always listed under its section label), the current-page highlight, the account menu
/// and the Exit Olympus confirmation.
/// </summary>
public class HomeSidebarTests
{
    /// <summary>The sidebar's pages in the approved order: route and label.</summary>
    private static readonly (string Route, string Label)[] SidebarPages =
    [
        ("Dashboard", "Dashboard"), ("Boards", "Boards"), ("Messages", "Messages"), ("SiteWorkspace", "Site Workspace"),
        ("EquipmentManager", "Equipment Manager"), ("QualityControl", "QC"), ("FollowUps", "Follow-ups"),
        ("TestEquipment", "Test Equipment"),
        ("Shielding", "Shielding"), ("Dosimetry", "Dosimetry"),
        ("Compliance", "Compliance"), ("HealthSystems", "Site Groups"), ("ServiceAgreements", "Agreements"),
        ("DicomViewer", "DICOM Viewer"), ("Resource", "Resources"), ("TestSuites", "Test Suites"),
        ("ReportTemplates", "Report Templates"),
        ("Simulation", "Sim Rad"), ("SimPhysics", "Sim Physics"), ("SimMed", "Sim Med"), ("Cbt", "CBT"),
    ];

    private static readonly string[] SectionLabels = ["WORK", "ACROSS ALL SITES", "PRACTICE", "PHYSICS TOOLS", "EDUCATION AND TRAINING"];

    /// <summary>A home page whose pages are empty stand-ins, signed in at <paramref name="level"/>.</summary>
    private static HomeViewModel NewHome(int level)
    {
        GlobalConfig.currentUser = new User
        {
            Username = "sidebar.test", FirstName = "Sidebar", LastName = "Test", AccessLevel = level, Role = "Test"
        };
        return new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
    }

    /// <summary>The main window's view model, signed out, with empty stand-in pages under one shared home page.</summary>
    private static MainViewModel NewMain()
    {
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new PageViewModel { PageName = name }
        });
        return new MainViewModel(factory);
    }

    [Fact]
    public void Every_sidebar_and_account_menu_command_still_opens_its_page_for_an_administrator()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Administrator);
        var commands = new (IRelayCommand Command, ApplicationPageNames Page, string Title)[]
        {
            (home.GoToDashboardCommand, ApplicationPageNames.Dashboard, "Dashboard"),
            (home.GoToBoardsCommand, ApplicationPageNames.Boards, "Boards"),
            (home.GoToEquipmentManagerCommand, ApplicationPageNames.EquipmentManager, "Equipment Manager"),
            (home.GoToSiteWorkspaceCommand, ApplicationPageNames.SiteWorkspace, "Site Workspace"),
            (home.GoToQualityControlCommand, ApplicationPageNames.QualityControl, "QC"),
            (home.GoToFollowUpsCommand, ApplicationPageNames.FollowUps, "Follow-ups"),
            (home.GoToHealthSystemsCommand, ApplicationPageNames.HealthSystems, "Site Groups"),
            (home.GoToServiceAgreementsCommand, ApplicationPageNames.ServiceAgreements, "Agreements"),
            (home.GoToTestEquipmentCommand, ApplicationPageNames.TestEquipment, "Test Equipment"),
            (home.GoToShieldingCommand, ApplicationPageNames.Shielding, "Shielding"),
            (home.GoToDosimetryCommand, ApplicationPageNames.Dosimetry, "Dosimetry"),
            (home.GoToDicomViewerCommand, ApplicationPageNames.DicomViewer, "DICOM Viewer"),
            (home.GoToSimulationCommand, ApplicationPageNames.Simulation, "Sim Rad"),
            (home.GoToSimMedCommand, ApplicationPageNames.SimMed, "Sim Med"),
            (home.GoToSimPhysicsCommand, ApplicationPageNames.SimPhysics, "Sim Physics"),
            (home.GoToCbtCommand, ApplicationPageNames.Cbt, "CBT"),
            (home.GoToResourcesCommand, ApplicationPageNames.Resource, "Resources"),
            (home.GoToTestSuitesCommand, ApplicationPageNames.TestSuites, "Test Suites"),
            (home.GoToReportTemplatesCommand, ApplicationPageNames.ReportTemplates, "Report Templates"),
            (home.GoToClientDashboardCommand, ApplicationPageNames.ClientDashboard, "Client Dashboard"),
            (home.GoToClientReportViewerCommand, ApplicationPageNames.ClientReportViewer, "Client Report Viewer"),
            (home.GoToSettingsCommand, ApplicationPageNames.Settings, "Settings"),
            (home.GoToAdminCommand, ApplicationPageNames.Admin, "Administration"),
        };

        foreach (var (command, page, title) in commands)
        {
            command.Execute(null);
            Assert.Equal(page, home.CurrentPageName);
            Assert.Equal(page.ToString(), home.CurrentRoute);
            Assert.Equal(title, home.ViewTitleName);
        }

        // The sidebar's routes are exactly the page names its commands open.
        Assert.All(SidebarPages, p => Assert.True(Enum.TryParse<ApplicationPageNames>(p.Route, out _), p.Route));
    }

    [Fact]
    public void A_physicist_cannot_open_the_administrator_pages()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Physicist);

        home.GoToTestSuitesCommand.Execute(null);
        home.GoToReportTemplatesCommand.Execute(null);
        home.GoToAdminCommand.Execute(null);
        Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);
    }

    [Fact]
    public void Search_results_open_the_site_workspace_or_the_equipment_manager_and_settings_clear_the_sidebar_highlight()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Physicist);

        // A site, unit or test opens its Site Workspace (D238, EQM-04).
        home.OpenSearchHit(new SearchHit(SearchHit.Site, "Site", "", 1, SiteId: 1));
        Assert.Equal(ApplicationPageNames.SiteWorkspace, home.CurrentPageName);
        Assert.Equal("SiteWorkspace", home.CurrentRoute);

        // EQM-04: the Equipment Manager no longer shows unit tabs, so a test opens on its unit's Tests tab in the hub.
        home.OpenSearchHit(new SearchHit(SearchHit.Test, "Test", "", 1, 1, 1));
        Assert.Equal(ApplicationPageNames.SiteWorkspace, home.CurrentPageName);
        Assert.Equal("SiteWorkspace", home.CurrentRoute);

        home.GoToSettingsCommand.Execute(null);
        Assert.Equal("Settings", home.CurrentRoute);
        Assert.DoesNotContain(SidebarPages, p => p.Route == home.CurrentRoute);   // no sidebar item is highlighted
    }

    [Fact]
    public void Clients_start_on_the_Client_Dashboard_and_cannot_open_physicist_pages()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Client);

        Assert.Equal(ApplicationPageNames.ClientDashboard, home.CurrentPageName);   // D296
        home.GoToClientReportViewerCommand.Execute(null);
        home.GoToEquipmentManagerCommand.Execute(null);
        home.GoToSiteWorkspaceCommand.Execute(null);
        home.GoToShieldingCommand.Execute(null);
        home.GoToDicomViewerCommand.Execute(null);
        home.GoToSimulationCommand.Execute(null);
        home.GoToSimPhysicsCommand.Execute(null);
        home.GoToCbtCommand.Execute(null);
        Assert.Equal(ApplicationPageNames.ClientReportViewer, home.CurrentPageName);

        // Sim Med is for every signed-in account, clients too (D152).
        home.GoToSimMedCommand.Execute(null);
        Assert.Equal(ApplicationPageNames.SimMed, home.CurrentPageName);
    }

    [Fact]
    public void Trainees_start_on_Sim_Med_and_open_only_the_education_pages()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Trainee);
        Assert.Equal(ApplicationPageNames.SimMed, home.CurrentPageName);

        // Physicist-only and client pages stay shut (D163).
        home.GoToDashboardCommand.Execute(null);
        home.GoToBoardsCommand.Execute(null);
        home.GoToEquipmentManagerCommand.Execute(null);
        home.GoToQualityControlCommand.Execute(null);
        home.GoToShieldingCommand.Execute(null);
        home.GoToDosimetryCommand.Execute(null);
        home.GoToTestSuitesCommand.Execute(null);
        home.GoToClientReportViewerCommand.Execute(null);
        home.GoToClientDashboardCommand.Execute(null);
        Assert.Equal(ApplicationPageNames.SimMed, home.CurrentPageName);

        (IRelayCommand Command, ApplicationPageNames Page)[] education =
        [
            (home.GoToSimulationCommand, ApplicationPageNames.Simulation), (home.GoToSimPhysicsCommand, ApplicationPageNames.SimPhysics),
            (home.GoToCbtCommand, ApplicationPageNames.Cbt), (home.GoToResourcesCommand, ApplicationPageNames.Resource),
            (home.GoToDicomViewerCommand, ApplicationPageNames.DicomViewer),
        ];
        foreach (var (command, page) in education)
        {
            command.Execute(null);
            Assert.Equal(page, home.CurrentPageName);
        }
    }

    [AvaloniaFact]
    public void A_trainee_sees_the_physics_tools_and_education_pages_and_no_site_search()
    {
        using var db = TestDatabase.Create();
        UserManager.AddUser(new User { Username = "trainee", FirstName = "Tess", AccessLevel = AccessLevels.Trainee }, "trainee-pass");
        var (main, _, view, window) = ShowSignedIn("trainee", "trainee-pass");
        try
        {
            Assert.True(main.IsTrainee);
            var shown = view.GetVisualDescendants().OfType<SidebarItem>().Where(i => i.IsEffectivelyVisible).Select(i => SidebarLabels.Of(i));
            Assert.Equal(new[] { "DICOM Viewer", "Resources", "Sim Rad", "Sim Physics", "Sim Med", "CBT", "Logbook" }, shown);
            Assert.Equal(new[] { "PHYSICS TOOLS", "EDUCATION AND TRAINING" }, view.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Classes.Contains("SectionLabel") && t.IsEffectivelyVisible).Select(t => t.Text));
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBox>(), t => t.Name == "SearchBox" && t.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void An_administrator_sees_every_page_once_under_its_section_and_one_account_menu()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        UserManager.AddUser(new User { Username = "client", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass");
        var main = NewMain();
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        var home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        var view = new HomeView { DataContext = home };
        var window = new Window { Width = 1600, Height = 1000, DataContext = main, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Practice, Physics tools and Education start collapsed for staff; expand them to verify every page once in order.
        Assert.False(home.IsPracticeExpanded);
        Assert.False(home.IsPhysicsToolsExpanded);
        Assert.False(home.IsEducationExpanded);
        home.IsPracticeExpanded = true;
        home.IsPhysicsToolsExpanded = true;
        home.IsEducationExpanded = true;
        Dispatcher.UIThread.RunJobs();
        var items = view.GetVisualDescendants().OfType<SidebarItem>().Where(i => i.IsEffectivelyVisible).ToList();
        Assert.Equal(SidebarPages.Select(p => p.Label), items.Select(i => SidebarLabels.Of(i)));
        Assert.Equal(SidebarPages.Select(p => p.Route), items.Select(i => i.Route));
        Assert.Equal(SectionLabels, view.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("SectionLabel") && t.IsEffectivelyVisible).Select(t => t.Text));

        // QC and Test Suites no longer share an icon (review finding 32).
        SidebarItem Page(string route) => items.Single(i => i.Route == route);
        LucideIconKind? Icon(string route) => Page(route).GetVisualDescendants().OfType<LucideIcon>().Single().Kind;
        Assert.NotEqual(Icon("QualityControl"), Icon("TestSuites"));

        // The highlight follows the current page, however it was opened.
        Assert.True(Page("Dashboard").IsChecked);
        home.GoToFollowUpsCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Page("FollowUps").IsChecked);
        Assert.Single(items, i => i.IsChecked == true);

        // Every sidebar item's own command opens the page its route names.
        Assert.Equal(SidebarPages.Length, items.Count);
        foreach (var item in items)
        {
            item.Command!.Execute(null);
            Assert.Equal(Enum.Parse<ApplicationPageNames>(item.Route), home.CurrentPageName);
            Assert.Equal(item.Route, home.CurrentRoute);
        }

        // The footer is one account button: Test Suites, Report Templates, Settings and Administration have no
        // buttons of their own there.
        var buttons = view.GetVisualDescendants().OfType<Button>().Where(b => b is not SidebarItem).ToList();
        Assert.DoesNotContain(buttons, b => ToolTip.GetTip(b) is "Settings" or "Administration" or "Test Suites" or "Report Templates");
        var account = view.FindControl<Button>("AccountButton")!;
        Assert.Contains(account.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == main.UsersName);

        var menu = Assert.IsType<MenuFlyout>(account.Flyout);
        Assert.Equal(new[] { "Settings", "Administration", "Preview as Client…", "What's New", "User Guide", "Report a Problem…", "Keyboard Shortcuts", "-", "Wall Display", "Switch Practice", "Sign out", "Exit Olympus…" },
            menu.Items.Select(i => i switch { MenuItem m => m.Header as string, Separator => "-", _ => null }));
        MenuItem Entry(string header) => menu.Items.OfType<MenuItem>().Single(m => m.Header as string == header);
        Assert.Contains("Destructive", Entry("Exit Olympus…").Classes);
        // The account button's second line is the access level; the job role moved to the tooltip.
        Assert.Contains(account.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == main.AccessLevelName);
        Assert.Equal(AccessLevels.Name(AccessLevels.Administrator), main.AccessLevelName);
        Assert.Equal(main.AccountTooltip, ToolTip.GetTip(account));
        // Sign out shows its shortcut; Exit Olympus… shows none (Alt+F4 closes the window without asking).
        Assert.Equal(new KeyGesture(Key.Q, KeyModifiers.Control | KeyModifiers.Shift), Entry("Sign out").InputGesture);
        Assert.Equal(new KeyGesture(Key.F4, KeyModifiers.Alt), Entry("Exit Olympus…").InputGesture); // the window asks the same question on Alt+F4
        Assert.All(menu.Items.OfType<MenuItem>(), m => Assert.NotNull(m.Icon));

        menu.ShowAt(account);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Entry("Administration").IsVisible);
        Assert.False(Entry("Switch Practice").IsVisible);   // one practice on this computer (Q86)
        Entry("Settings").Command!.Execute(null);
        Assert.Equal(ApplicationPageNames.Settings, home.CurrentPageName);
        Entry("Administration").Command!.Execute(null);
        Assert.Equal(ApplicationPageNames.Admin, home.CurrentPageName);
        menu.Hide();
        Dispatcher.UIThread.RunJobs();

        // A client's account menu has no Administration.
        main.LogoutCommand.Execute(null);
        main.LoginCommand.Execute(new[] { "client", "client-pass" });
        Dispatcher.UIThread.RunJobs();
        menu.ShowAt(account);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Entry("Administration").IsVisible);
        menu.Hide();
        window.Close();
    }

    [AvaloniaFact]
    public void Ctrl_Shift_Q_signs_out_like_the_account_menu_item()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (main, _, view, window) = ShowSignedIn("Admin", "Admin");
        try
        {
            var search = view.GetVisualDescendants().OfType<TextBox>().First();
            search.Focus();
            search.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = Key.Q, KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift, Source = search
            });
            Assert.Null(main.CurrentUser);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_physicist_sees_every_page_but_the_administrator_pages_and_an_account_menu_without_Administration()
    {
        using var db = TestDatabase.Create();
        UserManager.AddUser(new User { Username = "physicist", FirstName = "Phil", AccessLevel = AccessLevels.Physicist }, "physicist-pass");
        var (main, home, view, window) = ShowSignedIn("physicist", "physicist-pass");
        Assert.False(main.IsAdministrator);

        // Practice, Physics tools and Education start collapsed for staff; expand them to verify every page and section label.
        Assert.False(home.IsPracticeExpanded);
        Assert.False(home.IsPhysicsToolsExpanded);
        Assert.False(home.IsEducationExpanded);
        home.IsPracticeExpanded = true;
        home.IsPhysicsToolsExpanded = true;
        home.IsEducationExpanded = true;
        Dispatcher.UIThread.RunJobs();
        var all = view.GetVisualDescendants().OfType<SidebarItem>().ToList();
        var shown = all.Where(i => i.IsEffectivelyVisible).ToList();
        Assert.Equal(new[]
        {
            "Dashboard", "Boards", "Messages", "Site Workspace", "Equipment Manager", "QC", "Follow-ups", "Test Equipment", "Shielding", "Dosimetry",
            "Compliance", "Site Groups", "Agreements",
            "DICOM Viewer", "Resources", "Sim Rad", "Sim Physics", "Sim Med", "CBT",
        }, shown.Select(i => SidebarLabels.Of(i)));
        Assert.False(all.Single(i => i.Route == "TestSuites").IsEffectivelyVisible);
        Assert.False(all.Single(i => i.Route == "ReportTemplates").IsEffectivelyVisible);
        Assert.Equal(SectionLabels, view.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("SectionLabel") && t.IsEffectivelyVisible).Select(t => t.Text));

        // The account menu has Settings but not Administration.
        var account = view.GetVisualDescendants().OfType<Button>().Where(b => b is not SidebarItem)
            .Single(b => ToolTip.GetTip(b) as string == "Account");
        var menu = Assert.IsType<MenuFlyout>(account.Flyout);
        MenuItem Entry(string header) => menu.Items.OfType<MenuItem>().Single(m => m.Header as string == header);
        menu.ShowAt(account);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Entry("Administration").IsVisible);
        Assert.True(Entry("Settings").IsVisible);
        menu.Hide();
        window.Close();
    }

    [AvaloniaFact]
    public void The_collapsed_sidebar_hides_the_section_labels_and_keeps_the_account_button()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (_, _, view, window) = ShowSignedIn("Admin", "Admin");

        var sidebar = view.GetVisualDescendants().OfType<ShadUI.Sidebar>().Single();
        // ShadUI animates the width; with no animation it sets Width to MinWidth (collapsed) or the remembered expanded
        // width at once, which is what is checked here.
        sidebar.CollapseAnimationDuration = 0;
        sidebar.ExpandAnimationDuration = 0;
        var toggler = view.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => t.Name == "Toggler");
        var labels = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("SectionLabel")).ToList();
        var account = view.GetVisualDescendants().OfType<Button>().Where(b => b is not SidebarItem)
            .Single(b => ToolTip.GetTip(b) as string == "Account");
        Assert.Equal(SectionLabels.Length, labels.Count(l => l.IsEffectivelyVisible));

        toggler.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(sidebar.Expanded);
        Assert.All(labels, l => Assert.False(l.IsEffectivelyVisible, l.Text));
        Assert.True(account.IsEffectivelyVisible);
        var collapsed = Token("SidebarCollapsedWidth");
        Assert.InRange(sidebar.Width, collapsed - 1, collapsed + 1);

        toggler.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(sidebar.Expanded);
        Assert.Equal(SectionLabels.Length, labels.Count(l => l.IsEffectivelyVisible));
        Assert.False(labels.Single(l => l.Text == "CLIENT APPLICATIONS").IsEffectivelyVisible);
        Assert.True(account.IsEffectivelyVisible);
        var expanded = Token("SidebarWidth");
        Assert.InRange(sidebar.Width, expanded - 1, expanded + 1);
        window.Close();
    }

    /// <summary>A size token from the app's resources.</summary>
    private static double Token(string key)
    {
        var app = Avalonia.Application.Current!;
        Assert.True(app.TryGetResource(key, app.ActualThemeVariant, out var value), $"{key} not found");
        return Assert.IsType<double>(value);
    }

    /// <summary>Signs in through the main window's view model and shows the home view in a plain window (where popups can open).</summary>
    private static (MainViewModel Main, HomeViewModel Home, HomeView View, Window Window) ShowSignedIn(string username, string password)
    {
        var main = NewMain();
        main.LoginCommand.Execute(new[] { username, password });
        var home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        var view = new HomeView { DataContext = home };
        var window = new Window { Width = 1600, Height = 1000, DataContext = main, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (main, home, view, window);
    }

    [AvaloniaFact]
    public void Exit_Olympus_asks_first_and_only_the_Exit_Olympus_button_closes_the_app()
    {
        using var db = TestDatabase.Create();
        var main = NewMain();
        var closed = 0;
        main.CloseApplication = () => closed++;
        var (window, host) = DialogProbe.Show(main.Dialog);

        main.ExitCommand.Execute(null);
        Assert.True(IsAsking(host));
        Assert.Contains(host.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Exit Olympus?");
        Assert.Equal(0, closed);

        Press(host, "Cancel");
        Assert.False(IsAsking(host));
        Assert.Equal(0, closed);

        main.ExitCommand.Execute(null);
        Assert.True(IsAsking(host));
        Press(host, "Exit Olympus");
        Assert.Equal(1, closed);
        window.Close();
    }

    [AvaloniaFact]
    public void Escape_cancels_Exit_Olympus()
    {
        using var db = TestDatabase.Create();
        var main = NewMain();
        var closed = 0;
        main.CloseApplication = () => closed++;
        var (window, host) = DialogProbe.Show(main.Dialog);

        main.ExitCommand.Execute(null);
        Assert.True(IsAsking(host));
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.False(IsAsking(host));
        Assert.Equal(0, closed);
        window.Close();
    }

    /// <summary>
    /// True while the host shows a dialog. A closed dialog stays in the tree while it fades out, but ShadUI's
    /// DialogHost makes its dialog surface (Border#DialogContent) stop taking clicks as soon as it closes.
    /// </summary>
    private static bool IsAsking(DialogHost host)
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DialogContent").IsHitTestVisible;
    }

    /// <summary>Clicks the open dialog's button with this text.</summary>
    private static void Press(DialogHost host, string text)
    {
        Dispatcher.UIThread.RunJobs();
        var button = host.GetVisualDescendants().OfType<Button>()
            .First(b => (b.Content as string)?.Trim() == text && b.IsEffectivelyVisible);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void Open_command_bar_from_sidebar_opens_command_bar()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Administrator);
        Assert.False(home.CommandBar.IsOpen);

        home.OpenCommandBarCommand.Execute(null);

        Assert.True(home.CommandBar.IsOpen);
        home.CommandBar.Close();
    }
}
