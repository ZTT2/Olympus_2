using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The to-do-first Dashboard (approved sample B): four attention tiles (overdue, due soon, open follow-ups, calibration
/// expired) that filter one worklist with one labelled action per row, and the Today panel's Day / Week / Month zoom
/// (Week by default).
/// </summary>
public class DashboardRedesignTests
{
    private static void SignInAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    private static void AddInstrument(string name, DateTime? due, string serial) =>
        InstrumentManager.Save(new TestInstrument
        {
            Name = name, Category = TestInstrument.Categories[0], Make = "RaySafe", Model = "X2", SerialNumber = serial,
            CalibrationDate = due?.AddYears(-1), CalibrationDue = due
        });

    /// <summary>
    /// Two overdue units (one never tested), one due soon, one up to date; one expired calibration, two due (one soon,
    /// one not recorded) and one current; two open follow-ups on the up-to-date unit, one of them reported to the site.
    /// </summary>
    private static void Seed()
    {
        var today = DateTime.Today;
        var site = TestingTestData.AddSite("Tile Site");
        TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-NEVER", null);
        var late = TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-LATE", null);
        var soon = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-SOON", null);
        var fine = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-FINE", null);
        TestingTestData.CompleteSession(late, today.AddMonths(-14));
        TestingTestData.CompleteSession(soon, today.AddMonths(-12).AddDays(5));
        var session = TestingTestData.CompleteSession(fine, today.AddDays(-3));
        session.Results[0].Status = TestStatus.Fail;
        session.Results[1].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, DateTime.UtcNow);
        var told = TestIssues.Get().First();
        TestIssues.Update(told.Id, told.Severity, told.Responsible, today);

        AddInstrument("Expired meter", today.AddDays(-3), "C-1");
        AddInstrument("Soon meter", today.AddDays(10), "C-2");
        AddInstrument("Unrecorded phantom", null, "C-3");
        AddInstrument("Current meter", today.AddYears(1), "C-4");
    }

    [AvaloniaFact]
    public void The_tiles_count_what_the_due_state_and_the_calibration_list_count()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            Seed();
            var dashboard = new DashboardViewModel();

            // The same numbers the Due State card showed, and the calibration list split by state.
            Assert.Equal(2, dashboard.OverdueCount);
            Assert.Equal(1, dashboard.DueSoonCount);
            Assert.Equal(dashboard.OverdueCount, dashboard.OverdueTile.Count);
            Assert.Equal(dashboard.DueSoonCount, dashboard.DueSoonTile.Count);
            Assert.Equal(dashboard.DueCalibrations.Count(c => c.IsExpired), dashboard.CalibrationExpiredTile.Count);
            Assert.Equal(dashboard.DueCalibrations.Count(c => !c.IsExpired), dashboard.CalibrationDueTile.Count);
            Assert.Equal(1, dashboard.CalibrationExpiredTile.Count);
            Assert.Equal(2, dashboard.CalibrationDueTile.Count);
            Assert.Equal(1, dashboard.UpToDateCount);

            // The page shows four tiles, in the sample's order; Calibration due is no longer one of them.
            Assert.Equal(new[] { dashboard.OverdueTile, dashboard.DueSoonTile, dashboard.FollowUpsTile, dashboard.CalibrationExpiredTile },
                dashboard.Tiles);
            Assert.DoesNotContain(dashboard.CalibrationDueTile, dashboard.Tiles);

            // Unfiltered, the worklist holds every unit due, every calibration due and every open follow-up, once each.
            Assert.Null(dashboard.ActiveFilter);
            Assert.Equal(dashboard.DueUnits.Count + dashboard.DueCalibrations.Count + dashboard.OpenFollowUpCount,
                dashboard.WorklistGroups.SelectMany(g => g.Items).Count());
            Assert.Equal(dashboard.Tiles.Sum(t => t.Count) + dashboard.CalibrationDueTile.Count, dashboard.WorklistGroups.SelectMany(g => g.Items).Count());
            Assert.Equal(new[] { AttentionKind.Overdue, AttentionKind.DueSoon, AttentionKind.CalibrationExpired, AttentionKind.FollowUp },
                dashboard.WorklistGroups.Select(g => g.Kind));
            Assert.Equal(new[] { "Overdue for testing (2)", "Due soon (1)", "Test equipment calibration (3)", "Follow-ups (2)" },
                dashboard.WorklistGroups.Select(g => g.Header));
            Assert.Equal("Needs attention", dashboard.WorklistTitle);
            Assert.Equal("Units, calibrations, follow-ups and site documents in one list", dashboard.WorklistHint);

            // Calibrations due soon or not recorded stay in the calibration group, under the expired one.
            var calibrations = dashboard.WorklistGroups.Single(g => g.Kind == AttentionKind.CalibrationExpired).Items;
            Assert.Equal(dashboard.DueCalibrations.Count, calibrations.Count);
            Assert.Equal(AttentionKind.CalibrationExpired, calibrations[0].Kind);
            Assert.Equal(2, calibrations.Count(i => i.Kind == AttentionKind.CalibrationDue));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_tile_filters_the_worklist_to_exactly_its_items_and_a_second_click_clears_it()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            Seed();
            var dashboard = new DashboardViewModel();

            dashboard.ToggleFilterCommand.Execute(dashboard.OverdueTile);
            Assert.True(dashboard.IsFiltered);
            Assert.True(dashboard.OverdueTile.IsActive);
            Assert.False(dashboard.DueSoonTile.IsActive);
            var group = Assert.Single(dashboard.WorklistGroups);
            Assert.Equal(AttentionKind.Overdue, group.Kind);
            Assert.Equal(dashboard.OverdueTile.GroupTitle, dashboard.WorklistTitle);
            Assert.Equal(dashboard.DueUnits.Where(u => u.IsOverdue), dashboard.WorklistGroups.SelectMany(g => g.Items).Select(i => i.Unit));
            Assert.Equal(dashboard.OverdueTile.Count, dashboard.WorklistGroups.SelectMany(g => g.Items).Count());

            dashboard.ToggleFilterCommand.Execute(dashboard.DueSoonTile);                  // another tile: switches
            Assert.Equal(dashboard.DueUnits.Where(u => u.IsDueSoon), dashboard.WorklistGroups.SelectMany(g => g.Items).Select(i => i.Unit));
            Assert.False(dashboard.OverdueTile.IsActive);

            dashboard.ToggleFilterCommand.Execute(dashboard.CalibrationExpiredTile);
            Assert.Equal(dashboard.DueCalibrations.Where(c => c.IsExpired), dashboard.WorklistGroups.SelectMany(g => g.Items).Select(i => i.Calibration));
            Assert.All(dashboard.WorklistGroups.SelectMany(g => g.Items), i => Assert.False(i.CanSchedule));

            Assert.Equal("Test equipment calibration", dashboard.WorklistTitle);

            dashboard.ToggleFilterCommand.Execute(dashboard.FollowUpsTile);
            Assert.Equal(AttentionKind.FollowUp, Assert.Single(dashboard.WorklistGroups).Kind);
            Assert.Equal(dashboard.FollowUpsTile.Count, dashboard.WorklistGroups.SelectMany(g => g.Items).Count());
            Assert.All(dashboard.WorklistGroups.SelectMany(g => g.Items), i => Assert.NotNull(i.FollowUp));

            dashboard.ToggleFilterCommand.Execute(dashboard.CalibrationDueTile);           // kept off the page, still filters
            Assert.Equal(dashboard.DueCalibrations.Where(c => !c.IsExpired), dashboard.WorklistGroups.SelectMany(g => g.Items).Select(i => i.Calibration));

            dashboard.ToggleFilterCommand.Execute(dashboard.CalibrationDueTile);           // the same tile again: everything
            Assert.Null(dashboard.ActiveFilter);
            Assert.All(dashboard.Tiles, t => Assert.False(t.IsActive));
            Assert.Equal(4, dashboard.WorklistGroups.Count);

            dashboard.ToggleFilterCommand.Execute(dashboard.OverdueTile);
            dashboard.ClearFilterCommand.Execute(null);                                    // "Show all"
            Assert.Null(dashboard.ActiveFilter);

            // A reload keeps the filter.
            dashboard.ToggleFilterCommand.Execute(dashboard.DueSoonTile);
            dashboard.RefreshCommand.Execute(null);
            Assert.Equal(AttentionKind.DueSoon, Assert.Single(dashboard.WorklistGroups).Kind);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_worklist_unit_row_adds_its_test_to_the_schedule_through_the_task_dialog()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            Seed();
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);
            dashboard.ToggleFilterCommand.Execute(dashboard.DueSoonTile);
            var row = Assert.Single(dashboard.WorklistGroups.SelectMany(g => g.Items));
            Assert.True(row.CanSchedule);

            var unit = row.Unit!;
            dashboard.ScheduleDueTestCommand.Execute(unit);
            var editor = ScheduleDialogs.Editor(host);
            Assert.NotNull(editor);
            Assert.False(TestSchedule.HasOpenTask(unit.TaskName));          // nothing is saved until Add task

            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(TestSchedule.HasOpenTask(unit.TaskName));
            Assert.Contains(dashboard.TasksForSelectedDate, t => t.Name == unit.TaskName);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void With_nothing_due_the_worklist_is_empty_and_a_filter_says_its_group_is_empty()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            var dashboard = new DashboardViewModel();
            Assert.False(dashboard.HasWorklistItems);
            Assert.Equal("Nothing needs attention", dashboard.WorklistEmptyTitle);
            Assert.All(dashboard.Tiles, t => Assert.Equal(0, t.Count));

            dashboard.ToggleFilterCommand.Execute(dashboard.OverdueTile);
            Assert.False(dashboard.HasWorklistItems);
            Assert.Equal("Nothing in this group", dashboard.WorklistEmptyTitle);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    private static void AddTask(User assignee, DateTime start, DateTime end, string name) =>
        CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = name, StartAt = start, EndAt = end, AssignedUserId = assignee.UserId!.Value
        }, [], [], assignee);

    [AvaloniaFact]
    public void Day_zoom_shows_the_one_day_and_steps_a_day_at_a_time()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            var admin = GlobalConfig.currentUser!;
            var day = new DateTime(2026, 11, 18);
            AddTask(admin, day.AddHours(9), day.AddHours(10), "Wednesday QC");
            AddTask(admin, day.AddDays(1).AddHours(9), day.AddDays(1).AddHours(10), "Thursday survey");
            AddTask(admin, day.AddDays(1), day.AddDays(2), "Thursday all day");
            var dashboard = new DashboardViewModel { SelectedDate = day };

            dashboard.SetZoomCommand.Execute(CalendarZoom.Day);
            Assert.True(dashboard.IsDayZoom);
            Assert.False(dashboard.IsMonthZoom);
            Assert.Equal(new[] { "Wednesday QC" }, dashboard.TasksForSelectedDate.Select(t => t.Name));
            Assert.Equal(dashboard.TaskSummary, dashboard.PeriodSummary);
            Assert.Equal("Next day", dashboard.NextPeriodTip);

            dashboard.NextPeriodCommand.Execute(null);
            Assert.Equal(day.AddDays(1), dashboard.SelectedDate);
            Assert.Equal(new[] { "Thursday all day", "Thursday survey" }, dashboard.TasksForSelectedDate.Select(t => t.Name).Order());
            Assert.Equal("2 tasks", dashboard.PeriodSummary);

            dashboard.PreviousPeriodCommand.Execute(null);
            dashboard.PreviousPeriodCommand.Execute(null);
            Assert.Equal(day.AddDays(-1), dashboard.SelectedDate);
            Assert.Empty(dashboard.TasksForSelectedDate);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Week_zoom_counts_only_the_selected_weeks_tasks_and_steps_a_week_at_a_time()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            var admin = GlobalConfig.currentUser!;
            var wednesday = new DateTime(2026, 11, 18);                                    // week of Sun 15 - Sat 21 Nov
            AddTask(admin, new DateTime(2026, 11, 16, 9, 0, 0), new DateTime(2026, 11, 16, 10, 0, 0), "Monday");
            AddTask(admin, new DateTime(2026, 11, 21, 9, 0, 0), new DateTime(2026, 11, 21, 10, 0, 0), "Saturday");
            AddTask(admin, new DateTime(2026, 11, 22, 9, 0, 0), new DateTime(2026, 11, 22, 10, 0, 0), "Next Sunday");
            AddTask(admin, new DateTime(2026, 11, 14, 9, 0, 0), new DateTime(2026, 11, 14, 10, 0, 0), "Last Saturday");
            var dashboard = new DashboardViewModel { SelectedDate = wednesday };

            dashboard.SetZoomCommand.Execute(CalendarZoom.Week);
            Assert.True(dashboard.IsWeekZoom);
            Assert.Equal(new DateTime(2026, 11, 15), dashboard.WeekStart);
            Assert.Equal(Enumerable.Range(15, 7).Select(d => new DateTime(2026, 11, d)), dashboard.WeekDays.Select(c => c.Date));
            Assert.Equal(new[] { 0, 1, 0, 0, 0, 0, 1 }, dashboard.WeekDays.Select(c => c.TaskCount));
            Assert.Equal(2, dashboard.WeekTaskCount);
            Assert.Equal("Tasks on 2 days this week", dashboard.PeriodSummary);
            Assert.True(Assert.Single(dashboard.WeekDays, c => c.IsSelected).Date == wednesday);

            // Picking a day of the strip shows its tasks.
            dashboard.SelectDayCommand.Execute(dashboard.WeekDays[1]);
            Assert.Equal(new[] { "Monday" }, dashboard.TasksForSelectedDate.Select(t => t.Name));
            Assert.Equal(new DateTime(2026, 11, 16), Assert.Single(dashboard.WeekDays, c => c.IsSelected).Date);

            dashboard.NextPeriodCommand.Execute(null);
            Assert.Equal(new DateTime(2026, 11, 23), dashboard.SelectedDate);
            Assert.Equal(new DateTime(2026, 11, 22), dashboard.WeekDays[0].Date);
            Assert.Equal(1, dashboard.WeekDays[0].TaskCount);
            Assert.Equal(1, dashboard.WeekTaskCount);

            dashboard.PreviousPeriodCommand.Execute(null);
            dashboard.PreviousPeriodCommand.Execute(null);
            Assert.Equal(new DateTime(2026, 11, 8), dashboard.WeekStart);
            Assert.Equal(1, dashboard.WeekDays.Single(c => c.Date == new DateTime(2026, 11, 14)).TaskCount);

            // Back to Month: today's behaviour, on the selected day's month.
            dashboard.SetZoomCommand.Execute(CalendarZoom.Month);
            Assert.True(dashboard.IsMonthZoom);
            Assert.Equal(42, dashboard.CalendarDays.Count);
            Assert.Equal(new DateTime(2026, 11, 1), dashboard.DisplayMonth);
            Assert.Equal(dashboard.MonthSummary, dashboard.PeriodSummary);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_follow_ups_tile_counts_what_the_follow_ups_page_counts()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            Seed();
            var dashboard = new DashboardViewModel();
            var followUps = new FollowUpsViewModel();

            Assert.Equal(2, dashboard.FollowUpsTile.Count);
            Assert.Equal(TestIssues.Get().Count, dashboard.FollowUpsTile.Count);
            Assert.StartsWith($"{dashboard.FollowUpsTile.Count} open", followUps.Summary);
            Assert.Equal("1 not yet reported to the site", dashboard.FollowUpsTile.Hint);
            Assert.EndsWith(dashboard.FollowUpsTile.Hint, followUps.Summary);
            Assert.True(dashboard.FollowUpsTile.IsWarning);                                // warning colour, not error
            Assert.True(dashboard.OverdueTile.IsUrgent);
            Assert.True(dashboard.CalibrationExpiredTile.IsUrgent);
            Assert.True(dashboard.DueSoonTile.IsWarning);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Each_kind_of_row_has_its_one_labelled_action()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            Seed();
            var dashboard = new DashboardViewModel();
            var (window, host) = ScheduleDialogs.Show(dashboard);
            var opened = new List<DashboardDestination>();
            dashboard.OpenRequested += opened.Add;
            WorkItem Row(AttentionKind kind) => dashboard.WorklistGroups.SelectMany(g => g.Items).First(i => i.Kind == kind);

            // Overdue: Start test asks for the testing dialog on a new test of the unit, over its Test Results tab.
            var overdue = Row(AttentionKind.Overdue);
            Assert.Equal(WorkAction.StartTest, overdue.Action);
            Assert.Equal("Start test", overdue.ActionLabel);
            Assert.True(overdue.HasScheduleShortcut);
            dashboard.RunWorkActionCommand.Execute(overdue);
            var unitDestination = Assert.Single(opened);
            Assert.Equal(new DashboardDestination(ApplicationPageNames.EquipmentManager, overdue.Unit!.Unit.SiteID, overdue.Unit.Unit.id,
                DashboardDestination.TestResultsTab, StartsNewTest: true), unitDestination);
            Assert.False(TestSchedule.HasOpenTask(overdue.Unit.TaskName));

            // Due soon: Schedule opens the New task dialog for the test (nothing is added yet) and stays on the Dashboard.
            var soon = Row(AttentionKind.DueSoon);
            Assert.Equal("Schedule", soon.ActionLabel);
            Assert.False(soon.HasScheduleShortcut);
            dashboard.RunWorkActionCommand.Execute(soon);
            Assert.NotNull(ScheduleDialogs.Editor(host));
            Assert.False(TestSchedule.HasOpenTask(soon.Unit!.TaskName));
            Assert.Single(opened);
            window.Close();

            // Calibrations (expired or due) open Test Equipment; follow-ups open Follow-ups.
            foreach (var (kind, page) in new[]
                     {
                         (AttentionKind.CalibrationExpired, ApplicationPageNames.TestEquipment),
                         (AttentionKind.CalibrationDue, ApplicationPageNames.TestEquipment),
                         (AttentionKind.FollowUp, ApplicationPageNames.FollowUps)
                     })
            {
                var row = Row(kind);
                Assert.Equal("Open", row.ActionLabel);
                Assert.False(row.CanSchedule);
                opened.Clear();
                dashboard.RunWorkActionCommand.Execute(row);
                Assert.Equal(new DashboardDestination(page), Assert.Single(opened));
            }

            var followUp = Row(AttentionKind.FollowUp);
            Assert.Equal("Follow-up open", followUp.StateText);
            Assert.StartsWith("Siemens Ysio · ", followUp.Detail);                         // the unit, then how long it has been open
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_today_panel_opens_on_the_week_strip()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            var dashboard = new DashboardViewModel();
            Assert.Equal(CalendarZoom.Week, dashboard.Zoom);
            Assert.True(dashboard.IsWeekZoom);
            Assert.Equal(7, dashboard.WeekDays.Count);
            Assert.True(Assert.Single(dashboard.WeekDays, c => c.IsSelected).IsToday);
            Assert.Equal("Today", dashboard.ScheduleTitle);

            dashboard.SelectDayCommand.Execute(dashboard.WeekDays.First(c => !c.IsToday));
            Assert.Equal("Schedule", dashboard.ScheduleTitle);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_page_shows_four_tiles_the_zoom_switch_the_charts_button_and_last_updated_once()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        Window? window = null;
        try
        {
            Seed();
            var dashboard = new DashboardViewModel();
            window = new Window { Width = 1600, Height = 1000, Content = new DashboardView { DataContext = dashboard } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var tiles = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("AttentionTile")).ToList();
            Assert.Equal(4, tiles.Count);
            tiles[0].Command!.Execute(tiles[0].CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(AttentionKind.Overdue, dashboard.ActiveFilter);
            Assert.Contains("Active", tiles[0].Classes);
            dashboard.ClearFilterCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            // One labelled action per row.
            var actions = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("WorkAction"))
                .Select(b => b.Content as string).ToList();
            Assert.Equal(dashboard.WorklistGroups.SelectMany(g => g.Items).Select(i => i.ActionLabel), actions);

            var segments = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("Segment"))
                .Select(b => b.Content as string).ToList();
            Assert.Equal(new[] { "Day", "Week", "Month" }, segments);

            // No pie chart and no Charts panel on the page: every chart is reachable through the Charts button's flyout.
            Assert.Empty(window.GetVisualDescendants().OfType<LiveChartsCore.SkiaSharpView.Avalonia.PieChart>());
            Assert.Empty(window.GetVisualDescendants().OfType<Expander>());
            var chartsButton = window.GetVisualDescendants().OfType<Button>()
                .Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Charts");
            chartsButton.Flyout!.ShowAt(chartsButton);
            Dispatcher.UIThread.RunJobs();
            var flyout = (Control)((Flyout)chartsButton.Flyout).Content!;
            Assert.Single(flyout.GetVisualDescendants().OfType<ComboBox>(), c => c.PlaceholderText == "Go to chart");
            Assert.Contains(flyout.GetVisualDescendants().OfType<Button>(), b => Avalonia.Automation.AutomationProperties.GetName(b) == "Next chart");
            chartsButton.Flyout.Hide();

            Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == dashboard.LastUpdated);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == dashboard.UnitsAndSitesText);
        }
        finally
        {
            window?.Close();
            GlobalConfig.currentUser = null;
        }
    }
}
