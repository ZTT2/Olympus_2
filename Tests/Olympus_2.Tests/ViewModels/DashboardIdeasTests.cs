using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Planning;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Dashboard's ideas-wave models (DSH.01-06, 08, 13-15, 20): pure rules, no database.</summary>
public class DashboardIdeasTests
{
    private static readonly DateTime Today = new(2026, 11, 18);

    [Fact]
    public void The_up_to_date_target_says_how_many_units_are_short()
    {
        Assert.Equal(3, UpToDateTarget.Short(95, 92, 100));
        Assert.Equal("Target 95% · 3 units short", UpToDateTarget.Text(95, 92, 100));
        Assert.Equal("Target 90% · met", UpToDateTarget.Text(90, 92, 100));
        Assert.Equal(string.Empty, UpToDateTarget.Text(null, 92, 100));
        Assert.Equal(0, UpToDateTarget.Short(95, 0, 0));
    }

    [Fact]
    public void Report_turnaround_is_the_median_of_signed_reports_and_lists_the_slowest_waiting_first()
    {
        var signed = new[] { (Today.AddDays(-20), Today.AddDays(-17)), (Today.AddDays(-10), Today.AddDays(-5)), (Today.AddDays(-9), Today.AddDays(-2)) };
        var waiting = new[]
        {
            new WaitingReport(1, 10, 1, "CT 1", "Alpha", Today.AddDays(-3), 3),
            new WaitingReport(2, 11, 1, "MR 1", "Alpha", Today.AddDays(-12), 12),
            new WaitingReport(3, 12, 2, "Old", "Beta", Today.AddDays(-900), 900)   // past the limit: left out
        };
        var t = ReportTurnaround.Build(signed, waiting, 7, Today);
        Assert.Equal(5, t.MedianDays);
        Assert.Equal("On target", t.Word);
        Assert.Equal([2, 1], t.Waiting.Select(w => w.SessionId));
        Assert.Equal(1, t.WaitingOverTarget);
        Assert.Null(ReportTurnaround.Build([], [], 7, Today).MedianDays);
    }

    [Fact]
    public void Unbilled_visits_are_the_completed_visits_of_the_last_three_months_no_billing_export_covered()
    {
        var visits = new[]
        {
            new CompletedVisit(1, "Alpha", new DateTime(2026, 9, 3), 2, 7200, 30, 20),
            new CompletedVisit(2, "Beta", new DateTime(2026, 10, 8), 1, 3600, 0, 0),
            new CompletedVisit(3, "Gamma", new DateTime(2026, 11, 2), 3, 5400, 60, 41),
            new CompletedVisit(4, "Old", new DateTime(2026, 6, 2), 3, 5400, 60, 41)    // before the window
        };
        var summary = UnbilledVisits.Build(visits, [new BilledRange(new DateTime(2026, 10, 1), new DateTime(2026, 10, 1))], Today);
        Assert.Equal(["Alpha", "Gamma"], summary.Visits.Select(v => v.SiteName));
        Assert.Equal(3.5, summary.TestHours);
        Assert.Equal(1.5, summary.TravelHours);
        Assert.Contains("61 mi", summary.Hint);
        Assert.Contains("no Billing Export saved", UnbilledVisits.Build(visits, [], Today).Hint);
    }

    [Fact]
    public void The_readiness_check_names_what_is_missing_before_a_visit()
    {
        var visit = new UpcomingVisit(5, "Visit Alpha", 1, "Alpha", Today.AddDays(2).AddHours(9), Today.AddDays(2).AddHours(12),
            [new VisitUnit(10, "CT 1", "CT", "Room 1"), new VisitUnit(11, "MR 1", "MR", "Room 2")]);
        var kit = new[] { new PackingLine("CT kit", 7, "Electrometer", "Calibration expires 19 Nov", "Bad", true) };
        var input = new VisitReadinessInput(visit, kit, new Dictionary<int, string> { [11] = "No suite" }, false, true,
            new HashSet<int> { 10 }, new HashSet<int> { 10 });
        var lines = VisitReadiness.Check(input);
        Assert.Contains(lines, l => l is { Tone: "Bad", Text: "No test suite for MR 1" });
        Assert.Contains(lines, l => l.Text.StartsWith("Electrometer", StringComparison.Ordinal) && l.Tone == "Bad");
        Assert.Contains(lines, l => l is { Tone: "Warn", Text: "Not on the floor map: MR 1" });
        Assert.Contains(lines, l => l is { Tone: "Bad", Text: "Last report not signed: CT 1" });
        Assert.Equal("Bad", VisitReadiness.Worst(lines));
        Assert.Equal("Missing", VisitReadiness.WordOf("Bad"));
    }

    [Fact]
    public void My_day_lists_today_in_time_order_and_what_is_overdue()
    {
        var now = Today.AddHours(8);
        CalendarTask Task(int id, string name, DateTime start, double hours, TaskKind kind = TaskKind.Task, int? site = null) => new()
        {
            Id = id, Name = name, StartAt = start, EndAt = start.AddHours(hours), IsScheduled = true, Kind = kind, SiteId = site
        };
        var today = new[] { Task(1, "Visit Beta", Today.AddHours(13), 2, TaskKind.Visit, 2), Task(2, "Visit Alpha", Today.AddHours(9), 2, TaskKind.Visit, 1) };
        var late = new[] { Task(3, "Write report", Today.AddDays(-3).AddHours(9), 1) };
        var sites = new[] { new Sites { SiteID = 1, Name = "Alpha", Latitude = 51.5, Longitude = -0.1 }, new Sites { SiteID = 2, Name = "Beta", Latitude = 51.6, Longitude = -0.2 } };
        var plan = MyDay.Build(today, late, sites, 2, now);
        Assert.Equal(["Visit Alpha", "Visit Beta"], plan.Today.Select(i => i.Title));
        Assert.Equal("Write report", Assert.Single(plan.Overdue).Title);
        Assert.True(plan.HasRoute);
        Assert.StartsWith("Alpha → Beta", plan.RouteText);
        Assert.Contains("2 overdue units", plan.Summary);
    }

    [Fact]
    public void Capacity_on_the_horizon_counts_working_days_less_away_days()
    {
        var monday = new DateTime(2026, 11, 23);
        var weeks = new[] { new DueWeek(monday, [new ChartValue("CT", 20)], false) };
        var hoursPerCt = Olympus_2.Models.Testing.DueForecast.StandardHours("CT");
        var away = new[] { new LoadItem(2, "", monday, monday.AddDays(5), 0, IsAway: true) };   // person 2 away all week
        var week = Assert.Single(HorizonCapacity.Build(weeks, [1, 2], away, 6));
        Assert.Equal(30, week.CapacityHours);                   // one physicist, five days, six hours
        Assert.Equal(20 * hoursPerCt, week.HoursDue, 3);
        Assert.Equal(week.HoursDue > 30, week.IsOver);
    }

    [Fact]
    public void Do_next_ranks_by_score_and_keeps_one_line_per_record()
    {
        var ranked = NextActions.Rank(
        [
            NextActions.OverdueSite(1, "Alpha", 3),
            NextActions.ClientRequest(9, "Visit requested", "Beta", 4, 2),
            NextActions.ClientRequest(9, "Visit requested", "Beta", 6, 2),
            NextActions.ApproveTasks(2)
        ]);
        Assert.Equal([NextActionKind.ClientRequest, NextActionKind.ApproveTasks, NextActionKind.OverdueSite], ranked.Select(a => a.Kind));
        Assert.Equal("Bad", ranked[0].Tone);
        Assert.Contains("6 days", ranked[0].Reason);
        Assert.Equal("Request", ranked[0].KindText);
    }

    [Fact]
    public void The_change_feed_starts_at_mark_all_seen_but_never_more_than_thirty_days_back()
    {
        var now = Today.AddHours(10);
        Assert.Equal(now.AddDays(-SinceLastLook.DefaultDays), SinceLastLook.From(null, now));
        Assert.Equal(now.AddHours(-2), SinceLastLook.From(now.AddHours(-2), now));
        Assert.Equal(now.AddDays(-SinceLastLook.MaxDays), SinceLastLook.From(now.AddDays(-90), now));
    }

    [Fact]
    public void A_monthly_chart_keeps_the_same_months_last_year_only_when_asked()
    {
        var values = Enumerable.Range(1, 12).Select(i => new ChartValue($"M{i}", i)).ToList();
        var chart = new DashboardChart(DashboardCharts.TestsPerMonth, DashboardChartKind.Columns, values, "None",
            LastYear: Enumerable.Range(101, 12).ToList());
        Assert.True(chart.HasLastYear);
        var three = DashboardViewModel.InRange(chart, 3, lastYear: true);
        Assert.Equal([110, 111, 112], three.LastYear);
        Assert.Null(DashboardViewModel.InRange(chart, 3).LastYear);
    }
}
