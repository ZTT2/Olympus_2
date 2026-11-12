using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Sidebar page groups (Physics Testing, Radiation Safety, Physics Tools) and the current-page highlight.</summary>
public class HomeSidebarTests
{
    /// <summary>A home page whose pages are empty stand-ins, signed in at <paramref name="level"/>.</summary>
    private static HomeViewModel NewHome(int level)
    {
        GlobalConfig.currentUser = new User
        {
            Username = "sidebar.test", FirstName = "Sidebar", LastName = "Test", AccessLevel = level, Role = "Test"
        };
        return new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
    }

    [Fact]
    public void Groups_hold_the_agreed_pages_in_order()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Physicist);

        Assert.Equal(new[] { "Physics Testing", "Radiation Safety", "Physics Tools" }, home.PageGroups.Select(g => g.Title));
        Assert.Equal(new[]
        {
            ApplicationPageNames.EquipmentManager, ApplicationPageNames.QualityControl,
            ApplicationPageNames.FollowUps, ApplicationPageNames.TestEquipment
        }, home.PhysicsTesting.Pages);
        Assert.Equal(new[] { ApplicationPageNames.Shielding, ApplicationPageNames.Dosimetry }, home.RadiationSafety.Pages);
        Assert.Equal(new[]
        {
            ApplicationPageNames.DicomViewer, ApplicationPageNames.Resource,
            ApplicationPageNames.TestSuites, ApplicationPageNames.ReportTemplates
        }, home.PhysicsTools.Pages);
    }

    [Fact]
    public void Administrators_open_Test_Suites_and_Report_Templates_from_Physics_Tools()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Administrator);

        home.GoToTestSuitesCommand.Execute(null);
        Assert.True(home.PhysicsTools.IsExpanded);
        Assert.True(home.PhysicsTools.ContainsCurrentPage);
        Assert.Equal("TestSuites", home.CurrentRoute);

        home.GoToReportTemplatesCommand.Execute(null);
        Assert.True(home.PhysicsTools.ContainsCurrentPage);
        Assert.Equal("ReportTemplates", home.CurrentRoute);
    }

    [Fact]
    public void Groups_start_closed_on_the_dashboard_and_the_header_opens_and_closes_them()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Physicist);

        Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);
        Assert.Equal("Dashboard", home.CurrentRoute);
        Assert.All(home.PageGroups, g => Assert.False(g.IsExpanded));

        home.RadiationSafety.ToggleCommand.Execute(null);
        Assert.True(home.RadiationSafety.IsExpanded);
        Assert.False(home.PhysicsTesting.IsExpanded);                 // groups open independently
        Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);   // a header opens no page

        home.RadiationSafety.ToggleCommand.Execute(null);
        Assert.False(home.RadiationSafety.IsExpanded);
    }

    [Fact]
    public void Opening_a_page_opens_its_group_and_sets_the_route_and_title()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Physicist);

        home.GoToTestEquipmentCommand.Execute(null);
        Assert.True(home.PhysicsTesting.IsExpanded);
        Assert.True(home.PhysicsTesting.ContainsCurrentPage);
        Assert.Equal("TestEquipment", home.CurrentRoute);

        home.GoToDosimetryCommand.Execute(null);
        Assert.True(home.RadiationSafety.IsExpanded);
        Assert.True(home.PhysicsTesting.IsExpanded);                  // leaving a group doesn't close it
        Assert.False(home.PhysicsTesting.ContainsCurrentPage);

        home.GoToResourcesCommand.Execute(null);
        Assert.True(home.PhysicsTools.IsExpanded);
        Assert.Equal("Resource", home.CurrentRoute);

        home.GoToQualityControlCommand.Execute(null);
        Assert.Equal("QC", home.ViewTitleName);
    }

    [Fact]
    public void A_closed_group_holding_the_current_page_highlights_its_header()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Physicist);

        home.GoToShieldingCommand.Execute(null);
        Assert.False(home.RadiationSafety.IsHighlighted);             // open: the page is highlighted instead

        home.RadiationSafety.ToggleCommand.Execute(null);
        Assert.True(home.RadiationSafety.IsHighlighted);
        Assert.False(home.PhysicsTesting.IsHighlighted);

        home.GoToDashboardCommand.Execute(null);
        Assert.False(home.RadiationSafety.IsHighlighted);
        Assert.False(home.RadiationSafety.IsExpanded);                // stays as the user left it
    }

    [Fact]
    public void Search_results_open_physics_testing_and_settings_clear_the_sidebar_highlight()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Physicist);

        home.OpenSearchHit(new SearchHit(SearchHit.Site, "Site", "", 1, SiteId: 1));
        Assert.Equal(ApplicationPageNames.EquipmentManager, home.CurrentPageName);
        Assert.True(home.PhysicsTesting.IsExpanded);

        home.GoToSettingsCommand.Execute(null);
        Assert.Equal("Settings", home.CurrentRoute);
        Assert.All(home.PageGroups, g => Assert.False(g.ContainsCurrentPage));
    }

    [Fact]
    public void Clients_start_on_the_client_report_viewer_and_cannot_open_grouped_pages()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Client);

        // The Client Report Viewer inherits the Equipment Manager's view model; it must not open Physics Testing.
        Assert.Equal(ApplicationPageNames.ClientReportViewer, home.CurrentPageName);
        Assert.All(home.PageGroups, g => Assert.False(g.IsExpanded));

        home.GoToEquipmentManagerCommand.Execute(null);
        home.GoToShieldingCommand.Execute(null);
        home.GoToDicomViewerCommand.Execute(null);
        Assert.Equal(ApplicationPageNames.ClientReportViewer, home.CurrentPageName);
        Assert.All(home.PageGroups, g => Assert.False(g.ContainsCurrentPage));
    }

    [AvaloniaFact]
    public void The_sidebar_highlights_the_current_page_and_header_clicks_keep_it()
    {
        using var db = TestDatabase.Create();
        var home = NewHome(AccessLevels.Administrator);
        var view = new HomeView { DataContext = home };
        var window = new Window { Width = 1600, Height = 1000, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var items = view.GetVisualDescendants().OfType<SidebarItem>().ToList();
        SidebarItem Page(string route) => items.Single(i => i.Route == route);
        SidebarItem Header(string group) => items.Single(i => i.GroupName == "PageGroupHeader." + group);

        Assert.True(Page("Dashboard").IsChecked);

        home.GoToFollowUpsCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Page("FollowUps").IsChecked);
        Assert.False(Page("Dashboard").IsChecked);
        Assert.False(Header("PhysicsTesting").IsChecked);

        // Clicking another group's header opens it without moving the highlight off the current page.
        Header("PhysicsTools").SetCurrentValue(ToggleButton.IsCheckedProperty, true);   // what a click does to a radio-style item
        home.PhysicsTools.ToggleCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Header("PhysicsTools").IsChecked);
        Assert.True(Page("FollowUps").IsChecked);

        // Closing the current page's group highlights its header instead.
        home.PhysicsTesting.ToggleCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Header("PhysicsTesting").IsChecked);
        window.Close();
    }
}
