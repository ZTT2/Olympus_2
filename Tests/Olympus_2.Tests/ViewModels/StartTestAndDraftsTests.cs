using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Start test opens the testing dialog straight away (over the unit's Test Results tab), an existing test session opens the
/// same way, and the Dashboard's My open drafts lists the signed-in account's Draft test sessions with Resume.
/// </summary>
public class StartTestAndDraftsTests
{
    /// <summary>Saves a test session of <paramref name="unit"/> started by <paramref name="physicist"/>: one Pass and one Incomplete result.</summary>
    private static TestSession SaveSession(Units unit, string physicist, DateTime date, string status = TestSession.Draft)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = unit.Modality ?? "X-Ray", TestDate = date, TestType = TestSession.TestTypes[0],
            Physicist = physicist, Status = status,
            Results =
            {
                new TestResult { TestId = "a", TestName = "A", Status = TestStatus.Pass, SortOrder = 1 },
                new TestResult { TestId = "b", TestName = "B", Status = TestStatus.Incomplete, SortOrder = 2 }
            }
        };
        TestManager.SaveSession(session);
        return session;
    }

    /// <summary>A shell whose Equipment Manager reports each testing dialog it shows.</summary>
    private static (HomeViewModel Home, List<TestSessionEditorViewModel> Shown, Func<EquipmentManagerViewModel?> Page) Shell()
    {
        var shown = new List<TestSessionEditorViewModel>();
        EquipmentManagerViewModel? page = null;
        var home = new HomeViewModel(new PageFactory(name =>
        {
            if (name != ApplicationPageNames.EquipmentManager) return new PageViewModel { PageName = name };
            page = new EquipmentManagerViewModel();
            page.Testing.EditorShown += shown.Add;
            return page;
        }));
        return (home, shown, () => page);
    }

    [Fact]
    public void Open_drafts_are_the_accounts_draft_test_sessions_newest_first_with_their_progress()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var me = GlobalConfig.currentUser!.DisplayName;
        var (site, unit) = db.AddSiteAndUnit();
        var older = SaveSession(unit, me, new DateTime(2026, 3, 1));
        var newer = SaveSession(unit, " " + me.ToUpperInvariant() + " ", new DateTime(2026, 4, 1));   // case and spaces do not matter
        SaveSession(unit, me, new DateTime(2026, 5, 1), TestSession.Complete);                          // not a draft
        SaveSession(unit, "Someone Else", new DateTime(2026, 6, 1));                                     // another account's draft

        var drafts = OpenDrafts.For(GlobalConfig.currentUser);

        Assert.Equal(new[] { newer.Id!.Value, older.Id!.Value }, drafts.Select(d => d.SessionId));
        var first = drafts[0];
        Assert.Equal(unit.id, first.UnitId);
        Assert.Equal(site.SiteID, first.SiteId);
        Assert.Equal(Units.MakeModelLabel(unit), first.UnitLabel);
        Assert.Equal(site.Name, first.SiteName);
        Assert.Equal(new DateTime(2026, 4, 1), first.TestDate);
        Assert.Equal("1 / 2 done", first.ProgressText);
        Assert.Contains("1 / 2 done", first.Detail);
        Assert.Empty(OpenDrafts.For(null));
    }

    [AvaloniaFact]
    public void The_dashboard_lists_my_open_drafts_and_resume_asks_for_the_draft_in_the_testing_dialog()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var (site, unit) = db.AddSiteAndUnit();
        var dashboard = new DashboardViewModel();
        Assert.False(dashboard.HasMyOpenDrafts);   // no drafts: the card is hidden

        var draft = SaveSession(unit, GlobalConfig.currentUser!.DisplayName, DateTime.Today);
        dashboard.RefreshCommand.Execute(null);
        Assert.True(dashboard.HasMyOpenDrafts);
        Assert.Equal("1 draft", dashboard.MyOpenDraftsText);
        var row = Assert.Single(dashboard.MyOpenDrafts);

        var opened = new List<DashboardDestination>();
        dashboard.OpenRequested += opened.Add;
        dashboard.ResumeDraftCommand.Execute(row);
        Assert.Equal(DashboardDestination.ExistingTest(site.SiteID, unit.id, draft.Id!.Value), Assert.Single(opened));
        Assert.Equal(new DashboardDestination(ApplicationPageNames.EquipmentManager, site.SiteID, unit.id,
            DashboardDestination.TestResultsTab, draft.Id), opened[0]);
    }

    [AvaloniaFact]
    public void A_client_account_never_sees_my_open_drafts()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit();
        var client = AddAccount("client1", AccessLevels.Client);
        SaveSession(unit, client.DisplayName, DateTime.Today);   // a draft that names the client's account

        GlobalConfig.currentUser = client;
        var dashboard = new DashboardViewModel();
        Assert.False(dashboard.HasMyOpenDrafts);
    }

    [AvaloniaFact]
    public void Start_test_opens_the_testing_dialog_on_a_new_test_over_the_units_test_results_tab()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var (home, shown, page) = Shell();

            home.StartNewTest(site.SiteID!.Value, unit.id!.Value);

            Assert.Equal(ApplicationPageNames.EquipmentManager, home.CurrentPageName);
            Assert.Equal(DashboardDestination.TestResultsTab, page()!.SelectedUnitTabIndex);
            var editor = Assert.Single(shown);
            Assert.True(editor.IsNew);
            Assert.Equal(unit.id, editor.Unit.id);
        }
    }

    [AvaloniaFact]
    public void Start_test_from_a_dashboard_row_or_the_site_workspace_asks_for_a_new_test()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var workspace = new SiteWorkspaceViewModel();
            DashboardDestination? asked = null;
            workspace.OpenElsewhere = d => asked = d;
            workspace.Show(site.SiteID!.Value, unit.id);
            workspace.PrimaryAction!.Command.Execute(null);   // Start Test

            Assert.Equal(DashboardDestination.NewTest(site.SiteID, unit.id), asked);
            Assert.True(asked!.StartsNewTest);

            // The shell carries the request out: the dialog opens on a new test of the unit.
            var (home, shown, _) = Shell();
            home.OpenDashboardDestination(asked);
            Assert.True(Assert.Single(shown).IsNew);
        }
    }

    [AvaloniaFact]
    public void An_existing_test_session_opens_in_the_testing_dialog()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var draft = SaveSession(unit, GlobalConfig.currentUser!.DisplayName, DateTime.Today);
            var (home, shown, page) = Shell();

            home.OpenTestSession(site.SiteID!.Value, unit.id!.Value, draft.Id!.Value);

            var editor = Assert.Single(shown);
            Assert.False(editor.IsNew);
            Assert.Equal(draft.Id, page()!.Testing.SelectedSession?.Id);
        }
    }
}
