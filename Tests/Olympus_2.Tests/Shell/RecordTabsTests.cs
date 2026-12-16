using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Shell;

/// <summary>Record tabs (Q32): per account, checked at sign-in, and never a way past the question about unsaved work.</summary>
public sealed class RecordTabsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-tabs-" + Guid.NewGuid().ToString("N"));
    private readonly RecordTabsStore _store;
    private User? _user = new() { UserId = 7, AccessLevel = AccessLevels.Physicist };
    private DateTime _now = new(2026, 12, 15, 9, 0, 0);

    public RecordTabsTests() => _store = new RecordTabsStore(() => Path.Combine(_folder, RecordTabsStore.FileName));

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static ShellPlace Site(int id) => new() { Kind = SearchHit.Site, Id = id, SiteId = id, Title = $"Site {id}" };

    /// <summary>A strip whose Open shows the place at once, as a page without unsaved work does.</summary>
    private RecordTabsViewModel Strip(Func<IReadOnlyList<ShellPlace>, User?, List<ShellPlace>>? stillThere = null)
    {
        var tabs = new RecordTabsViewModel(_store, () => _user, () => _now = _now.AddMinutes(1), stillThere ?? ((places, _) => places.ToList()));
        tabs.Open = (place, opened) =>
        {
            opened?.Invoke();
            tabs.Follow(place);
        };
        return tabs;
    }

    private static string[] Titles(RecordTabsViewModel tabs) => tabs.Tabs.Select(t => t.Title).ToArray();

    [Fact]
    public void Without_a_kept_tab_nothing_changes_and_the_keys_stay_free()
    {
        var tabs = Strip();
        tabs.Follow(Site(1));
        tabs.Follow(Site(2));
        Assert.False(tabs.HasTabs);
        Assert.False(tabs.Step(1));
        Assert.False(tabs.CloseActive());
        Assert.False(File.Exists(Path.Combine(_folder, RecordTabsStore.FileName)));
    }

    [Fact]
    public void Keep_step_and_close()
    {
        var tabs = Strip();
        foreach (var id in new[] { 1, 2, 3 })
        {
            tabs.Follow(Site(id));
            Assert.True(tabs.CanKeep);
            tabs.KeepCommand.Execute(null);
            Assert.False(tabs.CanKeep);
        }
        Assert.Equal("Site 3", tabs.Active!.Title);
        tabs.Step(1);
        Assert.Equal("Site 1", tabs.Active!.Title);   // round the end
        tabs.Step(-1);
        Assert.Equal("Site 3", tabs.Active!.Title);

        tabs.CloseActive();
        Assert.Equal("Site 2", tabs.Active!.Title);   // the one beside it opens
        tabs.CloseCommand.Execute(tabs.Tabs[0]);      // not on screen: only the tab goes
        Assert.Equal("Site 2", tabs.Active!.Title);
        tabs.CloseActive();
        Assert.False(tabs.HasTabs);

        tabs.Follow(null);                             // the Dashboard
        Assert.False(tabs.CanKeep);
    }

    [Fact]
    public void From_another_page_the_tab_used_last_opens()
    {
        var tabs = Strip();
        foreach (var id in new[] { 1, 2, 3 })
        {
            tabs.Follow(Site(id));
            tabs.KeepCommand.Execute(null);
        }
        tabs.Follow(Site(2));
        tabs.Follow(null);
        Assert.Null(tabs.Active);
        Assert.True(tabs.Step(1));
        Assert.Equal("Site 2", tabs.Active!.Title);
    }

    [Fact]
    public void A_tab_whose_page_asks_stays_until_the_answer()
    {
        var tabs = Strip();
        foreach (var id in new[] { 1, 2 })
        {
            tabs.Follow(Site(id));
            tabs.KeepCommand.Execute(null);
        }
        Action? answer = null;
        tabs.Open = (_, opened) => answer = opened;   // the question is on screen
        tabs.CloseActive();
        Assert.Equal(["Site 1", "Site 2"], Titles(tabs));
        Assert.Equal("Site 2", tabs.Active!.Title);
        answer!();
        Assert.Equal(["Site 1"], Titles(tabs));
    }

    [Fact]
    public void The_setting_gives_each_record_a_tab_and_a_closed_one_does_not_come_back_by_itself()
    {
        var tabs = Strip();
        tabs.OpensByItself = true;
        tabs.Follow(Site(1));
        Assert.Equal(["Site 1"], Titles(tabs));
        tabs.CloseActive();
        tabs.Follow(Site(1));   // still on screen
        Assert.False(tabs.HasTabs);
        tabs.Follow(Site(2));
        tabs.Follow(Site(1));
        Assert.Equal(["Site 2", "Site 1"], Titles(tabs));
        for (var id = 3; id <= 14; id++) tabs.Follow(Site(id));
        Assert.Equal(RecordTabsState.Limit, tabs.Tabs.Count);
        Assert.DoesNotContain("Site 2", Titles(tabs));   // used longest ago
        Assert.Contains("Site 14", Titles(tabs));
    }

    [Fact]
    public void Tabs_come_back_for_the_same_account_only()
    {
        var first = Strip();
        first.Follow(Site(1));
        first.KeepCommand.Execute(null);
        first.Forget();
        Assert.False(first.HasTabs);

        _user = new User { UserId = 8, AccessLevel = AccessLevels.Physicist };
        first.Follow(null);
        Assert.False(first.HasTabs);
        _user = null;
        first.Follow(null);
        Assert.False(first.HasTabs);
        _user = new User { UserId = 7, AccessLevel = AccessLevels.Physicist };
        first.Follow(null);
        Assert.Equal(["Site 1"], Titles(first));

        // The account is a client now: nothing shows.
        _user = new User { UserId = 7, AccessLevel = AccessLevels.Client };
        var later = Strip();
        later.Follow(Site(1));
        Assert.False(later.HasTabs);
        Assert.False(later.CanKeep);
    }

    [Fact]
    public void Records_that_cannot_be_checked_show_no_names_and_the_file_stays()
    {
        var tabs = Strip();
        tabs.Follow(Site(1));
        tabs.KeepCommand.Execute(null);
        var again = Strip((_, _) => throw new Microsoft.Data.Sqlite.SqliteException("busy", 5));
        again.Follow(Site(1));
        Assert.False(again.HasTabs);
        Assert.Equal(["Site 1"], Titles(AfterFollow(Strip())));
    }

    private static RecordTabsViewModel AfterFollow(RecordTabsViewModel tabs)
    {
        tabs.Follow(null);
        return tabs;
    }

    [Fact]
    public void Gone_records_and_sites_of_others_drop_out_and_names_are_new()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var (site, unit) = db.AddSiteAndUnit("Mercy Hospital", "SN-T1");
        var siteId = site.SiteID!.Value;
        var session = new TestSession { UnitId = unit.id!.Value, UnitType = unit.Modality ?? "X-Ray", TestDate = new DateTime(2026, 12, 1), Physicist = "Dana Reyes", Status = TestSession.Draft };
        TestManager.SaveSession(session);
        ShellPlace[] places =
        [
            new() { Kind = SearchHit.Site, Id = siteId, SiteId = siteId, Title = "An old name" },
            new() { Kind = SearchHit.Unit, Id = unit.id.Value, SiteId = 999, UnitId = unit.id, Title = "x" },   // moved to another site since
            new() { Kind = SearchHit.Test, Id = session.Id!.Value, SiteId = siteId, UnitId = unit.id, Title = "x" },
            new() { Kind = SearchHit.Site, Id = 4711, SiteId = 4711, Title = "Gone" },
            new() { Kind = "Something", Id = 1, SiteId = 1, Title = "From a later version" }
        ];

        var there = RecordTabCheck.StillThere(places, GlobalConfig.currentUser);

        Assert.Equal([SearchHit.Site, SearchHit.Unit, SearchHit.Test], there.Select(p => p.Kind));
        Assert.Equal("Mercy Hospital", there[0].Title);
        Assert.Equal(siteId, there[1].SiteId);
        Assert.Contains("2026-12-01", there[2].Title);
        Assert.Empty(RecordTabCheck.StillThere(places, new User { UserId = 99, AccessLevel = AccessLevels.Client }));
        Assert.Empty(RecordTabCheck.StillThere(places, null));
    }

    [AvaloniaFact]
    public void In_the_shell_a_tab_switch_asks_about_an_unsaved_test_first()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        SignInAsAdmin(db);
        var (mercy, unit) = db.AddSiteAndUnit("Mercy Hospital", "SN-T1");
        var (north, _) = db.AddSiteAndUnit("North Clinic", "SN-T2");
        var home = new HomeViewModel(new PageFactory(name => name == ApplicationPageNames.SiteWorkspace ? new SiteWorkspaceViewModel() : new PageViewModel { PageName = name }));
        home.OpenSiteWorkspace(north.SiteID!.Value, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(home.RecordTabs.HasTabs);
        home.RecordTabs.KeepCommand.Execute(null);
        home.OpenSiteWorkspace(mercy.SiteID!.Value, unit.id);
        Dispatcher.UIThread.RunJobs();
        home.RecordTabs.KeepCommand.Execute(null);
        Assert.Equal(2, home.RecordTabs.Tabs.Count);

        var page = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
        page.StartTestCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var editor = Assert.IsType<TestSessionEditorViewModel>(page.HostedEditor);
        editor.SessionNotes = "typed, not saved";
        Assert.True(editor.HasUnsavedChanges);

        home.RecordTabs.SelectCommand.Execute(home.RecordTabs.Tabs[0]);
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsConfirmingClose);
        Assert.Same(editor, page.HostedEditor);
        Assert.Equal(unit.id, page.ShownRecord!.Value.UnitId);

        editor.KeepEditing();
        Assert.Same(editor, page.HostedEditor);
        home.RecordTabs.SelectCommand.Execute(home.RecordTabs.Tabs[0]);
        editor.DiscardAndClose();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(page.HostedEditor);
        Assert.Equal((north.SiteID.Value, null), page.ShownRecord);
        Assert.Equal("North Clinic", home.RecordTabs.Active!.Title);

        home.BeforeSignOut();
        Assert.False(home.RecordTabs.HasTabs);
    }
}
