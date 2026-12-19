using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Site Workspace page (the Site Workspace decision): tree, record header, tabs, details pane and links out.</summary>
public class SiteWorkspaceViewModelTests
{
    private static void SignIn() => GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

    /// <summary>One site with an overdue unit (one failed result, one open follow-up) and a never-tested unit; a second site.</summary>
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

    [Fact]
    public void Pass_counts_leave_out_unjudged_results_and_name_the_failures()
    {
        using var db = TestDatabase.Create();
        var (_, failing, _) = Seed();
        var session = TestManager.GetSessions(failing.id!.Value).Single();
        var count = SessionResultCounts.For(new[] { session.Id!.Value })[session.Id!.Value];
        var full = TestManager.GetSession(session.Id!.Value)!;

        var judged = full.Results.Count(r => r.Status is TestStatus.Pass or TestStatus.Fail);
        Assert.Equal(judged, count.Judged);
        Assert.Equal(judged - 1, count.Passed);
        Assert.Equal(full.Results.First(r => r.Status == TestStatus.Fail).TestName, Assert.Single(count.FailedTests));
        Assert.Equal($"{judged - 1} of {judged} passed", count.Text);
        Assert.Empty(SessionResultCounts.For(Array.Empty<int>()));
    }

    [AvaloniaFact]
    public void The_tree_lists_sites_with_their_attention_badges_and_opens_on_the_first_site()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, _) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();

            Assert.Equal("2 sites · 2 units", page.TreeSummary);
            var cedar = page.Nodes.First(n => n.IsSite && n.SiteId == site);
            Assert.Contains(cedar.Badges, b => b.Kind == StatusBadgeCell.Fail && b.Text == "2 overdue");
            Assert.Contains(cedar.Badges, b => b.Kind == StatusBadgeCell.Warning && b.Text == "1 open");
            Assert.Equal(cedar.Key, page.SelectedNode?.Key);
            Assert.Equal("Cedar Ridge", page.RecordTitle);
            Assert.Equal(new[] { "Overview", "Units", "Floor Maps", "Visits", "Tests", "QC", "Follow-ups", "Shielding", "Dosimetry", "Documents", "Contacts" },
                page.Tabs.Select(t => t.Label));
            Assert.Equal("Start Visit", page.PrimaryAction?.Label);
            Assert.Equal("Add Unit…", page.SecondaryAction?.Label);
            Assert.Contains(page.HeaderBadges, b => b.Text == "2 overdue");
            Assert.Equal("Edit Site…", Assert.Single(page.HeaderActions).Label);   // a button of its own, not in the ⋯ menu
            Assert.Equal(new[] { "Add Contact…", "Annual Summary…", "Schedule Site Summary…", "Regulatory Pack…", "As Of…", "Remind Me…", "Watch Site", "Directions…", "Briefing Sheet…", "Plan Visit Days…", "Prepare Offline Pack", "Access and Rules…", "Keys and Badges…", "Unit Downtime…", "Visit Prep List…", "Test Intervals and Rules…", "Turn On Lone-Worker Check-In", "Hide Trend Column", "Visit Expenses…", "Agreement of a Visit…", "Capital Plan…", "Site Summary…", "Preview as Client…", "QR Labels…", "Export Test Results…", "Survey Labels…", "Reject Analysis…", "Tags…", "Merge Duplicate Site…", "Archive Site…", "Delete Site…" },
                page.MoreActions.Select(x => x.Label));

            // Units sit under unit-type group lines (not records) with each group's unit count, in name order.
            var groups = page.Nodes.Where(n => n.IsGroup && n.SiteId == site).ToList();
            Assert.Equal(new[] { Modalities.CT, Modalities.XRayRoom }.OrderBy(m => m, StringComparer.CurrentCultureIgnoreCase), groups.Select(g => g.Title));
            Assert.All(groups, g => { Assert.Equal(1, g.Count); Assert.False(g.IsSite); });
            Assert.Contains(groups.Single(g => g.Title == Modalities.XRayRoom).Badges, b => b.Text == "1 overdue");

            // The tree starts folded: no unit line until its group is opened; opening a unit opens its group.
            Assert.All(groups, g => Assert.False(g.IsExpanded));
            Assert.DoesNotContain(page.Nodes, n => n.IsUnit);
            groups.Single(g => g.Title == Modalities.CT).ToggleCommand!.Execute(null);
            Assert.Equal("GE Revolution", Assert.Single(page.Nodes, n => n.IsUnit).Title);
            page.Show(site, failing.id);
            Assert.Contains(page.Nodes, n => n.IsUnit && n.UnitId == failing.id);
            Assert.Equal((site, failing.id), page.SelectedNode?.Key);
            page.Show(site);

            // The filter keeps the matching unit under its site and group; a filter with no match shows the "no match" state.
            page.FilterText = "SN-FAIL";
            Assert.Equal(new[] { "Cedar Ridge", "Siemens Ysio" }, page.Nodes.Where(n => !n.IsGroup).Select(n => n.Title));
            page.FilterText = "nothing like this";
            Assert.True(page.NoNodesMatch);
            page.ClearFilterCommand.Execute(null);
            Assert.False(page.NoNodesMatch);

            // The status and modality drop-downs: only units with an open follow-up; only CT units.
            page.StatusFilter = SiteWorkspaceViewModel.StatusOpenFollowUps;
            Assert.Equal("Siemens Ysio", Assert.Single(page.Nodes, n => n.IsUnit).Title);
            page.StatusFilter = SiteWorkspaceViewModel.AllStatuses;
            page.ModalityFilter = Modalities.CT;
            Assert.Equal("GE Revolution", Assert.Single(page.Nodes, n => n.IsUnit).Title);
            page.ClearFilterCommand.Execute(null);
            Assert.Equal(SiteWorkspaceViewModel.AllStatuses, page.StatusFilter);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_header_chip_opens_its_tab_and_a_row_pushes_its_details_pane()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, _) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site);

            page.HeaderBadges.First(b => b.Text == "1 open follow-up").Go!.Execute(null);
            Assert.Equal(WorkspaceTabKind.FollowUps, page.SelectedTab?.Kind);
            var row = Assert.Single(page.Rows);
            Assert.False(page.HasDetail);   // nothing selected: no pane (the detail-pane rule)

            page.SelectedRow = row;
            Assert.True(page.HasDetail);
            Assert.Equal("The site has not been told about this failed result yet.", page.Detail!.Callout);
            Assert.Contains(page.Detail.Actions, a => a.Label == "Open Follow-up");
            page.CloseDetailCommand.Execute(null);
            Assert.False(page.HasDetail);

            page.GoTo(WorkspaceTabKind.Tests);
            var test = Assert.Single(page.Rows);
            Assert.Equal("Siemens Ysio", test.Title);
            Assert.Equal(StatusBadgeCell.Fail, test.Cells[1].BadgeKind);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_unit_record_has_its_own_tabs_and_its_links_go_through_the_shell()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, _) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            DashboardDestination? asked = null;
            page.OpenElsewhere = d => asked = d;

            page.Show(site, failing.id);
            Assert.True(page.IsUnitRecord);
            Assert.Equal("Cedar Ridge", page.CrumbSiteName);
            // Every unit tab of the Equipment Manager, in one row (SWS-02); Components only when the modality has them.
            Assert.Equal(new[] { "Overview", "Tests", "QC", "Follow-ups", "Performance", "Comparisons", "Images", "Service Log" }, page.Tabs.Take(8).Select(t => t.Label));
            Assert.Equal(new[] { "Documents", "Tasks", "Reference Model" }, page.Tabs.Select(t => t.Label).Where(l => l is "Documents" or "Tasks" or "Reference Model"));
            Assert.Equal("Reference Model", page.Tabs[^1].Label);

            page.PrimaryAction!.Command.Execute(null);   // Start Test: the testing screen in the hub's record area (SWS-03), not another page
            Assert.Null(asked);

            page.GoTo(WorkspaceTabKind.ReferenceModel);
            Assert.False(page.HasReferenceModel);

            page.OpenSiteCommand.Execute(null);
            Assert.False(page.IsUnitRecord);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_shell_opens_the_workspace_through_the_navigator_and_reopens_the_last_record()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var (site, failing, _) = Seed();
        SignIn();
        try
        {
            var home = new HomeViewModel(new Factories.PageFactory(name => name == ApplicationPageNames.SiteWorkspace
                ? new SiteWorkspaceViewModel()
                : new PageViewModel { PageName = name }));
            Assert.True(SiteWorkspaceNavigator.IsAvailable);

            SiteWorkspaceNavigator.Open(site, failing.id);
            var page = Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView);
            Assert.Equal(ApplicationPageNames.SiteWorkspace, home.CurrentPageName);
            Assert.Equal((site, failing.id), page.SelectedNode?.Key);

            // Leaving and coming back from the sidebar opens the same unit.
            home.GoToSettingsCommand.Execute(null);
            home.GoToSiteWorkspaceCommand.Execute(null);
            Assert.Equal((site, failing.id), Assert.IsType<SiteWorkspaceViewModel>(home.CurrentView).SelectedNode?.Key);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_units_tab_groups_units_by_modality_and_its_drop_down_shows_one_group()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, never) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site);
            page.GoTo(WorkspaceTabKind.Units);

            // A heading line per modality, in name order, each followed by its units; the headings open nothing.
            var modalities = new[] { Modalities.CT, Modalities.XRayRoom }.OrderBy(m => m, StringComparer.CurrentCultureIgnoreCase).ToList();
            Assert.Equal(modalities, page.Rows.Where(r => r.IsGroupHeader).Select(r => r.Title));
            Assert.Equal(4, page.Rows.Count);
            Assert.All(page.Rows.Where(r => r.IsGroupHeader), h => Assert.Equal("1 unit", h.Subtitle));
            Assert.True(page.ShowsUnitModalityFilter);
            Assert.Equal(modalities.Prepend(SiteWorkspaceViewModel.AllModalities), page.UnitModalityOptions);
            page.SelectedRow = page.Rows.First(r => r.IsGroupHeader);
            Assert.False(page.HasDetail);

            // One modality: its heading and its unit only; the selected unit stays selected while it is shown.
            page.SelectedRow = page.Rows.Single(r => r.Title == "Siemens Ysio");
            page.UnitModalityFilter = Modalities.XRayRoom;
            Assert.Equal(new[] { Modalities.XRayRoom, "Siemens Ysio" }, page.Rows.Select(r => r.Title));
            Assert.Equal("Siemens Ysio", page.SelectedRow?.Title);
            Assert.StartsWith("1 of 2 units", page.ListSummary);
            page.UnitModalityFilter = Modalities.CT;
            Assert.Equal("GE Revolution", Assert.Single(page.Rows, r => r.IsRecord).Title);
            Assert.Null(page.SelectedRow);

            // Another record opens on all modalities; the drop-down shows only on the Units tab.
            page.Show(site, never.id);
            page.Show(site);
            page.GoTo(WorkspaceTabKind.Units);
            Assert.Equal(SiteWorkspaceViewModel.AllModalities, page.UnitModalityFilter);
            page.GoTo(WorkspaceTabKind.Tests);
            Assert.False(page.ShowsUnitModalityFilter);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_units_tab_floor_plan_shows_a_tile_per_unit_selects_like_a_row_and_is_remembered()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, never) = Seed();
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
            page.GoTo(WorkspaceTabKind.Units);
            Assert.True(page.ShowsUnitsViewSwitch);
            Assert.False(page.IsUnitsFloorPlan);
            Assert.True(page.ShowsListRows);
            Assert.False(page.ShowsUnitsFloorPlan);

            // Floor Plan: a group per modality (as the list's headings), a tile per unit with its due state and open follow-ups.
            page.ShowUnitsFloorPlanCommand.Execute(null);
            Assert.True(page.ShowsUnitsFloorPlan);
            Assert.False(page.ShowsListRows);
            Assert.Contains("by room", page.ListSummary);
            Assert.Equal(page.Rows.Where(r => r.IsGroupHeader).Select(r => r.Title), page.UnitFloorGroups.Select(g => g.Title));
            var tiles = page.UnitFloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles).ToList();
            Assert.Equal(2, tiles.Count);
            var ysio = tiles.Single(t => t.Unit.id == failing.id);
            Assert.Equal("Siemens Ysio", ysio.Room);   // no room: the make and model is the big label
            Assert.False(ysio.HasModel);
            Assert.Equal("S/N SN-FAIL", ysio.Serial);
            Assert.True(ysio.IsOverdue);
            Assert.Equal("1 open follow-up", ysio.FollowUpsText);
            var revolution = tiles.Single(t => t.Unit.id == never.id);
            Assert.Equal("Never tested", revolution.DueText);
            Assert.False(revolution.HasOpenFollowUps);
            Assert.Contains(page.UnitFloorGroups, g => g.Hint == "1 unit · 1 overdue");

            // A tile selects its unit's row: the details pane opens, as from the list.
            ysio.SelectCommand.Execute(null);
            Assert.Equal(SiteWorkspaceViewModel.UnitKey(failing), page.SelectedRow?.Key);
            Assert.True(page.HasDetail);
            Assert.True(ysio.IsSelected);
            Assert.False(revolution.IsSelected);

            // The modality drop-down applies to the floor plan too; the selected unit stays selected while it is shown.
            page.UnitModalityFilter = Modalities.XRayRoom;
            var group = Assert.Single(page.UnitFloorGroups);
            Assert.Equal(Modalities.XRayRoom, group.Title);
            Assert.True(Assert.Single(group.Rows.SelectMany(r => r.Tiles)).IsSelected);
            Assert.True(page.HasDetail);
            page.UnitModalityFilter = SiteWorkspaceViewModel.AllModalities;

            // The rows follow the tiles per row the control works out.
            page.UnitTileColumns = 1;
            Assert.All(page.UnitFloorGroups.SelectMany(g => g.Rows), r => Assert.Single(r.Tiles));

            // Another tab has no switch and no tiles; the view chosen is kept for the account.
            page.GoTo(WorkspaceTabKind.Tests);
            Assert.False(page.ShowsUnitsViewSwitch);
            Assert.False(page.ShowsUnitsFloorPlan);
            Assert.Equal(!page.HasNoRows, page.ShowsListRows);
            Assert.Empty(page.UnitFloorGroups);
            Assert.True(new SiteWorkspaceViewModel().IsUnitsFloorPlan);
            page.ShowUnitsListCommand.Execute(null);
            Assert.False(new SiteWorkspaceViewModel().IsUnitsFloorPlan);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_units_test_history_lists_each_test_with_its_failures_as_points()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, _) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site);
            page.GoTo(WorkspaceTabKind.Units);
            page.SelectedRow = page.Rows.Single(r => r.Title == "Siemens Ysio");

            var history = Assert.Single(page.Detail!.Sections);
            Assert.True(history.HasEntries);
            var entry = Assert.Single(history.EntryList);
            var session = TestManager.GetSessions(failing.id!.Value).Single();
            Assert.StartsWith(session.TestDate.ToIsoDay(), entry.Text);
            Assert.Contains("passed", entry.Text);
            var failedName = TestManager.GetSession(session.Id!.Value)!.Results.First(r => r.Status == TestStatus.Fail).TestName;
            var point = Assert.Single(entry.Points);
            Assert.StartsWith(failedName, point);
            Assert.EndsWith("follow-up, open", point);

            // A unit with no completed test keeps the plain line.
            page.SelectedRow = page.Rows.Single(r => r.Title == "GE Revolution");
            var none = Assert.Single(page.Detail!.Sections);
            Assert.False(none.HasEntries);
            Assert.Equal("No completed test in the last 2 years.", Assert.Single(none.Lines));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Tab_overflow_keeps_six_primary_tabs_and_promotes_selected_overflow_tab()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, _) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site);

            Assert.Equal(6, page.VisibleTabs.Count);
            Assert.True(page.HasOverflowTabs);
            Assert.Contains(page.OverflowTabs, t => t.Kind == WorkspaceTabKind.Shielding);
            Assert.DoesNotContain(page.VisibleTabs, t => t.Kind == WorkspaceTabKind.Shielding);

            var shielding = page.OverflowTabs.Single(t => t.Kind == WorkspaceTabKind.Shielding);
            page.SelectTabCommand.Execute(shielding);
            Assert.Contains(page.VisibleTabs, t => t.Kind == WorkspaceTabKind.Shielding);
            Assert.DoesNotContain(page.OverflowTabs, t => t.Kind == WorkspaceTabKind.Shielding);

            page.Show(site, failing.id);
            Assert.Equal(6, page.VisibleTabs.Count);
            Assert.True(page.HasOverflowTabs);
            Assert.Contains(page.OverflowTabs, t => t.Kind == WorkspaceTabKind.ServiceLog);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Tree_filters_panel_expands_on_toggle_or_active_secondary_filter()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            Assert.False(page.ShowTreeFiltersPanel);

            page.ShowTreeFilters = true;
            Assert.True(page.ShowTreeFiltersPanel);

            page.ShowTreeFilters = false;
            Assert.False(page.ShowTreeFiltersPanel);

            page.ModalityFilter = Modalities.CT;
            Assert.True(page.HasSecondaryFilters);
            Assert.True(page.ShowTreeFiltersPanel);

            page.ClearFilterCommand.Execute(null);
            Assert.False(page.HasSecondaryFilters);
            Assert.False(page.ShowTreeFiltersPanel);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Units_tab_offers_continue_draft_when_a_unit_has_an_open_draft()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing, never) = Seed();
        TestManager.SaveSession(new TestSession
        {
            UnitId = never.id!.Value,
            UnitType = never.Modality ?? "CT",
            TestDate = DateTime.Today,
            TestType = TestSession.TestTypes[0],
            Status = TestSession.Draft,
            ProtocolName = "Sample CT"
        });
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site);
            page.SelectTab(page.VisibleTabs.ToList().FindIndex(t => t.Kind == WorkspaceTabKind.Units));

            var draftAction = Assert.Single(page.Rows.Single(r => r.Title.Contains("Revolution")).RowActions);
            Assert.Equal("Continue Draft", draftAction.Label);
            Assert.True(draftAction.IsPrimary);

            var startAction = Assert.Single(page.Rows.Single(r => r.Title.Contains("Ysio")).RowActions);
            Assert.Equal("Start Test", startAction.Label);
            Assert.False(startAction.IsPrimary);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
