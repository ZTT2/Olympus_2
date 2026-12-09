using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>Pop out: the page on screen opened again in a page window, which disposes it when it closes.</summary>
public class PageWindowTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "page-windows-" + Guid.NewGuid().ToString("N"));

    public PageWindowTests() => ListViewMemory.Store = new ListViewStore(() => Path.Combine(_folder, ListViewStore.FileName));

    public void Dispose()
    {
        PageWindow.CloseAll();
        ListViewMemory.Store = null;
        GlobalConfig.currentUser = null;
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>A page that records its disposal (Boards in this shell's page factory).</summary>
    private sealed class DisposablePage : PageViewModel, IDisposable
    {
        public bool IsDisposed { get; private set; }
        public void Dispose() => IsDisposed = true;
    }

    private static HomeViewModel Shell() => new(new PageFactory(name => name switch
    {
        ApplicationPageNames.FollowUps => new FollowUpsViewModel(),
        ApplicationPageNames.Boards => new DisposablePage { PageName = name },
        _ => new PageViewModel { PageName = name }
    }));

    [AvaloniaFact]
    public void Pop_out_opens_a_new_copy_of_the_page_with_its_filters_in_a_window_and_the_main_window_goes_to_the_start_page()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var home = Shell();
        home.GoToFollowUpsCommand.Execute(null);
        var shown = (FollowUpsViewModel)home.CurrentView;
        shown.FilterText = "CT";
        Assert.True(home.CanPopOut);

        home.PopOutCommand.Execute(null);

        var window = Assert.Single(PageWindow.OpenNow);
        var vm = Assert.IsType<PageWindowViewModel>(window.DataContext);
        var copy = Assert.IsType<FollowUpsViewModel>(vm.Page);
        Assert.NotSame(shown, copy);
        Assert.Equal("CT", copy.FilterText);
        Assert.Equal("Follow-ups · Olympus", window.Title);
        Assert.True(vm.ListViews.IsAvailable);
        Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);

        // The window shows the page's own view, which brings its dialog and toast hosts.
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(window.GetVisualDescendants(), v => v is FollowUpsView);
        Assert.Contains(window.GetVisualDescendants(), v => v is ShadUI.DialogHost);
    }

    [AvaloniaFact]
    public void Closing_the_window_disposes_the_page_and_keeps_its_filters()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var home = Shell();
        home.GoToBoardsCommand.Execute(null);
        home.PopOutCommand.Execute(null);
        var window = Assert.Single(PageWindow.OpenNow);
        var vm = (PageWindowViewModel)window.DataContext!;
        var page = Assert.IsType<DisposablePage>(vm.Page);
        Assert.False(page.IsDisposed);

        window.Close();
        Assert.True(page.IsDisposed);
        Assert.True(vm.IsClosed);
        Assert.Equal(0, PageWindow.OpenCount);

        // A Follow-ups window's filters are there the next time the page opens.
        home.GoToFollowUpsCommand.Execute(null);
        home.PopOutCommand.Execute(null);
        var followUps = (PageWindowViewModel)Assert.Single(PageWindow.OpenNow).DataContext!;
        ((FollowUpsViewModel)followUps.Page).FilterText = "MR";
        PageWindow.CloseAll();   // as sign-out does
        Assert.Equal(0, PageWindow.OpenCount);
        home.GoToFollowUpsCommand.Execute(null);
        Assert.Equal("MR", ((FollowUpsViewModel)home.CurrentView).FilterText);
    }

    [AvaloniaFact]
    public void Pages_that_cannot_be_copied_safely_are_never_popped_out()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        foreach (var page in new[]
                 {
                     ApplicationPageNames.Admin, ApplicationPageNames.Settings, ApplicationPageNames.TestSuites, ApplicationPageNames.ReportTemplates,
                     ApplicationPageNames.Shielding, ApplicationPageNames.Resource, ApplicationPageNames.DicomViewer,
                     ApplicationPageNames.Simulation, ApplicationPageNames.SimMed, ApplicationPageNames.SimPhysics, ApplicationPageNames.Login,
                 })
            Assert.False(HomeViewModel.CanPopOutPage(page), page.ToString());
        foreach (var page in new[]
                 {
                     ApplicationPageNames.Dashboard, ApplicationPageNames.Boards, ApplicationPageNames.EquipmentManager, ApplicationPageNames.SiteWorkspace,
                     ApplicationPageNames.QualityControl, ApplicationPageNames.FollowUps, ApplicationPageNames.TestEquipment, ApplicationPageNames.Dosimetry,
                     ApplicationPageNames.ClientReportViewer, ApplicationPageNames.ClientDashboard, ApplicationPageNames.Cbt,
                 })
            Assert.True(HomeViewModel.CanPopOutPage(page), page.ToString());

        var home = Shell();
        home.GoToSettingsCommand.Execute(null);
        Assert.False(home.CanPopOut);
        home.PopOutCommand.Execute(null);
        Assert.Equal(0, PageWindow.OpenCount);
        Assert.Equal(ApplicationPageNames.Settings, home.CurrentPageName);
    }

    [AvaloniaFact]
    public void The_header_shows_Pop_out_only_for_pages_that_can_be_popped_out()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var home = Shell();
        var view = new HomeView { DataContext = home };
        var window = new Avalonia.Controls.Window { Width = 1600, Height = 1000, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var popOut = view.FindControl<Avalonia.Controls.Button>("PopOutButton")!;
            Assert.True(popOut.IsEffectivelyVisible);
            home.GoToSettingsCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(popOut.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }
}
