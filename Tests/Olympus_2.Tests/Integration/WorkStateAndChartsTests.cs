using Avalonia.Headless.XUnit;
using LiveChartsCore.SkiaSharpView;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>A unit's work state, and the charts the Dashboard steps through.</summary>
public class WorkStateAndChartsTests
{
    private static readonly SessionProgress Nothing = default;

    [Theory]
    [InlineData(DueState.UpToDate, false, false, false, WorkState.Done)]
    [InlineData(DueState.DueSoon, false, false, false, WorkState.DueSoon)]
    [InlineData(DueState.Overdue, false, false, false, WorkState.Overdue)]
    [InlineData(DueState.NeverTested, false, false, false, WorkState.Overdue)]
    [InlineData(DueState.NotScheduled, false, false, false, WorkState.NotScheduled)]
    [InlineData(DueState.Overdue, false, false, true, WorkState.Scheduled)]                 // a calendar task
    [InlineData(DueState.UpToDate, false, true, false, WorkState.ReportBeingFinalized)]     // complete, not signed
    [InlineData(DueState.Overdue, true, false, false, WorkState.BeingTested)]               // a draft
    [InlineData(DueState.Overdue, true, true, true, WorkState.BeingTested)]                 // work under way wins, the draft first
    [InlineData(DueState.DueSoon, false, true, true, WorkState.ReportBeingFinalized)]
    [InlineData(DueState.NotScheduled, false, false, true, WorkState.Scheduled)]
    public void The_work_state_is_the_due_state_unless_work_is_under_way(DueState due, bool draft, bool unsigned, bool task, WorkState expected)
    {
        var state = UnitWork.Of(due, new SessionProgress(draft, unsigned), task);
        Assert.Equal(expected, state);
        Assert.Equal(draft || unsigned || task, UnitWork.IsInProgress(state));
        Assert.False(string.IsNullOrWhiteSpace(UnitWork.Text(state)));
    }

    [Fact]
    public void Every_work_state_has_its_own_text_and_a_place_in_the_order()
    {
        var all = Enum.GetValues<WorkState>();
        Assert.Equal(all.Length, UnitWork.Order.Distinct().Count());
        Assert.Equal(all.Length, all.Select(UnitWork.Text).Distinct().Count());
        Assert.Equal("Report being finalized", UnitWork.Text(WorkState.ReportBeingFinalized));
        Assert.Equal(WorkState.BeingTested, UnitWork.Of(DueState.UpToDate, Nothing with { HasDraft = true }, false));
    }

    [AvaloniaFact]
    public void Work_states_are_read_from_sessions_signatures_and_calendar_tasks()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var site = TestingTestData.AddSite("Work Site");
        Units Add(string serial) => TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", serial, null);
        var today = DateTime.Today;

        var never = Add("SN-NEVER");
        var signed = Add("SN-SIGNED");
        var unsigned = Add("SN-UNSIGNED");
        var draft = Add("SN-DRAFT");
        var scheduled = Add("SN-SCHEDULED");

        var signedSession = TestingTestData.CompleteSession(signed, today.AddMonths(-2));
        TestManager.Sign(signedSession.Id!.Value, "Tester", "PhD");
        TestingTestData.CompleteSession(unsigned, today.AddMonths(-2));
        TestingTestData.CompleteSession(draft, today.AddMonths(-14));                                   // overdue…
        TestingTestData.CompleteSession(draft, today, status: TestSession.Draft);                        // …and being tested again
        TestManager.Sign(TestingTestData.CompleteSession(scheduled, today.AddMonths(-13)).Id!.Value, "Tester", "PhD");

        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var dashboard = new DashboardViewModel();
        dashboard.ScheduleDueTestCommand.Execute(dashboard.DueUnits.Single(i => i.Unit.SerialNumber == "SN-SCHEDULED"));

        var units = EquipmentManager.GetUnits();
        var schedule = TestSchedule.GetSchedule(units, EquipmentManager.GetSites(), today);
        var states = UnitWork.For(schedule);
        WorkState Of(Units unit) => states[units.Single(u => u.SerialNumber == unit.SerialNumber).id!.Value];

        Assert.Equal(WorkState.Overdue, Of(never));
        Assert.Equal(WorkState.Done, Of(signed));
        Assert.Equal(WorkState.ReportBeingFinalized, Of(unsigned));
        Assert.Equal(WorkState.BeingTested, Of(draft));
        Assert.Equal(WorkState.Scheduled, Of(scheduled));
        Assert.Equal(units.Count, states.Count);

        var progress = UnitWork.SessionProgressByUnit();
        Assert.False(progress.ContainsKey(never.id!.Value));
        Assert.Equal(new SessionProgress(HasDraft: true, LatestIsCompleteUnsigned: false), progress[draft.id!.Value]);
        Assert.Contains(schedule.Single(i => i.Unit.SerialNumber == "SN-SCHEDULED").TaskName, UnitWork.OpenTaskNames());

        // The same picture on the chart.
        dashboard.RefreshCommand.Execute(null);
        var chart = dashboard.Charts.Single(c => c.Title == DashboardCharts.ByWorkState);
        Assert.Equal(new[] { ("Done", 1), ("Overdue", 1), ("Scheduled", 1), ("Being tested", 1), ("Report being finalized", 1) },
            chart.Values.Select(v => (v.Name, v.Count)));
    }

    [Fact]
    public void The_charts_count_what_they_say()
    {
        var modality = DashboardCharts.Modality(Enumerable.Range(0, 12).Select(i => new Units { Modality = i < 3 ? Modalities.CT : "Kind " + i }));
        Assert.Equal(DashboardCharts.MaxSlices, modality.Values.Count);                     // 10 groups: the 7 largest and Other
        Assert.Equal(new ChartValue(Modalities.CT, 3), modality.Values[0]);
        Assert.Equal(new ChartValue("Other", 3), modality.Values[^1]);
        Assert.Equal(12, modality.Values.Sum(v => v.Count));

        var states = DashboardCharts.WorkStates(new[] { WorkState.Overdue, WorkState.Done, WorkState.Overdue, WorkState.BeingTested });
        Assert.Equal(new[] { ("Done", 1), ("Overdue", 2), ("Being tested", 1) }, states.Values.Select(v => (v.Name, v.Count)));   // UnitWork.Order, none empty
        Assert.Equal(DashboardChartKind.Pie, states.Kind);

        var today = new DateTime(2026, 11, 9);
        var months = DashboardCharts.CompletedPerMonth(new Dictionary<string, int> { ["2026-11"] = 4, ["2025-12"] = 2, ["2025-11"] = 9 }, today);
        Assert.Equal(DashboardChartKind.Columns, months.Kind);
        Assert.Equal(12, months.Values.Count);
        Assert.Equal(new ChartValue("Dec 25", 2), months.Values[0]);                        // twelve months back; older ones are left out
        Assert.Equal(new ChartValue("Nov 26", 4), months.Values[^1]);
        Assert.Equal(6, months.Values.Sum(v => v.Count));
        Assert.Equal("2026-11", DashboardCharts.MonthKey(today));

        var followUps = DashboardCharts.FollowUps(new[] { TestIssues.Minor, TestIssues.Critical, TestIssues.Minor, TestIssues.Major });
        Assert.Equal(new[] { (TestIssues.Critical, 1), (TestIssues.Major, 1), (TestIssues.Minor, 2) }, followUps.Values.Select(v => (v.Name, v.Count)));

        Assert.False(DashboardCharts.FollowUps(Array.Empty<string>()).HasData);
        Assert.False(DashboardCharts.CompletedPerMonth(new Dictionary<string, int>(), today).HasData);   // twelve zeros
    }

    [AvaloniaFact]
    public void The_dashboard_steps_through_its_charts_and_the_title_follows()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var site = TestingTestData.AddSite("Chart Site");
        var overdue = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-1", null);
        var tested = TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-2", null);
        TestingTestData.CompleteSession(overdue, DateTime.Today.AddMonths(-14));
        TestingTestData.CompleteSession(tested, DateTime.Today.AddDays(-3));
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

        var dashboard = new DashboardViewModel();

        Assert.Equal(new[]
        {
            DashboardCharts.ByModality, DashboardCharts.ByWorkState, DashboardCharts.TestsPerMonth, DashboardCharts.OverdueBySite,
            DashboardCharts.FollowUpsBySeverity
        }, dashboard.Charts.Select(c => c.Title));
        Assert.True(dashboard.CanStepCharts);
        Assert.Equal(DashboardCharts.ByModality, dashboard.ChartTitle);
        Assert.Equal("1 of 5", dashboard.ChartPosition);
        Assert.True(dashboard.IsPieChart);
        Assert.Equal(2, dashboard.ChartLegend.Count);
        Assert.Equal(dashboard.ChartLegend, dashboard.ModalityBreakdown);
        Assert.All(dashboard.ChartSeries, s => Assert.IsType<PieSeries<int>>(s));

        dashboard.NextChartCommand.Execute(null);
        Assert.Equal(DashboardCharts.ByWorkState, dashboard.ChartTitle);
        Assert.Equal("2 of 5", dashboard.ChartPosition);
        Assert.Equal(2, dashboard.ChartLegend.Sum(s => s.Count));

        dashboard.NextChartCommand.Execute(null);
        Assert.Equal(DashboardCharts.TestsPerMonth, dashboard.ChartTitle);
        Assert.True(dashboard.IsColumnChart);
        Assert.False(dashboard.IsPieChart);
        Assert.Empty(dashboard.ChartLegend);
        Assert.Single(dashboard.ChartSeries);
        Assert.Equal(12, Assert.Single(dashboard.ChartXAxes).Labels!.Count);
        Assert.Equal(1, dashboard.Charts[2].Values[^1].Count);                              // this month's test; the one 14 months ago is out of range

        dashboard.NextChartCommand.Execute(null);
        Assert.Equal(DashboardCharts.OverdueBySite, dashboard.ChartTitle);
        Assert.Equal(new ChartValue("Chart Site", 1), Assert.Single(dashboard.Charts[3].Values));

        dashboard.NextChartCommand.Execute(null);
        Assert.Equal(DashboardCharts.FollowUpsBySeverity, dashboard.ChartTitle);
        Assert.False(dashboard.HasChartData);                                               // nothing open: the empty text is shown
        Assert.False(dashboard.IsPieChart);
        Assert.Equal("No open follow-ups", dashboard.ChartEmptyText);

        dashboard.NextChartCommand.Execute(null);                                           // round to the first
        Assert.Equal(DashboardCharts.ByModality, dashboard.ChartTitle);
        dashboard.PreviousChartCommand.Execute(null);                                       // and back to the last
        Assert.Equal(DashboardCharts.FollowUpsBySeverity, dashboard.ChartTitle);

        // A reload keeps the chart the user was looking at.
        dashboard.RefreshCommand.Execute(null);
        Assert.Equal(DashboardCharts.FollowUpsBySeverity, dashboard.ChartTitle);
        Assert.Equal(2, dashboard.ModalityBreakdown.Count);
    }
}
