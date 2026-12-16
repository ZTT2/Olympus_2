using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>With a site group chosen, every tile, card and list of the Dashboard counts the group, and a list it opens holds the same rows.</summary>
public sealed class SiteGroupDashboardTests : IDisposable
{
    private readonly GroupSeed _s = new();

    public void Dispose() => _s.Dispose();

    private static string Iso(DateTime day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static int Test(int unit, DateTime tested, DateTime? signed = null, string status = "Complete")
    {
        Db.Execute("INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate, Physicist) SELECT ID, Modality, $t, $st, 'Pass', $s, $p FROM Units WHERE ID = $u",
            ("$u", unit), ("$t", Iso(tested)), ("$s", signed is { } at ? Iso(at) : null), ("$st", status), ("$p", GlobalConfig.currentUser!.DisplayName));
        return Db.Query("SELECT MAX(ID) FROM TestSessions", r => r.GetInt32(0))[0];
    }

    private static void FollowUp(int unit) => Db.Execute(
        "INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate) VALUES ($s, 'noise', 'Noise', 'Major', $d)", ("$s", Test(unit, DateTime.Today.AddDays(-200), DateTime.Today.AddDays(-200))), ("$d", Iso(DateTime.Today)));

    private DashboardViewModel Page(int group)
    {
        var page = new DashboardViewModel();
        page.GroupChoice.Key = GroupSeed.KeyOf(group);
        return page;
    }

    private static DashboardTile Tile(DashboardViewModel page, string key) => page.TileRow.Single(t => t.Key == key);

    [AvaloniaFact]
    public void Unbilled_visits_count_the_sites_of_the_group_and_the_export_it_opens_has_the_group()
    {
        foreach (var unit in new[] { _s.NorthUnit, _s.EastUnit, _s.WestUnit, _s.LooseUnit }) Test(unit, DateTime.Today);
        var page = new DashboardViewModel();
        Assert.Equal(4, Tile(page, "Unbilled").Count);

        page.GroupChoice.Key = GroupSeed.KeyOf(_s.Health);
        Assert.Equal(3, Tile(page, "Unbilled").Count);
        page.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.Equal(1, Tile(page, "Unbilled").Count);

        var (window, host) = DialogProbe.Show(page.Dialog, page.Toast);
        page.OpenTileCommand.Execute(Tile(page, "Unbilled"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var export = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(host).OfType<Olympus_2.Views.BillingExportView>().Select(v => (BillingExportViewModel)v.DataContext!).Single();
        Assert.Equal("East Region", export.GroupChoice.Chosen);
        export.FirstMonth = export.Months[0];
        export.LastMonth = export.Months[0];
        export.SignedOnly = false;
        export.ExportCommand.Execute(null);
        Assert.Contains("East Clinic", DashboardViewModel.BillingText(export.Result!));
        Assert.DoesNotContain("West Clinic", DashboardViewModel.BillingText(export.Result!));
        window.Close();

        page.GroupChoice.Clear();
        Assert.Equal(4, Tile(page, "Unbilled").Count);
    }

    [AvaloniaFact]
    public void Report_turnaround_and_the_reports_to_sign_are_those_of_the_group()
    {
        var today = DateTime.Today;
        Test(_s.EastUnit, today.AddDays(-6), today.AddDays(-4));
        Test(_s.WestUnit, today.AddDays(-30), today.AddDays(-10));
        Test(_s.EastUnit, today.AddDays(-20));
        Test(_s.WestUnit, today.AddDays(-25));
        var page = Page(_s.EastRegion);
        Assert.Equal(2, Tile(page, "Turnaround").Count);
        Assert.Equal(["East Clinic"], page.Turnaround!.Waiting.Select(w => w.SiteName));
        Assert.DoesNotContain(page.NextActions, a => a.SiteId == _s.West);
        Assert.Contains(page.NextActions, a => a.SiteId == _s.East);
    }

    [AvaloniaFact]
    public void The_follow_up_tiles_open_the_follow_ups_of_the_group()
    {
        foreach (var unit in new[] { _s.EastUnit, _s.WestUnit, _s.LooseUnit }) FollowUp(unit);
        var page = Page(_s.EastRegion);
        Assert.Equal(1, Tile(page, "FollowUps").Count);
        Assert.Equal("1 not yet reported to the site", Tile(page, "FollowUps").Hint);
        Assert.EndsWith("Follow-ups: 1 open", page.QcSummary);

        DashboardDestination? opened = null;
        page.OpenRequested += d => opened = d;
        foreach (var key in new[] { "FollowUps", "WaitingOnSites" })
        {
            page.OpenTileCommand.Execute(Tile(page, key));
            Assert.Equal(GroupSeed.KeyOf(_s.EastRegion), opened!.LensView!.Text(SiteGroupFilter.Key));
        }

        var list = new FollowUpsViewModel();
        list.Filters.SearchText = "nothing like this";
        list.Filters.CommitSearch();
        DashboardLists.Show(list, opened!.LensView!);
        Assert.Equal(["East Clinic"], list.Items.Select(i => i.SiteName));

        page.OpenTileCommand.Execute(Tile(page, "Calibration"));
        Assert.Null(opened!.LensView);
        Assert.StartsWith("All sites · ", Tile(page, "Calibration").Hint);
        page.GroupChoice.Clear();
        Assert.DoesNotContain("All sites", Tile(page, "Calibration").Hint);
    }

    [AvaloniaFact]
    public void The_cards_list_what_is_of_the_group()
    {
        var me = GlobalConfig.currentUser!.UserId!.Value;
        foreach (var (site, unit) in new[] { (_s.East, _s.EastUnit), (_s.West, _s.WestUnit) })
        {
            Db.Execute("INSERT INTO ClientRequests (SiteID, Kind, Status, CreatedDate) VALUES ($s, $k, $o, $d)", ("$s", site), ("$k", ClientRequests.Visit), ("$o", "Open"), ("$d", Iso(DateTime.Today)));
            Test(unit, DateTime.Today.AddDays(-40), status: "Draft");
            FollowUp(unit);
            Db.Execute("INSERT INTO SiteDocuments (SiteID, Title, DocumentType, FilePath, ExpiryDate) VALUES ($s, 'Registration', 'Registration certificate', 'r.pdf', $d)", ("$s", site), ("$d", Iso(DateTime.Today.AddDays(5))));
            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Visit " + site, AssignedUserId = me, SiteId = site, Kind = TaskKind.Visit, StartAt = DateTime.Today.AddHours(site == _s.West ? 22 : 23), EndAt = DateTime.Today.AddDays(1).AddHours(1), IsScheduled = true,
                ColumnId = TaskBoardManager.GetDefaultBoard()!.FirstOf(BoardColumnType.ToDo)!.Id
            }, [], [], GlobalConfig.currentUser);
        }

        var page = new DashboardViewModel();
        Assert.Equal(_s.West, page.NextVisit!.Visit.SiteId);
        Assert.Equal((2, 2, 2, 2), (page.ClientRequestRows.Count, page.MyOpenDrafts.Count, page.SelectedDayTasks.Count, page.VisitPlanning.Upcoming.Count));
        Assert.True(page.CanMarkAllSeen);

        page.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.Equal([_s.East], page.ClientRequestRows.Select(r => r.Request!.SiteId));
        Assert.Equal([_s.East], page.MyOpenDrafts.Select(d => d.SiteId!.Value));
        Assert.Single(page.DraftRows);
        Assert.Equal(["Visit " + _s.East], page.SelectedDayTasks.Select(t => t.Name));
        Assert.Equal(1, page.CalendarDays.Single(d => d.Date == DateTime.Today).TaskCount);
        Assert.Equal(_s.East, page.NextVisit!.Visit.SiteId);
        Assert.Single(page.VisitPlanning.Upcoming);
        Assert.NotEmpty(page.RegulatoryDeadlines);
        Assert.All(page.RegulatoryDeadlines, d => Assert.Equal(_s.East, d.SiteId));
        Assert.NotEmpty(page.SinceFeed!.Items);
        Assert.All(page.SinceFeed.Items, i => Assert.Equal(_s.East, i.SiteId));
        Assert.False(page.CanMarkAllSeen);   // it would hide the lines of the other sites too
        Assert.NotEmpty(page.NextActions);
        Assert.All(page.NextActions, a => Assert.Equal(_s.East, a.SiteId));

        // The same after the page reads again, and everything is back without a group.
        page.RefreshOnReturn();
        Assert.Equal((1, 1, 1, 1), (page.ClientRequestRows.Count, page.MyOpenDrafts.Count, page.SelectedDayTasks.Count, page.VisitPlanning.Upcoming.Count));
        page.GroupChoice.Clear();
        Assert.Equal((2, 2, 2, 2), (page.ClientRequestRows.Count, page.MyOpenDrafts.Count, page.SelectedDayTasks.Count, page.VisitPlanning.Upcoming.Count));
    }

    [AvaloniaFact]
    public void The_sites_down_marks_and_the_visit_ratings_are_those_of_the_group()
    {
        foreach (var (site, unit, stars) in new[] { (_s.East, _s.EastUnit, 5), (_s.West, _s.WestUnit, 1) })
        {
            Test(unit, DateTime.Today.AddDays(-7));
            Db.Execute("INSERT INTO UnitDownMarks (UnitID, Kind, Note, MarkedByName, MarkedDate, ReceivedDate) VALUES ($u, 'Down', 'Tube fault', 'Jo', $d, $d)", ("$u", unit), ("$d", Iso(DateTime.Today)));
            Db.Execute("INSERT INTO VisitRatings (SiteID, VisitDate, Stars, RatedByUserID, RatedByName, RatedDate) VALUES ($s, $d, $n, 900, 'Jo', $d)",
                ("$s", site), ("$d", Iso(DateTime.Today.AddDays(-7))), ("$n", stars));
        }
        var page = new DashboardViewModel();
        Assert.Equal(2, page.DownMarkRows.Count);
        page.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.Equal(_s.EastUnit, Assert.Single(page.DownMarkRows).Unit.id);

        var (window, host) = DialogProbe.Show(page.Dialog, page.Toast);
        page.ShowVisitRatingsCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var ratings = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(host).OfType<Olympus_2.Views.VisitRatingsView>().Select(v => (VisitRatingsViewModel)v.DataContext!).Single();
        window.Close();
        Assert.Contains("East Region", ratings.Lead);
        Assert.Contains("East Clinic", Assert.Single(ratings.Ratings).Title);
        Assert.Equal((1, 5), (Assert.Single(ratings.Sums).Ratings, ratings.Sums[0].Average));
    }

    [AvaloniaFact]
    public void The_charts_count_the_group_and_those_of_test_equipment_say_that_they_do_not()
    {
        InstrumentManager.Save(new TestInstrument { Name = "Ion chamber", Category = "Dosimeter" });
        foreach (var (site, unit) in new[] { (_s.East, _s.EastUnit), (_s.West, _s.WestUnit) })
        {
            var session = Test(unit, DateTime.Today.AddDays(-2), DateTime.Today.AddDays(-1));
            Db.Execute("INSERT INTO TestResults (SessionID, TestID, TestName, Status) VALUES ($s, 'noise', 'Noise', 'Fail')", ("$s", session));
            Db.Execute("INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate) VALUES ($s, 'noise', 'Noise', 'Major', $d)", ("$s", session), ("$d", Iso(DateTime.Today)));
            ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit, Name = "Design " + unit, CalculationMethod = ShieldingOptions.MethodCt });
            DoseReports.Save(new DoseReport { SiteId = site, PatientMrn = "MRN-" + site, PatientName = "Example Patient", ExamDate = DateTime.Today, Physicist = "Pat" });
        }

        var page = new DashboardViewModel();
        string[] charts =
        [
            DashboardCharts.TestsPerMonth, DashboardCharts.SessionsByOverallResult, DashboardCharts.SessionsByPhysicist, DashboardCharts.SessionsByModality, DashboardCharts.FailedResultsPerMonth,
            DashboardCharts.MostFailedTests, DashboardCharts.FollowUpsBySeverity, DashboardCharts.FollowUpsPerMonth, DashboardCharts.FollowUpsByAge, DashboardCharts.DesignsByStatus,
            DashboardCharts.DoseReportsPerMonth, DashboardCharts.DoseReportsByExamType
        ];
        Dictionary<string, int> Sums() => charts.ToDictionary(t => t, t => page.LoadedCharts.Single(c => c.Title == t).Values.Sum(v => v.Count));
        Assert.All(Sums(), c => Assert.Equal((c.Key, 2), (c.Key, c.Value)));
        page.GroupChoice.Key = GroupSeed.KeyOf(_s.EastRegion);
        Assert.All(Sums(), c => Assert.Equal((c.Key, 1), (c.Key, c.Value)));

        ChartCard Card(string title) => page.ChartCards.Single(c => c.Title == title);
        foreach (var title in new[] { DashboardCharts.InstrumentsByCalibrationState, DashboardCharts.InstrumentsByCategory }) Assert.EndsWith(" · All sites", Card(title).Takeaway);
        DashboardDestination? opened = null;
        page.OpenRequested += d => opened = d;
        page.OpenMarkCommand.Execute(Card(DashboardCharts.DoseReportsByExamType).Marks[0]);
        var dose = new DosimetryViewModel();
        DashboardLists.Show(dose, opened!.LensView!);
        Assert.Equal("1 of 2", dose.ShownText);
        page.OpenMarkCommand.Execute(Card(DashboardCharts.DesignsByStatus).Marks[0]);
        var shielding = new ShieldingViewModel();
        DashboardLists.Show(shielding, opened!.LensView!);
        Assert.Equal(GroupSeed.KeyOf(_s.EastRegion), shielding.Lens.Filters.ValueOf(SiteGroupFilter.Key));
    }
}
