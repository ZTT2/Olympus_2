using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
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
}
