using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Remembered list filters and saved views: each list page's filters go through <c>list-views.json</c> and come back on a new
/// copy of the page, names a page does not know are ignored, and the shell restores them per account.
/// </summary>
public class ListViewPageTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "list-view-pages-" + Guid.NewGuid().ToString("N"));

    public ListViewPageTests() => ListViewMemory.Store = new ListViewStore(() => Path.Combine(_folder, ListViewStore.FileName));

    public void Dispose()
    {
        ListViewMemory.Store = null;
        GlobalConfig.currentUser = null;
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    /// Sets filters on one copy of the page, keeps them (as leaving it does), and checks a new copy gets them back; then that
    /// unknown names and values leave a new copy as it opens.
    /// </summary>
    private static void RoundTrip<T>(Func<T> make, Action<T> setFilters, ListViewState unknown) where T : IListViewPage
    {
        var first = make();
        var opened = first.CaptureListView();
        setFilters(first);
        var state = first.CaptureListView();
        Assert.NotEqual(opened, state);
        ListViewMemory.Remember(first);

        var second = make();
        ListViewMemory.Restore(second);
        Assert.Equal(state, second.CaptureListView());

        var third = make();
        third.ApplyListView(unknown.With("NameFromAnotherVersion", "1"));
        Assert.Equal(opened, third.CaptureListView());
    }

    [AvaloniaFact]
    public void Equipment_Manager_keeps_its_unit_register_filter_bar()
    {
        // The Equipment Manager opens on its unit register (UI/UX unification EQM-02): its saved view is the register's filter bar.
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        db.AddSiteAndUnit();
        RoundTrip(() => new EquipmentManagerViewModel(), page =>
        {
            var filters = page.Register!.Filters;
            filters.SearchText = "CT";
            filters.Chip(EquipmentRegisterViewModel.OverdueKey)!.IsActive = true;
            filters.ViewMode = EquipmentRegisterViewModel.BySiteMode;
            filters.Sort = EquipmentRegisterViewModel.SortUnit;
        }, new ListViewState().With("Overdue", "maybe").With("View", "Atlantis").With("Sort", "Colour"));
    }

    [AvaloniaFact]
    public void Client_Report_Viewer_keeps_its_site_and_unit_filters_and_show_retired()
    {
        // The Client Report Viewer has no unit register: it keeps the site filter and state, the unit filter and Show retired units.
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        db.AddSiteAndUnit();
        RoundTrip(() => new ClientReportViewerViewModel(), page =>
        {
            page.SiteFilterString = "Clinic";
            page.UnitFilterString = "CT";
            page.ShowRetired = true;
        }, new ListViewState().With("SiteState", "Atlantis").With("ShowRetired", "maybe"));
    }

    [AvaloniaFact]
    public void Follow_ups_keep_the_folder_filter_view_and_show_resolved()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        RoundTrip(() => new FollowUpsViewModel(), page =>
        {
            page.Filters.Chip(FollowUpsViewModel.EscalatedChip)!.IsActive = true;
            page.FilterText = "CT";
            page.Filters.ViewMode = FollowUpsViewModel.TimelineMode;
            page.ShowResolved = false;
        }, new ListViewState().With("Folder", "site:999").With("View", "Gallery"));
    }

    [AvaloniaFact]
    public void Test_Equipment_keeps_its_filter_and_show_retired()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        RoundTrip(() => new TestEquipmentViewModel(), page =>
        {
            page.Filters.SearchText = "dosimeter";
            page.Filters.Chip(TestEquipmentViewModel.RetiredKey)!.IsActive = true;
            page.Filters.ViewMode = TestEquipmentViewModel.KitsMode;
        }, new ListViewState().With("Retired", "sometimes"));
    }

    [AvaloniaFact]
    public void Dosimetry_keeps_its_scope_and_filter_bar()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        db.AddSiteAndUnit();
        RoundTrip(() => new DosimetryViewModel(), page =>
        {
            page.Filters.Chip(DosimetryViewModel.ChipExamType)!.Choose(DoseReport.Ct);
            page.Filters.Chip(DosimetryViewModel.ChipAbove)!.IsActive = true;
            page.Filters.SearchText = "MRN";
            page.IsTimeline = true;
        }, new ListViewState().With("Site", 999).With("Tile", "no-such-tile").With("View", "Pie"));
    }

    [AvaloniaFact]
    public void Site_Workspace_keeps_its_tree_filters()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        db.AddSiteAndUnit();
        RoundTrip(() => new SiteWorkspaceViewModel(), page =>
        {
            page.FilterText = "Room";
            page.ModalityFilter = page.ModalityOptions.Last();
            page.StatusFilter = SiteWorkspaceViewModel.StatusOverdue;
            page.ShowRetired = true;
        }, new ListViewState().With("Modality", "Sonar").With("Status", "Haunted"));
    }

    [AvaloniaFact]
    public void Dashboard_keeps_its_scope()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        CalendarTaskRepository.EnsureTables();
        RoundTrip(() => new DashboardViewModel(), page => page.SelectedScope = page.Scopes.First(s => !s.IsAll),
            new ListViewState().With("Worklist", "Asteroids").With("Board", 999));
    }

    [AvaloniaFact]
    public void Boards_keep_the_assignee_and_filter()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        CalendarTaskRepository.EnsureTables();
        RoundTrip(() => new BoardsViewModel(), page =>
        {
            page.FilterText = "Call";
            page.SelectedAssignee = page.Assignees.Last();
        }, new ListViewState().With("Assignee", 999));
    }

    [AvaloniaFact]
    public void Resources_keep_the_view_scope_search_and_site_filter()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        RoundTrip(() => new ResourceViewModel(), page =>
        {
            page.IsLibraryView = false;
            page.Library.Scope = LibraryScope.Documents;
            page.Library.SearchText = "manual";
        }, new ListViewState().With("Scope", "Everything").With("Site", "elsewhere").With("Tab", "No such tab"));
    }

    // ------------------------------------------------------------------ the shell

    private static HomeViewModel Shell() => new(new PageFactory(name => name switch
    {
        ApplicationPageNames.FollowUps => new FollowUpsViewModel(),
        _ => new PageViewModel { PageName = name }
    }));

    [AvaloniaFact]
    public void The_shell_restores_the_last_filters_of_the_account_that_left_the_page()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var admin = GlobalConfig.currentUser!;
        var other = TestUsers.AddAccount("second", AccessLevels.Administrator);

        var home = Shell();
        home.GoToFollowUpsCommand.Execute(null);
        ((FollowUpsViewModel)home.CurrentView).FilterText = "CT";
        home.GoToDashboardCommand.Execute(null);
        home.GoToFollowUpsCommand.Execute(null);
        Assert.Equal("CT", ((FollowUpsViewModel)home.CurrentView).FilterText);

        // A page left after the account changed is kept for the account that opened it, not the next one.
        ((FollowUpsViewModel)home.CurrentView).FilterText = "MR";
        GlobalConfig.currentUser = other;
        home.ShowStartPage();
        home.GoToFollowUpsCommand.Execute(null);
        Assert.Equal(string.Empty, ((FollowUpsViewModel)home.CurrentView).FilterText);

        GlobalConfig.currentUser = admin;
        home.ShowStartPage();
        home.GoToFollowUpsCommand.Execute(null);
        Assert.Equal("MR", ((FollowUpsViewModel)home.CurrentView).FilterText);
    }

    [AvaloniaFact]
    public void Saved_views_are_saved_put_back_and_deleted_from_the_header_menu()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var home = Shell();
        Assert.False(home.ListViews.IsAvailable);   // the placeholder Dashboard keeps no filters

        home.GoToFollowUpsCommand.Execute(null);
        var page = (FollowUpsViewModel)home.CurrentView;
        Assert.True(home.ListViews.IsAvailable);
        Assert.False(home.ListViews.HasViews);
        Assert.False(home.ListViews.SaveViewCommand.CanExecute(null));

        page.Filters.Chip(FollowUpsViewModel.EscalatedChip)!.IsActive = true;
        page.FilterText = "CT";
        home.ListViews.NewName = "Escalated CT";
        home.ListViews.SaveViewCommand.Execute(null);
        Assert.Equal("Escalated CT", Assert.Single(home.ListViews.Views).Name);
        Assert.Equal(string.Empty, home.ListViews.NewName);

        page.Filters.ClearAll();
        page.FilterText = string.Empty;
        home.ListViews.Views[0].Apply.Execute("Escalated CT");
        Assert.True(page.Filters.IsOn(FollowUpsViewModel.EscalatedChip));
        Assert.Equal("CT", page.FilterText);

        home.ListViews.Views[0].Delete.Execute("Escalated CT");
        Assert.False(home.ListViews.HasViews);
    }
}
