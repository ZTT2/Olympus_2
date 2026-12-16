using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Services.Maps;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Site group filter on each page: a group limits the rows on screen to the sites in it and below it.</summary>
public sealed class SiteGroupFilterPagesTests : IDisposable
{
    private readonly GroupSeed _s = new();

    public void Dispose() => _s.Dispose();

    private void Choose(FilterBarState filters, int group) =>
        Assert.True(filters.Chip(SiteGroupFilter.Key) is { } chip && Chosen(chip, GroupSeed.KeyOf(group)), "The page has no Site group chip.");

    private static bool Chosen(FilterChip chip, string key)
    {
        chip.Choose(key);
        return chip.Value == key;
    }

    private void FailedTestAt(int unitId, string opened = "2026-11-30") => Db.Execute("""
        INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate) SELECT ID, Modality, '2026-11-20', 'Complete', 'Fail', '2026-11-21' FROM Units WHERE ID = $u;
        INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate) VALUES (last_insert_rowid(), 'noise', 'Noise', 'Major', $d)
        """, ("$u", unitId), ("$d", opened));

    private int[] AllUnits => [_s.NorthUnit, _s.EastUnit, _s.WestUnit, _s.LooseUnit];

    [AvaloniaFact]
    public async Task Qc_shows_the_units_of_the_group_and_names_it_as_the_scope()
    {
        var page = new QualityControlViewModel();
        await page.Lens!.ApplyFilters();
        Assert.Equal(4, page.Lens.Rows.Count);

        Choose(page.Lens.Filters, _s.Health);
        await page.Lens.ApplyFilters();
        Assert.Equal(["East Clinic", "North Clinic", "West Clinic"], page.Lens.Rows.Select(r => r.SiteName).Order());
        Assert.Equal("Lakeside Health", page.Lens.ScopeText);

        Choose(page.Lens.Filters, _s.EastRegion);
        await page.Lens.ApplyFilters();
        Assert.Equal(["East Clinic"], page.Lens.Rows.Select(r => r.SiteName));
    }

    [AvaloniaFact]
    public async Task Shielding_shows_the_designs_of_the_group_and_keeps_the_chip_after_a_reload()
    {
        foreach (var unit in AllUnits) ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit, Name = "Design " + unit, CalculationMethod = ShieldingOptions.MethodCt });
        var lens = new ShieldingViewModel().Lens;
        await lens.ApplyFilters();
        Assert.Equal(4, lens.AllRows.Count);

        Choose(lens.Filters, _s.WestRegion);
        await lens.ApplyFilters();
        Assert.StartsWith("1 of 4", lens.Filters.ResultText, StringComparison.Ordinal);
        Assert.Equal("West Region", lens.ScopeText);
        Assert.NotNull(lens.Filters.Chip(SiteGroupFilter.Key));
    }

    [AvaloniaFact]
    public void Follow_ups_show_the_failed_tests_of_the_group()
    {
        foreach (var unit in AllUnits) FailedTestAt(unit);
        var page = new FollowUpsViewModel();
        Assert.Equal("4 open", page.Summary[..6]);

        Choose(page.Filters, _s.Health);
        Assert.Equal(["East Clinic", "North Clinic", "West Clinic"], page.Items.Select(r => r.SiteName).Order());
        Choose(page.Filters, _s.WestRegion);
        Assert.Equal(["West Clinic"], page.Items.Select(r => r.SiteName));

        // A saved view keeps the group, also after it has another name.
        var saved = page.CaptureListView();
        HealthSystems.Save(_s.WestRegion, "Western Region", null, null, _s.Health, "Region");
        var again = new FollowUpsViewModel();
        again.ApplyListView(saved);
        Assert.Equal(["West Clinic"], again.Items.Select(r => r.SiteName));
    }

    [AvaloniaFact]
    public void Dosimetry_shows_the_reports_of_the_group()
    {
        foreach (var site in new[] { _s.North, _s.East, _s.West, _s.Loose })
            DoseReports.Save(new DoseReport { SiteId = site, PatientMrn = "MRN-" + site, PatientName = "Example Patient", ExamDate = DateTime.Today, Physicist = "Pat" });
        var page = new DosimetryViewModel();
        Assert.Equal("4 of 4", page.ShownText);

        Choose(page.Filters, _s.Health);
        Assert.Equal("3 of 4", page.ShownText);
        Assert.Equal("Lakeside Health", page.ScopeLabel);
    }

    [AvaloniaFact]
    public void Boards_show_the_tasks_and_the_planning_tray_of_the_group()
    {
        var me = GlobalConfig.currentUser!.UserId!.Value;
        foreach (var (site, unit) in new[] { (_s.East, _s.EastUnit), (_s.West, _s.WestUnit) })
        {
            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Visit " + site, AssignedUserId = me, SiteId = site, StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(10), IsScheduled = true,
                ColumnId = TaskBoardManager.GetDefaultBoard()!.FirstOf(BoardColumnType.ToDo)!.Id
            }, [], [], GlobalConfig.currentUser);
            FailedTestAt(unit);
        }

        var page = new BoardsViewModel();
        string[] Cards() => page.Board.AllColumns.SelectMany(c => c.Cards).Where(c => c.IsShown).Select(c => c.Title).Order().ToArray();
        Assert.Equal(2, Cards().Length);
        Assert.Equal(2, page.TrayRetests.Count);

        Choose(page.Filters, _s.EastRegion);
        Assert.Equal(["Visit " + _s.East], Cards());
        Assert.Single(page.TrayRetests);
        Assert.Equal("Retests waiting (1)", page.TrayRetestsTitle);

        // The group is part of a saved view.
        var saved = page.CaptureListView();
        var again = new BoardsViewModel();
        again.ApplyListView(saved);
        Assert.Equal(GroupSeed.KeyOf(_s.EastRegion), again.Filters.ValueOf(SiteGroupFilter.Key));
    }

    [AvaloniaFact]
    public void The_Dashboard_counts_the_units_of_the_group_and_opens_the_register_on_it()
    {
        FailedTestAt(_s.EastUnit);
        FailedTestAt(_s.WestUnit);
        var page = new DashboardViewModel();
        Assert.Equal((4, 2), (page.Overview!.ScheduledUnits, page.Overview.OpenFollowUps));

        page.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.Equal((1, 1, 1), (page.Overview!.ScheduledUnits, page.Overview.OpenFollowUps, page.Overview.Sites));
        Assert.Equal(["East Clinic"], page.SiteRows.Select(r => r.Site.Name));
        DashboardDestination? opened = null;
        page.OpenRequested += d => opened = d;
        page.OpenTileCommand.Execute(page.TileRow.Single(t => t.Key == "Overdue"));
        Assert.Equal(GroupSeed.KeyOf(_s.EastRegion), opened!.LensView!.Text(SiteGroupFilter.Key));

        var again = new DashboardViewModel();
        again.ApplyListView(page.CaptureListView());
        Assert.Equal(1, again.Overview!.ScheduledUnits);

        // A group without a site is no first start of the program.
        HealthSystems.Save(null, "Empty Region", null, []);
        var empty = new DashboardViewModel();
        empty.GroupChoice.Key = HealthSystemTree.Read().Nodes.Single(n => n.System.Name == "Empty Region").Key;
        Assert.Equal((0, false), (empty.Overview!.Sites, empty.IsFirstRun));
    }

    [AvaloniaFact]
    public void The_Library_shows_the_models_in_use_in_the_group()
    {
        Db.Execute("UPDATE Units SET Make = 'GE', Model = 'East Model', Modality = 'CT' WHERE ID = $e; UPDATE Units SET Make = 'GE', Model = 'West Model', Modality = 'CT' WHERE ID = $w",
            ("$e", _s.EastUnit), ("$w", _s.WestUnit));
        foreach (var model in new[] { "East Model", "West Model" }) ReferenceDataManager.AddReferenceModel(new ReferenceModel { Make = "GE", Model = model, Modality = "CT" });
        var page = new ResourceViewModel();
        var library = page.Library;
        page.SelectedTab = page.Tabs.Single(t => t.Name == "CT");
        Assert.Contains(library.SiteOptions, o => o.SiteId == _s.West);

        library.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.True(library.HasSiteFilter);
        Assert.Contains(library.SiteOptions, o => o.SiteId == _s.East);
        Assert.DoesNotContain(library.SiteOptions, o => o.SiteId == _s.West);
        Assert.Equal("In use at my sites (1)", library.SiteOptions[1].Label);

        var again = new ResourceViewModel();
        again.ApplyListView(page.CaptureListView());
        Assert.Equal("East Region", again.Library.GroupChoice.Chosen);
        library.ClearFiltersCommand.Execute(null);
        Assert.False(library.HasSiteFilter);
    }

    [AvaloniaFact]
    public void The_Site_Map_shows_the_sites_of_the_group()
    {
        Db.Execute("UPDATE Sites SET Latitude = 61.2, Longitude = -149.9 WHERE ID IN ($a, $b)", ("$a", _s.East), ("$b", _s.West));
        var geocoder = new Geocoder(Maps.FakeOsmServer.Offline());
        var map = new SiteMapViewModel(new DialogManager(), GlobalConfig.currentUser!, () => SiteMapViewModel.ReadInput(DateTime.Today), NoMapTiles.Instance, geocoder);
        Assert.Equal((2, 2), (map.Pins.Count, map.Missing.Count));
        map.GroupChoice.Key = GroupSeed.KeyOf(_s.Health);
        Assert.Equal((2, 1), (map.Pins.Count, map.Missing.Count));
        map.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.Equal([_s.East], map.Pins.Select(p => p.SiteId));
        Assert.Empty(map.Missing);
    }

    [AvaloniaFact]
    public void Plan_Week_plans_the_sites_of_the_group()
    {
        Db.Execute("UPDATE Units SET Owner = $o, LastTested = NULL", ("$o", GlobalConfig.currentUser!.DisplayName));
        var plan = new WeekPlanViewModel(new DialogManager(), WeekPlanInput.Read(GlobalConfig.currentUser, DateTime.Today));
        Assert.Equal(4, plan.Sites.Count);
        plan.GroupChoice.Key = GroupSeed.KeyOf(_s.WestRegion);
        Assert.Equal(["West Clinic"], plan.Sites.Select(s => s.Site.SiteName));
    }

    [AvaloniaFact]
    public void Messages_show_the_conversations_of_the_group()
    {
        foreach (var site in new[] { _s.East, _s.West }) Models.Messages.Conversations.StartAndSend(site, "Question " + site, "Message", null, null, "Hello", null, null, DateTime.Now);
        var page = new global::Olympus_2.ViewModels.Messages.MessagesViewModel();
        Assert.Equal(2, page.Rows.Count);
        page.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.Equal([_s.East], page.Rows.Select(r => r.Entry.SiteId));
    }

    [AvaloniaFact]
    public void A_shared_finding_and_a_draft_try_out_list_the_units_of_the_group()
    {
        var finding = new SharedFindingViewModel(new DialogManager(), SitesAndUnits.Read());
        finding.GroupChoice.Use(HealthSystemTree.Read());
        Assert.Equal(4, finding.Shown.Count);
        finding.GroupChoice.Key = GroupSeed.KeyOf(_s.Health);
        Assert.Equal(["East Clinic", "North Clinic", "West Clinic"], finding.Shown.Select(u => u.SiteName));

        var draft = new global::Olympus_2.ViewModels.TryDraftViewModel(new DialogManager(), new Models.Testing.Suites.SuiteDefinition(), EquipmentManager.GetUnits()[0].Modality!);
        Assert.Equal(4, draft.Rows.Count);
        Choose(draft.Filters, _s.WestRegion);
        Assert.Equal(["West Clinic"], draft.Rows.Select(r => r.Site));
        Assert.Equal("West Region", draft.ScopeText);
    }

    [AvaloniaFact]
    public void The_exports_hold_the_rows_of_the_group()
    {
        foreach (var unit in AllUnits) FailedTestAt(unit);
        foreach (var site in new[] { _s.East, _s.West })
            Db.Execute("INSERT INTO VisitTravel (SiteID, VisitDate, Miles, CreatedDate, ModifiedDate) VALUES ($s, '2026-11-20', 12, '2026-11-20', '2026-11-20')", ("$s", site));
        var dialog = new BillingExportViewModel(new DialogManager(), new DateTime(2026, 12, 15));
        dialog.GroupChoice.Use(HealthSystemTree.Read());
        dialog.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        dialog.ExportCommand.Execute(null);
        var request = dialog.Result!;
        Assert.Contains("East Clinic", DashboardViewModel.BillingText(request));
        Assert.DoesNotContain("West Clinic", DashboardViewModel.BillingText(request));
        Assert.Contains("East Clinic", DashboardViewModel.MileageText(request, null));
        Assert.DoesNotContain("West Clinic", DashboardViewModel.MileageText(request, null));
        Assert.Equal("Billing 2026-11 East Region.csv", BillingCsv.FileName(request.FirstMonth, request.LastMonth, request.Group));

        var calendar = new CalendarExportViewModel(new DialogManager(), true);
        calendar.GroupChoice.Use(HealthSystemTree.Read());
        calendar.SelectedRange = calendar.Ranges[2];
        calendar.GroupChoice.Key = GroupSeed.KeyOf(_s.WestRegion);
        calendar.ExportCommand.Execute(null);
        var file = CalendarExport.Build(GlobalConfig.currentUser!, calendar.Result!, DateTime.UtcNow);
        Assert.Contains("West Clinic", file);
        Assert.DoesNotContain("East Clinic", file);
    }
}
