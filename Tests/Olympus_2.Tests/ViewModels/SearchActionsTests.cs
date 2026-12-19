using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The search box's Actions group (<see cref="SearchActions"/>): matching, access, and that every action opens its target.</summary>
public class SearchActionsTests
{
    private static User Account(string who) => who switch
    {
        "client" => new User { UserId = 91, Username = "client.actions", FirstName = "Clara", AccessLevel = AccessLevels.Client },
        "trainee" => new User { UserId = 92, Username = "trainee.actions", FirstName = "Tess", AccessLevel = AccessLevels.Trainee },
        "physicist" => new User { UserId = 93, Username = "phys.actions", FirstName = "Pat", AccessLevel = AccessLevels.Physicist },
        "admin" => new User { UserId = 94, Username = "admin.actions", FirstName = "Ada", AccessLevel = AccessLevels.Administrator },
        _ => throw new ArgumentOutOfRangeException(nameof(who))
    };

    private static readonly SearchActionKind[] Writing =
        [SearchActionKind.AddSite, SearchActionKind.NewTask, SearchActionKind.PlanVisit, SearchActionKind.StartSurvey, SearchActionKind.NewTest];

    private static List<string> Titles(IEnumerable<SearchHit> hits) => hits.Select(h => h.Title).ToList();

    [Fact]
    public void Every_page_but_the_sign_in_screens_and_the_shell_can_be_gone_to()
    {
        var expected = Enum.GetValues<ApplicationPageNames>()
            .Except([ApplicationPageNames.Login, ApplicationPageNames.Home, ApplicationPageNames.UnlockDatabase])
            .Order();
        Assert.Equal(expected, SearchActions.Pages.Select(p => p.Page).Order());
        Assert.Equal(SearchActions.Pages.Count, SearchActions.Pages.Select(p => p.Label).Distinct().Count());
    }

    [Theory]
    [InlineData("client")]
    [InlineData("trainee")]
    public void An_account_that_cannot_edit_gets_no_action_that_writes(string who)
    {
        var user = Account(who);
        Assert.DoesNotContain(SearchActions.General(user), e => Writing.Contains(e.Hit.Action!.Kind));
        var site = new SearchHit(SearchHit.Site, "Mercy", "", 1, 1);
        var unit = new SearchHit(SearchHit.Unit, "GE Revolution · CT", "", 2, 1, 2);
        Assert.Empty(SearchActions.For(site, user));
        Assert.Empty(SearchActions.For(unit, user));
        Assert.Contains("Sign out", Titles(SearchActions.General(user).Select(e => e.Hit)));
    }

    [Fact]
    public void A_client_is_offered_only_the_client_pages_and_Settings()
    {
        var pages = SearchActions.General(Account("client")).Select(e => e.Hit.Action!)
            .Where(a => a.Kind == SearchActionKind.GoToPage).Select(a => a.Page!.Value).Order();
        Assert.Equal(new[] { ApplicationPageNames.Settings, ApplicationPageNames.ClientReportViewer, ApplicationPageNames.SimMed,
            ApplicationPageNames.ClientDashboard, ApplicationPageNames.Messages }.Order(), pages);
    }

    [Fact]
    public void Admin_pages_are_for_administrators_only()
    {
        bool Offers(string who, ApplicationPageNames page) =>
            SearchActions.General(Account(who)).Any(e => e.Hit.Action!.Page == page);
        Assert.True(Offers("admin", ApplicationPageNames.TestSuites));
        Assert.True(Offers("admin", ApplicationPageNames.Admin));
        Assert.False(Offers("physicist", ApplicationPageNames.TestSuites));
        Assert.False(Offers("physicist", ApplicationPageNames.Admin));
        Assert.True(Offers("physicist", ApplicationPageNames.Dosimetry));
    }

    [Fact]
    public void Matching_needs_every_word_and_nobody_signed_in_finds_nothing()
    {
        var physicist = Account("physicist");
        Assert.Equal(["Go to Dosimetry"], Titles(SearchActions.Find(null, "dosim", physicist)));
        Assert.Equal(["Go to Dosimetry"], Titles(SearchActions.Find(null, "go DOSIMETRY", physicist)));
        Assert.Contains("Add Site", Titles(SearchActions.Find(null, "add site", physicist)));
        Assert.Contains("New task", Titles(SearchActions.Find(null, "new task", physicist)));
        Assert.Empty(SearchActions.Find(null, "dosimetry xyzzy", physicist));
        Assert.Empty(SearchActions.Find(null, "dosimetry", null));
        Assert.Empty(SearchActions.Find(null, "  ", physicist));
        var found = SearchActions.Find(null, "go", physicist);
        Assert.Equal(SearchActions.GroupCaption, found[0].GroupHeader);
        Assert.All(found.Skip(1), h => Assert.Null(h.GroupHeader));
        Assert.True(found.Count <= SearchActions.DefaultLimit);
    }

    [AvaloniaFact]
    public void Site_and_unit_actions_follow_the_matching_site_or_unit()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Palette Hospital", "SN-PAL-7");
        GlobalConfig.currentUser = Account("physicist");
        try
        {
            var index = GlobalSearch.BuildIndex();
            var user = GlobalConfig.currentUser;
            var site = Titles(SearchActions.Find(index, "plan visit palette", user));
            Assert.Contains("Plan Visit at Palette Hospital", site);

            var unit = SearchActions.Find(index, "SN-PAL-7", user);
            Assert.Contains(unit, h => h.Action!.Kind == SearchActionKind.NewTest && h.Title.StartsWith("New Test for "));
            Assert.Contains(unit, h => h.Action!.Kind == SearchActionKind.OpenUnit);

            // The action's words alone do not offer a unit's actions.
            Assert.DoesNotContain(SearchActions.Find(index, "new test", user), h => h.Action!.Kind == SearchActionKind.NewTest);

            // A client gets no site or unit action even for its own match.
            GlobalConfig.currentUser = Account("client");
            Assert.DoesNotContain(SearchActions.Find(index, "palette", GlobalConfig.currentUser), h => h.Action!.SiteId is not null);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaTheory]
    [InlineData("client")]
    [InlineData("trainee")]
    [InlineData("physicist")]
    [InlineData("admin")]
    public void Every_Go_to_action_offered_opens_its_page(string who)
    {
        GlobalConfig.currentUser = Account(who);
        try
        {
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            var offered = SearchActions.General(GlobalConfig.currentUser).Select(e => e.Hit.Action!)
                .Where(a => a.Kind == SearchActionKind.GoToPage).ToList();
            Assert.NotEmpty(offered);
            foreach (var action in offered)
            {
                home.RunSearchAction(action);
                Assert.Equal(action.Page, home.CurrentPageName);
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_search_box_lists_entities_then_actions_and_opens_an_action()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Dosimetry Clinic", "SN-D1");
        GlobalConfig.currentUser = Account("physicist");
        try
        {
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            home.SearchText = "dosimetry";
            Assert.Equal(SearchHit.Site, home.SearchResults[0].Kind);
            var firstAction = home.SearchResults.First(h => h.Kind == SearchHit.ActionKind);
            Assert.Equal(SearchActions.GroupCaption, firstAction.GroupHeader);
            Assert.All(home.SearchResults.SkipWhile(h => h.Kind != SearchHit.ActionKind), h => Assert.True(h.Kind is SearchHit.ActionKind or SearchHit.CommandKind));

            home.OpenSearchHit(home.SearchResults.First(h => h.Title == "Go to Dosimetry"));
            Assert.Equal(ApplicationPageNames.Dosimetry, home.CurrentPageName);
            Assert.False(home.IsSearchOpen);

            var signedOut = 0;
            home.SignOut = () => signedOut++;
            home.SearchText = "sign out";
            home.OpenSearchHit(null);
            Assert.Equal(1, signedOut);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void New_Test_opens_the_units_testing_screen_in_the_site_workspace()
    {
        using var db = TestDatabase.Create(includeSuites: true);   // a new test needs a suite for the unit
        var (site, unit) = db.AddSiteAndUnit("New Test Clinic", "SN-NT1");
        var unitId = unit.id;
        GlobalConfig.currentUser = Account("physicist");
        try
        {
            var home = new HomeViewModel(new PageFactory(name => name == ApplicationPageNames.SiteWorkspace
                ? new SiteWorkspaceViewModel()
                : new PageViewModel { PageName = name }));
            home.RunSearchAction(new SearchAction(SearchActionKind.NewTest, SiteId: site.SiteID, UnitId: unitId));
            Dispatcher.UIThread.RunJobs();

            // EQM-04: New Test runs in the hub's testing screen, on the unit's record.
            var page = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
            Assert.True(page.IsUnitRecord);
            Assert.True(page.UnitTabs.Testing.HasUnit);
            Assert.True(Assert.IsType<TestSessionEditorViewModel>(page.HostedEditor).IsNew);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
