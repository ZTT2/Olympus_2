using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Page lifetime (FND-06 / SHL-02, P1-P3): kept pages (<see cref="KeptPages"/>, the shell's navigation), tabs read on first
/// open (<see cref="LazyTab{T}"/>, <see cref="LazyTabs"/>) and the virtualising list (<see cref="VirtualItemsControl"/>).
/// </summary>
public class PageLifetimeTests
{
    /// <summary>A page that opts in, counting its refreshes and whether it was disposed.</summary>
    private sealed class KeptPage : PageViewModel, IKeptPage, IDisposable
    {
        public int Refreshes { get; private set; }
        public bool IsDisposed { get; private set; }
        public void RefreshOnReturn() => Refreshes++;
        public void Dispose() => IsDisposed = true;
    }

    private static User Physicist(int id = 9001) =>
        new() { UserId = id, Username = "phys" + id, FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };

    /// <summary>Follow-ups, Dosimetry, Shielding, Test Equipment, QC and Boards opt in; every other page is plain.</summary>
    private static readonly ApplicationPageNames[] KeptNames =
    {
        ApplicationPageNames.FollowUps, ApplicationPageNames.Dosimetry, ApplicationPageNames.Shielding,
        ApplicationPageNames.TestEquipment, ApplicationPageNames.QualityControl, ApplicationPageNames.Boards,
    };

    private static HomeViewModel Shell(List<PageViewModel> made) =>
        new(new PageFactory(name =>
        {
            PageViewModel page = KeptNames.Contains(name) ? new KeptPage() : new PageViewModel();
            page.PageName = name;
            made.Add(page);
            return page;
        }));

    private static void SignedIn(Action test, User? user = null)
    {
        GlobalConfig.currentUser = user ?? Physicist();
        try { test(); }
        finally { GlobalConfig.currentUser = null; }
    }

    // ------------------------------------------------------------------ KeptPages

    [Fact]
    public void Keeps_only_opted_in_pages_for_their_account_and_lets_the_least_recent_go()
    {
        var cache = new KeptPages(capacity: 2);
        var a = new KeptPage();
        var b = new KeptPage();
        var c = new KeptPage();

        Assert.Empty(cache.Keep(ApplicationPageNames.Admin, new PageViewModel(), 1));     // not IKeptPage
        Assert.Equal(0, cache.Count);
        Assert.Empty(cache.Keep(ApplicationPageNames.FollowUps, a, 1));
        Assert.Empty(cache.Keep(ApplicationPageNames.Dosimetry, b, 1));
        Assert.Same(a, cache.Find(ApplicationPageNames.FollowUps, 1));                      // now the most recent
        Assert.Null(cache.Find(ApplicationPageNames.FollowUps, 2));                         // another account
        Assert.Equal(new PageViewModel[] { b }, cache.Keep(ApplicationPageNames.Shielding, c, 1));
        Assert.True(cache.Contains(a));
        Assert.False(cache.Contains(b));

        var again = new KeptPage();
        Assert.Equal(new PageViewModel[] { a }, cache.Keep(ApplicationPageNames.FollowUps, again, 2)); // same name: replaced
        Assert.Same(c, cache.Forget(ApplicationPageNames.Shielding));
        Assert.Equal(new PageViewModel[] { again }, cache.Clear());
        Assert.Equal(0, cache.Count);
    }

    // ------------------------------------------------------------------ the shell

    [AvaloniaFact]
    public void A_kept_page_comes_back_as_the_same_page_and_reads_again_while_other_pages_are_new() => SignedIn(() =>
    {
        var made = new List<PageViewModel>();
        var home = Shell(made);

        home.GoToFollowUpsCommand.Execute(null);
        var followUps = Assert.IsType<KeptPage>(home.CurrentView);
        Assert.Equal(0, followUps.Refreshes);
        home.GoToDashboardCommand.Execute(null);
        var dashboard = home.CurrentView;
        Assert.False(followUps.IsDisposed);                                    // left, but kept

        home.GoToFollowUpsCommand.Execute(null);
        Assert.Same(followUps, home.CurrentView);
        Assert.Equal(1, followUps.Refreshes);
        home.GoToFollowUpsCommand.Execute(null);                               // its sidebar entry again: reads again in place
        Assert.Same(followUps, home.CurrentView);
        Assert.Equal(2, followUps.Refreshes);

        home.GoToDashboardCommand.Execute(null);
        Assert.NotSame(dashboard, home.CurrentView);                           // not kept: new on every visit
    });

    [AvaloniaFact]
    public void At_most_five_pages_are_kept_and_the_one_let_go_is_disposed() => SignedIn(() =>
    {
        var made = new List<PageViewModel>();
        var home = Shell(made);
        home.GoToFollowUpsCommand.Execute(null);
        var first = (KeptPage)home.CurrentView;
        home.GoToDosimetryCommand.Execute(null);
        home.GoToShieldingCommand.Execute(null);
        home.GoToTestEquipmentCommand.Execute(null);
        home.GoToQualityControlCommand.Execute(null);
        Assert.False(first.IsDisposed);
        home.GoToBoardsCommand.Execute(null);                                  // the sixth

        Assert.Equal(KeptPages.DefaultCapacity, home.KeptPages.Count);
        Assert.True(first.IsDisposed);
        home.GoToFollowUpsCommand.Execute(null);
        Assert.NotSame(first, home.CurrentView);
    });

    [AvaloniaFact]
    public void A_new_sign_in_or_another_account_never_gets_the_last_accounts_page() => SignedIn(() =>
    {
        var made = new List<PageViewModel>();
        var home = Shell(made);
        home.GoToFollowUpsCommand.Execute(null);
        var mine = (KeptPage)home.CurrentView;
        home.GoToDashboardCommand.Execute(null);

        GlobalConfig.currentUser = Physicist(9002);
        home.GoToFollowUpsCommand.Execute(null);
        Assert.NotSame(mine, home.CurrentView);
        Assert.True(mine.IsDisposed);                                          // replaced under its name

        var theirs = (KeptPage)home.CurrentView;
        home.ForgetKeptPages();                                                // MainViewModel.GoToHome, each sign-in
        home.ShowStartPage();
        Assert.True(theirs.IsDisposed);
        Assert.Equal(0, home.KeptPages.Count);
    });

    [AvaloniaFact]
    public void Pop_out_lets_the_main_windows_kept_copy_go() => SignedIn(() =>
    {
        var made = new List<PageViewModel>();
        var home = Shell(made);
        var shown = HomeViewModel.ShowPageWindow;
        PageWindowViewModel? window = null;
        HomeViewModel.ShowPageWindow = w => window = w;
        try
        {
            home.GoToFollowUpsCommand.Execute(null);
            var kept = (KeptPage)home.CurrentView;
            home.PopOutCommand.Execute(null);

            Assert.NotNull(window);
            Assert.NotSame(kept, window!.Page);
            Assert.True(kept.IsDisposed);
            Assert.False(home.KeptPages.Contains(kept));
        }
        finally
        {
            HomeViewModel.ShowPageWindow = shown;
        }
    });

    // ------------------------------------------------------------------ the proof page: Dosimetry

    private static int Save(int siteId, string mrn) =>
        DoseReports.Save(new DoseReport
        {
            SiteId = siteId, PatientMrn = mrn, ExamType = DoseReport.Fluoroscopy, ExamDate = DateTime.Today,
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.SkinDose] = 600 }
        });

    [AvaloniaFact]
    public void Dosimetry_kept_between_visits_shows_reports_added_elsewhere_and_keeps_its_filters()
    {
        using var db = TestDatabase.Create();                                  // before signing in: it signs out
        SignedIn(() => KeptDosimetry(db));
    }

    private static void KeptDosimetry(TestDatabase db)
    {
        var (site, _) = db.AddSiteAndUnit("Dose Site", "SN-D1");
        var siteId = site.SiteID!.Value;
        Save(siteId, "M-1");
        Save(siteId, "M-2");
        var home = new HomeViewModel(new PageFactory(name =>
            name == ApplicationPageNames.Dosimetry ? new DosimetryViewModel() : new PageViewModel { PageName = name }));

        home.GoToDosimetryCommand.Execute(null);
        var page = Assert.IsType<DosimetryViewModel>(home.CurrentView);
        page.SelectedSite = page.Sites.Single(s => s.SiteID == siteId);
        page.Filters.Chip(DosimetryViewModel.ChipThisYear)!.IsActive = true;
        page.Filters.SearchText = "M-";
        page.Selected = page.Items.Single(i => i.Report.PatientMrn == "M-2");
        home.GoToDashboardCommand.Execute(null);

        // Meanwhile, elsewhere: a new report for the site, and a new site.
        Save(siteId, "M-3");
        db.AddSiteAndUnit("Another Site", "SN-D2");

        home.GoToDosimetryCommand.Execute(null);
        Assert.Same(page, home.CurrentView);
        Assert.Contains(page.Items, i => i.Report.PatientMrn == "M-3");
        Assert.Contains(page.Sites, s => s.Name == "Another Site");
        Assert.Equal(siteId, page.SelectedSite?.SiteID);
        Assert.True(page.Filters.IsOn(DosimetryViewModel.ChipThisYear));
        Assert.Equal("M-", page.Filters.SearchText);
        Assert.Equal("M-2", page.Selected?.Report.PatientMrn);
        Assert.Equal("3 of 3", page.ShownText);
    }

    [AvaloniaFact]
    public void Dosimetry_returning_with_the_same_sites_keeps_the_site_list_and_its_chips() => SignedIn(() =>
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Dose Site", "SN-D1");
        Save(site.SiteID!.Value, "M-1");
        var page = new DosimetryViewModel();
        var listed = page.Sites[0];
        page.SelectedSite = listed;
        page.Filters.Chip(DosimetryViewModel.ChipThisYear)!.IsActive = true;

        page.RefreshOnReturn();

        Assert.Same(listed, page.Sites[0]);
        Assert.Same(listed, page.SelectedSite);
        Assert.True(page.Filters.IsOn(DosimetryViewModel.ChipThisYear));
    });

    [AvaloniaFact]
    public void A_kept_page_shown_again_in_a_new_view_draws_its_rows() => SignedIn(() =>
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Dose Site", "SN-D1");
        Save(site.SiteID!.Value, "M-1");
        var page = new DosimetryViewModel();
        var host = new ContentControl { Content = page };
        var window = new Window { Width = 1400, Height = 900, Content = host };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        try
        {
            for (var visit = 0; visit < 3; visit++)
            {
                host.Content = new PageViewModel();
                Dispatcher.UIThread.RunJobs();
                host.Content = page;
                page.RefreshOnReturn();
                Dispatcher.UIThread.RunJobs();
            }

            var grids = window.GetVisualDescendants().OfType<TreeDataGrid>().ToList();
            Assert.Contains(grids, g => g.Rows is { Count: > 0 });
        }
        finally
        {
            window.Close();
        }
    });

    // ------------------------------------------------------------------ lazy tabs

    private sealed class TabPage : ViewModelBase
    {
        public int Reads;
        public List<string> Shown = new();
        public bool Fail;

        public LazyTab<string> Tab(string name) =>
            new(Loading, name, () =>
            {
                if (Fail) throw new InvalidOperationException("no table");
                Reads++;
                return name + Reads;
            }, Shown.Add);
    }

    [AvaloniaFact]
    public async Task A_tab_is_read_the_first_time_it_opens_and_again_only_when_stale()
    {
        var page = new TabPage();
        var units = page.Tab("units");
        Assert.True(units.ShowsSkeleton);
        Assert.Equal(0, page.Reads);                                            // made, not read

        await units.EnsureLoadedAsync();
        await units.EnsureLoadedAsync();
        Assert.Equal(1, page.Reads);
        Assert.True(units.IsLoaded);
        Assert.False(units.ShowsSkeleton);
        Assert.False(units.IsReading);

        units.Invalidate();
        Assert.Equal(new[] { "units1" }, page.Shown);                          // stale content stays shown
        await units.EnsureLoadedAsync();
        Assert.Equal(new[] { "units1", "units2" }, page.Shown);
    }

    [AvaloniaFact]
    public async Task A_failed_tab_read_shows_in_the_pages_banner_and_Retry_reads_it()
    {
        var page = new TabPage { Fail = true };
        var tab = page.Tab("documents");
        await tab.EnsureLoadedAsync();
        Assert.False(tab.IsLoaded);
        Assert.True(page.Loading.HasError);

        page.Fail = false;
        await page.Loading.RetryCommand.ExecuteAsync(null);
        Assert.True(tab.IsLoaded);
        Assert.False(page.Loading.HasError);
    }

    [AvaloniaFact]
    public async Task Refreshing_the_tabs_reads_the_open_one_and_never_a_tab_not_yet_opened()
    {
        var page = new TabPage();
        var overview = page.Tab("overview");
        var units = page.Tab("units");
        var documents = page.Tab("documents");
        var tabs = new LazyTabs(overview, null, units, documents);

        await tabs.OpenAsync(0);
        await tabs.OpenAsync(1);                                                // nothing to read
        await tabs.OpenAsync(2);
        Assert.Equal(new[] { "overview1", "units2" }, page.Shown);

        await tabs.RefreshAsync();                                              // a kept page's return
        Assert.Equal(new[] { "overview1", "units2", "units3" }, page.Shown);
        Assert.False(documents.IsLoaded);

        await tabs.OpenAsync(0);                                                // stale: read again on open
        Assert.Equal("overview4", page.Shown[^1]);
    }

    // ------------------------------------------------------------------ the virtualising list

    [AvaloniaFact]
    public void The_virtual_list_builds_only_the_rows_in_view_of_the_pages_scroll_area()
    {
        var list = new VirtualItemsControl { ItemsSource = Enumerable.Range(1, 2000).Select(i => $"Row {i}").ToList() };
        var plain = new ItemsControl { ItemsSource = Enumerable.Range(1, 50).Select(i => $"Row {i}").ToList() };
        var window = new Window
        {
            Width = 600, Height = 300,
            Content = new ScrollViewer { Content = new StackPanel { Children = { list, plain } } }
        };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<VirtualizingStackPanel>(list.ItemsPanelRoot);
            var built = list.GetRealizedContainers().Count();
            Assert.InRange(built, 1, 200);
            Assert.IsType<StackPanel>(plain.ItemsPanelRoot);                    // a plain ItemsControl is unchanged
        }
        finally
        {
            window.Close();
        }
    }
}
