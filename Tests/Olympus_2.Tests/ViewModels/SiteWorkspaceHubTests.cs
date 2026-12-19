using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Site Workspace as the hub (SWS items): the hand-off and its return chip, the tabs, the Visits tab, the rail, P4.</summary>
public class SiteWorkspaceHubTests
{
    private static void SignIn() => GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

    /// <summary>A site with a unit whose test failed (one open follow-up) and an untested unit; a second, empty site.</summary>
    private static (int Site, Units Failing, Units Never) Seed()
    {
        var site = TestingTestData.AddSite("Cedar Ridge");
        var failing = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-FAIL", null);
        var never = TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-NEVER", null);
        TestingTestData.AddSite("Summit Imaging");

        var session = TestingTestData.CompleteSession(failing, DateTime.Today.AddMonths(-13));
        session.Results[0].Status = TestStatus.Fail;
        TestManager.SaveSession(session);
        TestIssues.OpenForFailures(session, DateTime.UtcNow);
        return (site, EquipmentManager.GetUnit(failing.id!.Value)!, never);
    }

    [AvaloniaFact]
    public void A_hand_off_lands_on_its_tab_and_row_and_the_return_chip_goes_back()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var (site, failing, _) = Seed();
        var issue = TestIssues.Get(failing.id, includeResolved: true).Single();
        SignIn();
        try
        {
            var home = new HomeViewModel(new Factories.PageFactory(name => name == ApplicationPageNames.SiteWorkspace
                ? new SiteWorkspaceViewModel()
                : new PageViewModel { PageName = name }));
            home.GoToFollowUpsCommand.Execute(null);
            Assert.Equal(ApplicationPageNames.FollowUps, home.CurrentPageName);

            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.FollowUp(site, failing.id, issue.Id) with { ReturnLabel = "Follow-ups · 1 open" });

            var page = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
            Assert.Equal((site, failing.id), page.SelectedNode?.Key);
            Assert.Equal(WorkspaceTabKind.FollowUps, page.SelectedTab?.Kind);
            Assert.Equal(SiteWorkspaceRequest.IssueKey(issue.Id), page.SelectedRow?.Key);
            Assert.True(page.HasDetail);
            Assert.Equal("Back to Follow-ups · 1 open", page.ReturnText);

            // Moving inside the hub keeps the chip; the chip brings the Follow-ups page back and goes away.
            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(site, WorkspaceTabKind.Units));
            Assert.Equal(WorkspaceTabKind.Units, page.SelectedTab?.Kind);
            Assert.True(page.HasReturn);
            page.GoBackCommand.Execute(null);
            Assert.Equal(ApplicationPageNames.FollowUps, home.CurrentPageName);
            Assert.False(page.HasReturn);

            // Without a label the chip names the page's title; the sidebar opens the hub without a chip.
            SiteWorkspaceNavigator.Open(site);
            Assert.Equal("Back to Follow-ups", Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView).ReturnText);
            home.GoToSettingsCommand.Execute(null);
            home.GoToSiteWorkspaceCommand.Execute(null);
            Assert.False(Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView).HasReturn);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_site_has_one_row_of_tabs_its_visits_and_one_documents_tab()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, _) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site);

            // A visit is a day with completed tests: one, with a failure; its pane lists the test and opens the unit.
            page.GoTo(WorkspaceTabKind.Visits);
            var visit = Assert.Single(page.Rows);
            Assert.Equal(DateTime.Today.AddMonths(-13).ToIsoDay(), visit.Title);
            Assert.Equal(StatusBadgeCell.Fail, visit.Cells[2].BadgeKind);
            page.SelectedRow = visit;
            Assert.StartsWith("Siemens Ysio · ", Assert.Single(page.Detail!.Sections).EntryList.Single().Text);
            Assert.Contains(page.Detail.Actions, a => a.Label == "Open Siemens Ysio");

            // Attached Reports is part of Documents on a site; a unit's attached reports are its Documents tab.
            page.GoTo(WorkspaceTabKind.Reports);
            Assert.Equal(WorkspaceTabKind.Documents, page.SelectedTab?.Kind);
            Assert.Equal("Unit", page.Columns[1].Header);
            page.Show(site, failing.id, WorkspaceTabKind.Documents);
            Assert.Equal(WorkspaceTabKind.Reports, page.SelectedTab?.Kind);
            Assert.Empty(SiteWorkspaceViewModel.Visits(new WorkspaceRecordData(new Sites(), failing, [], [], [], [], [], [], [], [], null, [], DateTime.Today)));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_tree_folds_to_a_rail_of_sites_with_their_state()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, _, _) = Seed();
        SignIn();
        using (var connection = Db.Open())   // the settings table as the app has it at start-up (made by the suite seeder)
        {
            Db.Execute(connection, AppSettings.TableSql);
            Db.Execute(connection, "ALTER TABLE AppSettings ADD COLUMN Uid TEXT");
        }

        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site);
            Assert.False(page.IsTreeCollapsed);

            page.ToggleSitesTreeCommand.Execute(null);
            Assert.True(page.IsTreeCollapsed);
            // Kept for the account: a new page opens folded.
            Assert.True(new SiteWorkspaceViewModel().IsTreeCollapsed);

            var cedar = page.RailSites.Single(r => r.SiteId == site);
            Assert.Equal("CR", cedar.Initials);
            Assert.True(cedar.IsBad);
            Assert.True(cedar.IsSelected);
            var summit = page.RailSites.Single(r => r.SiteId != site);
            Assert.False(summit.IsBad || summit.IsWarn);
            summit.Open.Execute(null);
            Assert.Equal((summit.SiteId, (int?)null), page.SelectedNode?.Key);
            Assert.Equal("Summit Imaging", page.RecordTitle);

            // The details pane never hides the tree: there is no "Sites and Units" back step any more.
            page.ToggleSitesTreeCommand.Execute(null);
            Assert.False(page.IsTreeCollapsed);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_site_without_units_shows_its_setup_card_first()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, _, _) = Seed();
        var empty = EquipmentManager.GetSites().Single(s => s.Name == "Summit Imaging").SiteID!.Value;
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(empty);
            var setup = page.OverviewLeft[0];
            Assert.Equal("Set up this site", setup.Title);
            Assert.Equal(new[] { "Add units", "Add a primary contact", "Add the registration certificate", "Set the primary physicist", "Plan the first visit" },
                setup.Items.Select(i => i.Title));
            Assert.All(setup.Items, i => Assert.Equal("To do", i.Badge?.Text));
            Assert.Equal("0 of 5 done", setup.Meta);

            // A site with units has no setup card.
            page.Show(site);
            Assert.DoesNotContain(page.OverviewLeft, c => c.Title == "Set up this site");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Theory]
    [InlineData("Cedar Ridge", "CR")]
    [InlineData("summit", "SU")]
    [InlineData("St. Mary's  Hospital", "SM")]
    [InlineData("", "?")]
    [InlineData(null, "?")]
    public void Rail_initials_take_the_first_letters_of_the_first_two_words(string? name, string initials) =>
        Assert.Equal(initials, WorkspaceRailSite.InitialsOf(name));

    [Fact]
    public void A_record_read_reuses_one_read_of_the_sites_and_units()
    {
        using var db = TestDatabase.Create();
        var (site, failing, _) = Seed();

        var data = SitesAndUnits.Read();
        Assert.Equal("Cedar Ridge", data.Site(site)?.Name);
        Assert.Equal(2, data.UnitsOf(site).Count);
        Assert.Equal("Cedar Ridge", data.SiteName(site));
        Assert.Null(data.Site(-1));

        var shared = SiteWorkspaceData.ReadRecord(site, failing.id, DateTime.Today, data)!;
        var own = SiteWorkspaceData.ReadRecord(site, failing.id, DateTime.Today)!;
        Assert.Equal(own.Unit?.id, shared.Unit?.id);
        Assert.Equal(own.Units.Count, shared.Units.Count);
        Assert.Equal(own.Sessions.Count, shared.Sessions.Count);
        Assert.Null(SiteWorkspaceData.ReadRecord(-1, null, DateTime.Today, data));
        Assert.Same(SiteWorkspaceData.ReadTree(DateTime.Today).Data!.GetType(), typeof(SitesAndUnits));
    }

    [Fact]
    public void A_hand_off_request_uses_the_hubs_row_keys()
    {
        Assert.Equal(new SiteWorkspaceRequest(3, 7, WorkspaceTabKind.FollowUps, "f12") { OpensSheet = true }, SiteWorkspaceRequest.FollowUp(3, 7, 12)); // FUP-04: a follow-up hand-off opens its sheet
        Assert.Equal("u7", SiteWorkspaceRequest.UnitRow(3, 7).Row);
        Assert.Equal("doc5", SiteWorkspaceRequest.Document(3, 5).Row);
        Assert.Equal(WorkspaceTabKind.DoseReports, SiteWorkspaceRequest.DoseReport(3, 1).Tab);
        Assert.Equal("sh2", SiteWorkspaceRequest.ShieldingDesign(3, 2).Row);
        Assert.Equal("s9", SiteWorkspaceRequest.Test(3, 7, 9).Row);
        Assert.Null(SiteWorkspaceRequest.Unit(3, 7).Tab);
    }

    [AvaloniaFact]
    public void A_dose_report_is_edited_in_the_workspace_and_shows_its_follow_up_plan()
    {
        // DOS-06: New Dose Report on the tab, Edit… in the details, the editor hosted in the record area with its own Back.
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, unit) = db.AddSiteAndUnit();
        var id = DoseReports.Save(new DoseReport
        {
            SiteId = site.SiteID!.Value, PatientMrn = "MRN-1", PatientName = "Jane Patient", ExamDate = new DateTime(2026, 3, 2),
            Physicist = "Pat", Method = "Tables", FollowUpPlan = "Call the patient in 6 months", UnitIds = { unit.id!.Value }
        });
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, null, WorkspaceTabKind.DoseReports, SiteWorkspaceRequest.DoseKey(id));
            Assert.Equal("New Dose Report…", page.ListAction?.Label);
            Assert.Contains(page.Detail!.Sections, s => s.Title == "Follow-up plan" && s.Lines.Contains("Call the patient in 6 months"));
            Assert.DoesNotContain(page.Detail.Actions, a => a.Label == "Open in Dosimetry");

            page.Detail.Actions.Single(a => a.Label == "Edit…").Command.Execute(null);
            var editor = Assert.IsType<DoseReportEditorViewModel>(page.HostedEditor);
            Assert.True(page.HostedHasOwnBack);
            Assert.StartsWith("Back to ", editor.BackText);
            editor.CancelCommand.Execute(null);
            Assert.Null(page.HostedEditor);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_sites_record_reads_its_units_reports_in_one_read()
    {
        // SWS-07: reports (and shielding) are read once for the whole site, not once per unit.
        using var db = TestDatabase.Create();
        var (site, failing, never) = Seed();
        var file = Path.Combine(TestEnvironment.Root, $"survey-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(file, "%PDF-1.4");
        UnitReportManager.AddReport(new UnitReport { UnitID = failing.id, Title = "Survey A" }, file);
        UnitReportManager.AddReport(new UnitReport { UnitID = never.id, Title = "Survey B" }, file);

        Assert.Equal(2, UnitReportManager.GetReportsForSite(site).Count);
        var record = SiteWorkspaceData.ReadRecord(site, null, DateTime.Today)!;
        Assert.Equal(new[] { "Survey A", "Survey B" }, record.Reports.Select(r => r.Report.Title).Order());
        Assert.Equal(never.id, record.Reports.Single(r => r.Report.Title == "Survey B").Unit.id);
        Assert.Single(SiteWorkspaceData.ReadRecord(site, never.id, DateTime.Today)!.Reports);
        Assert.Empty(ShieldingManager.GetDesignsForSite(site));
    }

    [AvaloniaFact]
    public void Shell_hides_duplicate_switcher_auto_expands_sections_and_skips_dashboard_return()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, _, _) = Seed();
        SignIn();
        try
        {
            var home = new HomeViewModel(new Factories.PageFactory(name => name == ApplicationPageNames.SiteWorkspace
                ? new SiteWorkspaceViewModel()
                : new PageViewModel { PageName = name }));
            Assert.False(home.IsPhysicsToolsExpanded);
            Assert.False(home.IsEducationExpanded);

            home.GoToDashboardCommand.Execute(null);
            Assert.True(home.ShowSidebarSiteSwitcher);

            SiteWorkspaceNavigator.Open(site);
            var page = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
            Assert.True(home.ShowSidebarSiteSwitcher);   // stays pinned so sidebar never shifts vertically
            Assert.False(page.HasReturn);

            home.GoToComplianceCommand.Execute(null);
            Assert.True(home.IsPracticeExpanded);

            home.GoToResourcesCommand.Execute(null);
            Assert.True(home.ShowSidebarSiteSwitcher);
            Assert.True(home.IsPhysicsToolsExpanded);
            Assert.False(home.IsEducationExpanded);

            home.GoToCbtCommand.Execute(null);
            Assert.True(home.IsEducationExpanded);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
