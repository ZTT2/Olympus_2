using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiveChartsCore.SkiaSharpView;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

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

    [Theory]
    [InlineData(DueState.UpToDate, false, false, false, WorkState.AwaitingRetest)]
    [InlineData(DueState.Overdue, false, false, false, WorkState.AwaitingRetest)]
    [InlineData(DueState.Overdue, false, false, true, WorkState.Scheduled)]                 // a booked retest (calendar task) is Scheduled
    [InlineData(DueState.Overdue, true, false, true, WorkState.BeingTested)]                // a draft wins
    [InlineData(DueState.UpToDate, false, true, false, WorkState.ReportBeingFinalized)]     // so does a report waiting for its signature
    public void A_failed_signed_session_without_a_retest_is_awaiting_retest(DueState due, bool draft, bool unsigned, bool task, WorkState expected)
    {
        var state = UnitWork.Of(due, new SessionProgress(draft, unsigned, LatestSignedFailedWithoutRetest: true), task);
        Assert.Equal(expected, state);
        Assert.Equal("Awaiting retest", UnitWork.Text(WorkState.AwaitingRetest));
        Assert.False(UnitWork.IsInProgress(WorkState.AwaitingRetest));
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

        var failed = Add("SN-FAILED");
        var retested = Add("SN-RETESTED");
        var failedSession = TestingTestData.CompleteSession(failed, today.AddMonths(-2), scale: 3.0);
        Assert.Equal(TestStatus.Fail, failedSession.OverallResult);
        TestManager.Sign(failedSession.Id!.Value, "Tester", "PhD");
        var original = TestingTestData.CompleteSession(retested, today.AddMonths(-2), scale: 3.0);
        TestManager.Sign(original.Id!.Value, "Tester", "PhD");
        var retest = TestingTestData.CompleteSession(retested, today.AddMonths(-1));
        retest.RetestOfSessionId = original.Id;
        TestManager.SaveSession(retest);
        TestManager.Sign(retest.Id!.Value, "Tester", "PhD");

        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var dashboard = new DashboardViewModel();
        var due = dashboard.DueUnits.Single(i => i.Unit.SerialNumber == "SN-SCHEDULED");
        var admin = GlobalConfig.currentUser!;
        CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = due.TaskName, StartAt = DateTime.Today, EndAt = DateTime.Today.AddDays(1),
            AssignedUserId = admin.UserId!.Value, AssignedUserName = admin.DisplayName
        }, [], [], admin);

        var units = EquipmentManager.GetUnits();
        var schedule = TestSchedule.GetSchedule(units, EquipmentManager.GetSites(), today);
        var states = UnitWork.For(schedule);
        WorkState Of(Units unit) => states[units.Single(u => u.SerialNumber == unit.SerialNumber).id!.Value];

        Assert.Equal(WorkState.Overdue, Of(never));
        Assert.Equal(WorkState.Done, Of(signed));
        Assert.Equal(WorkState.ReportBeingFinalized, Of(unsigned));
        Assert.Equal(WorkState.BeingTested, Of(draft));
        Assert.Equal(WorkState.Scheduled, Of(scheduled));
        Assert.Equal(WorkState.AwaitingRetest, Of(failed));
        Assert.Equal(WorkState.Done, Of(retested));                                             // the retest clears it
        Assert.Equal(units.Count, states.Count);

        var progress = UnitWork.SessionProgressByUnit();
        Assert.False(progress.ContainsKey(never.id!.Value));
        Assert.Equal(new SessionProgress(HasDraft: true, LatestIsCompleteUnsigned: false), progress[draft.id!.Value]);
        Assert.Contains(schedule.Single(i => i.Unit.SerialNumber == "SN-SCHEDULED").TaskName, UnitWork.OpenTaskNames());

        // The same picture on the chart.
        dashboard.RefreshCommand.Execute(null);
        var chart = dashboard.Charts.Charts.Single(c => c.Title == DashboardCharts.ByWorkState);
        Assert.Equal(new[] { ("Done", 2), ("Overdue", 1), ("Awaiting retest", 1), ("Scheduled", 1), ("Being tested", 1), ("Report being finalized", 1) },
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
        // Up to 3 days ago but still this month (on the 1st to 3rd, "3 days ago" is last month and leaves Tests per month empty).
        TestingTestData.CompleteSession(tested, DateTime.Today.AddDays(-Math.Min(3, DateTime.Today.Day - 1)));
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

        var dashboard = new DashboardViewModel();

        Assert.Equal(DashboardChartTitles, dashboard.Charts.Charts.Select(c => c.Title));
        Assert.True(dashboard.Charts.Charts.Count >= 20);
        Assert.True(dashboard.Charts.CanStep);
        Assert.Equal(DashboardCharts.ByModality, dashboard.Charts.Title);
        Assert.Equal($"1 of {dashboard.Charts.Charts.Count}", dashboard.Charts.Position);
        Assert.Equal("All units", dashboard.Charts.Note);
        Assert.True(dashboard.Charts.IsPie);
        Assert.Equal(2, dashboard.Charts.Legend.Count);
        Assert.Equal(dashboard.Charts.Legend, dashboard.ModalityBreakdown);
        Assert.All(dashboard.Charts.Series, s => Assert.IsType<PieSeries<int>>(s));

        dashboard.Charts.NextCommand.Execute(null);
        Assert.Equal(DashboardCharts.BySite, dashboard.Charts.Title);
        Assert.Equal($"2 of {dashboard.Charts.Charts.Count}", dashboard.Charts.Position);

        // A row chart: one row series, the site names on the vertical axis.
        Assert.True(dashboard.Charts.IsAxes);
        Assert.IsType<RowSeries<double?>>(Assert.Single(dashboard.Charts.Series));
        Assert.Equal(new[] { "Chart Site" }, Assert.Single(dashboard.Charts.YAxes).Labels);

        Show(dashboard, DashboardCharts.ByWorkState);
        Assert.Equal(2, dashboard.Charts.Legend.Sum(s => s.Count));

        Show(dashboard, DashboardCharts.TestsPerMonth);
        Assert.True(dashboard.Charts.IsAxes);
        Assert.False(dashboard.Charts.IsPie);
        Assert.Empty(dashboard.Charts.Legend);
        Assert.IsType<ColumnSeries<double?>>(Assert.Single(dashboard.Charts.Series));
        Assert.Equal(12, Assert.Single(dashboard.Charts.XAxes).Labels!.Count);
        Assert.Equal(1, Chart(dashboard, DashboardCharts.TestsPerMonth).Values[^1].Count);   // this month's test; the one 14 months ago is out of range

        Show(dashboard, DashboardCharts.OverdueBySite);
        Assert.Equal(new ChartValue("Chart Site", 1), Assert.Single(Chart(dashboard, DashboardCharts.OverdueBySite).Values));

        Assert.Equal(new[] { 1, 0, 1, 0, 0, 0 },                                            // 3 days and 14 months ago
            Chart(dashboard, DashboardCharts.SinceLastTest).Values.Select(v => v.Count));

        Show(dashboard, DashboardCharts.FollowUpsBySeverity);
        Assert.False(dashboard.Charts.HasData);                                               // nothing open: the empty text is shown
        Assert.False(dashboard.Charts.IsPie);
        Assert.False(dashboard.Charts.IsAxes);
        Assert.Equal("No open follow-ups", dashboard.Charts.EmptyText);

        // Areas with no records yet show their empty text, not an error.
        Show(dashboard, DashboardCharts.DoseReportsByExamType);
        Assert.False(dashboard.Charts.HasData);
        Show(dashboard, DashboardCharts.QcPerWeek);
        Assert.False(dashboard.Charts.HasData);

        dashboard.Charts.GoToCommand.Execute(dashboard.Charts.Charts.Count - 1);                      // the last dot
        var last = dashboard.Charts.Charts[^1].Title;
        Assert.Equal(last, dashboard.Charts.Title);
        dashboard.Charts.NextCommand.Execute(null);                                           // round to the first
        Assert.Equal(DashboardCharts.ByModality, dashboard.Charts.Title);
        dashboard.Charts.PreviousCommand.Execute(null);                                       // and back to the last
        Assert.Equal(last, dashboard.Charts.Title);
        dashboard.Charts.GoToCommand.Execute(dashboard.Charts.Charts.Count);                          // out of range: nothing changes
        Assert.Equal(last, dashboard.Charts.Title);

        // The "Go to chart" dropdown lists every title in carousel order (the view test below picks one).
        Assert.Equal(DashboardChartTitles, dashboard.Charts.Titles);

        // A reload keeps the chart the user was looking at, and the dropdown's items.
        var titles = dashboard.Charts.Titles;
        dashboard.RefreshCommand.Execute(null);
        Assert.Equal(last, dashboard.Charts.Title);
        Assert.Same(titles, dashboard.Charts.Titles);
        Assert.Equal(2, dashboard.ModalityBreakdown.Count);
    }

    private static readonly string[] DashboardChartTitles =
    {
        DashboardCharts.ByModality, DashboardCharts.BySite, DashboardCharts.ByMake, DashboardCharts.ByPrimaryPhysicist,
        DashboardCharts.ByWorkState, DashboardCharts.ByDueState, DashboardCharts.OverdueBySite, DashboardCharts.OverdueByModality,
        DashboardCharts.DuePerMonth, DashboardCharts.SinceLastTest, DashboardCharts.DueIn90ByPhysicist,
        DashboardCharts.TestsPerMonth, DashboardCharts.SessionsByOverallResult, DashboardCharts.SessionsByPhysicist,
        DashboardCharts.SessionsByModality, DashboardCharts.FailedResultsPerMonth, DashboardCharts.MostFailedTests,
        DashboardCharts.TurnaroundPerMonth, DashboardCharts.TurnaroundByPhysicist, DashboardCharts.TurnaroundBySite,
        DashboardCharts.FollowUpsBySeverity, DashboardCharts.FollowUpsPerMonth, DashboardCharts.FollowUpsByAge,
        DashboardCharts.QcByResult, DashboardCharts.QcPerWeek,
        DashboardCharts.InstrumentsByCalibrationState, DashboardCharts.InstrumentsByCategory,
        DashboardCharts.DesignsByStatus, DashboardCharts.VerificationsByResult, DashboardCharts.DoseReportsPerMonth,
        DashboardCharts.DoseReportsByExamType
    };

    [AvaloniaFact]
    public void The_go_to_chart_dropdown_opens_the_chart_picked_and_goes_back_to_its_placeholder()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        TestingTestData.AddUnit(TestingTestData.AddSite("Dropdown Site"), Modalities.CT, "GE", "Revolution", "SN-D", null);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var dashboard = new DashboardViewModel();
        var window = new Avalonia.Controls.Window { Width = 1600, Height = 1000, Content = new DashboardView { DataContext = dashboard } };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            // Every chart is in the flyout of the Charts button (Units by modality panel).
            var chartsButton = window.GetVisualDescendants().OfType<Button>()
                .Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Charts");
            chartsButton.Flyout!.ShowAt(chartsButton);
            Dispatcher.UIThread.RunJobs();
            var flyout = (Control)((Flyout)chartsButton.Flyout).Content!;
            var dropdown = flyout.GetVisualDescendants().OfType<ComboBox>().Single(c => c.PlaceholderText == "Go to chart");
            Assert.Equal(dashboard.Charts.Charts.Count, dropdown.ItemCount);
            Assert.Equal(-1, dropdown.SelectedIndex);

            dropdown.SelectedIndex = 4;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(dashboard.Charts.Charts[4].Title, dashboard.Charts.Title);
            Assert.Equal(-1, dropdown.SelectedIndex);                                       // the placeholder again, not a second title
        }
        finally
        {
            window.Close();
        }
    }
    private static DashboardChart Chart(DashboardViewModel dashboard, string title) => dashboard.Charts.Charts.Single(c => c.Title == title);

    private static void Show(DashboardViewModel dashboard, string title)
    {
        dashboard.Charts.GoToCommand.Execute(dashboard.Charts.Charts.ToList().FindIndex(c => c.Title == title));
        Assert.Equal(title, dashboard.Charts.Title);
    }

    [Fact]
    public void The_new_dashboard_charts_group_and_order_their_values()
    {
        var today = new DateTime(2026, 11, 11);

        var sites = DashboardCharts.UnitsBySite(Enumerable.Range(0, 14).Select(i => i < 4 ? "Big Site" : "Site " + i).Append(null));
        Assert.Equal(DashboardChartKind.Rows, sites.Kind);
        Assert.Equal(DashboardCharts.MaxRows, sites.Values.Count);                           // 12 groups: the 9 largest and Other
        Assert.Equal(new ChartValue("Big Site", 4), sites.Values[0]);
        Assert.Equal("Other", sites.Values[^1].Name);
        Assert.Equal(15, sites.Values.Sum(v => v.Count));

        var makes = DashboardCharts.Makes(new[] { "GE", "ge", " ", null, "Siemens" });
        Assert.Contains(new ChartValue("GE", 2), makes.Values);                               // names group without case
        Assert.Contains(new ChartValue("Make not recorded", 2), makes.Values);

        var due = DashboardCharts.DueStates(new[] { DueState.UpToDate, DueState.Overdue, DueState.NotScheduled, DueState.Overdue });
        Assert.Equal(new[] { "Overdue", "Up to date", "Not scheduled" }, due.Values.Select(v => v.Name));

        var dueMonths = DashboardCharts.DueMonths(new DateTime?[] { today.AddDays(5), today.AddMonths(2), today.AddDays(-1), null }, today);
        Assert.Equal(12, dueMonths.Values.Count);
        Assert.Equal(1, dueMonths.Values[0].Count);                                          // this month; yesterday's is overdue, not due
        Assert.Equal(1, dueMonths.Values[2].Count);

        Assert.Equal(0, DashboardCharts.SinceLastTestGroup(today.AddMonths(-5), today));
        Assert.Equal(1, DashboardCharts.SinceLastTestGroup(today.AddMonths(-6), today));
        Assert.Equal(4, DashboardCharts.SinceLastTestGroup(today.AddYears(-3), today));
        Assert.Equal(5, DashboardCharts.SinceLastTestGroup(null, today));

        var results = DashboardCharts.OverallResults(new[] { TestStatus.Incomplete, TestStatus.Fail, TestStatus.Pass, TestStatus.Pass });
        Assert.Equal(new[] { TestStatus.Pass, TestStatus.Fail, TestStatus.Incomplete }, results.Values.Select(v => v.Name));

        var failed = DashboardCharts.FailedPerMonth(new Dictionary<string, int> { ["2026-10"] = 3 }, today);
        Assert.Equal(DashboardChartKind.Line, failed.Kind);
        Assert.Equal(3, failed.Values[^2].Count);

        var ages = DashboardCharts.FollowUpAges(new[] { today, today.AddDays(-30), today.AddDays(-200), today.AddDays(-29) }, today);
        Assert.Equal(new[] { 2, 1, 0, 1 }, ages.Values.Select(v => v.Count));

        var weeks = DashboardCharts.QcWeeks(new[] { today, today.AddDays(-1), today.AddDays(-7 * 12) }, today);   // Wednesday, Tuesday, too old
        Assert.Equal(DashboardCharts.Weeks, weeks.Values.Count);
        Assert.Equal(2, weeks.Values[^1].Count);
        Assert.Equal(2, weeks.Values.Sum(v => v.Count));
        Assert.Equal(new DateTime(2026, 11, 9), DashboardCharts.WeekStart(today));

        var calibration = DashboardCharts.CalibrationStates(new[] { CalibrationState.Current, CalibrationState.Expired, CalibrationState.Current });
        Assert.Equal(new[] { new ChartValue("Expired", 1), new ChartValue("Current", 2) }, calibration.Values);

        var verifications = DashboardCharts.VerificationResults(new[] { new ChartValue("Fail", 1), new ChartValue("Pass", 4), new ChartValue("", 2) });
        Assert.Equal(new[] { "Pass", "Fail", "Not recorded" }, verifications.Values.Select(v => v.Name));
    }

    [Fact]
    public void The_failed_results_charts_leave_out_rows_kept_for_tests_the_rules_leave_out()
    {
        // D139: a row kept for a left-out test stays in the record but is not a failed result.
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestManager.GetSession(TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1)).Id!.Value)!;
        session.Results[0].Status = TestStatus.Fail;
        session.Results[0].LeftOutByRules = true;
        session.Results[1].Status = TestStatus.Fail;
        TestManager.SaveSession(session);

        var charts = DashboardCharts.Load(new[] { unit }, new[] { site }, new DateTime(2026, 3, 15));

        Assert.Equal(1, charts.Single(c => c.Title == DashboardCharts.FailedResultsPerMonth).Values.Sum(v => v.Count));
        Assert.Equal(new[] { new ChartValue(session.Results[1].TestName, 1) },
            charts.Single(c => c.Title == DashboardCharts.MostFailedTests).Values);
    }
}
