using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Dashboard's round 2 (UI/UX unification): planning links go to Boards through <see cref="BoardsNavigator"/> (DSH-13,
/// DSH-14, DSH-15), the chart detail and Customise are on the page (DSH-10, DSH-11, DSH-24), per-card errors (DSH-30) and
/// the keys (DSH-19).
/// </summary>
public class DashboardBoardsAndCardsTests
{
    private static void SignInAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    /// <summary>A CT unit falling due in about three weeks, and the boards' requests caught instead of opening Boards.</summary>
    private static List<BoardsRequest> SeedAndCatchBoards()
    {
        var site = TestingTestData.AddSite("Horizon Site");
        var unit = TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "SN-H", null);
        TestingTestData.CompleteSession(unit, DateTime.Today.AddMonths(-12).AddDays(20));
        var asked = new List<BoardsRequest>();
        BoardsNavigator.OpenHandler = asked.Add;
        return asked;
    }

    [AvaloniaFact]
    public void A_week_of_the_due_horizon_opens_Boards_on_that_week()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            var asked = SeedAndCatchBoards();
            var dashboard = new DashboardViewModel();

            var week = dashboard.HorizonMarks.First(m => m.Parts.Sum(p => p.Value) > 0);
            Assert.True(week.CanOpen);
            dashboard.OpenMarkCommand.Execute(week);

            var request = Assert.Single(asked);
            Assert.Equal(week.Day, request.Day);
            Assert.False(request.PlanWeek);
            Assert.Null(request.TaskId);
        }
        finally
        {
            BoardsNavigator.OpenHandler = null;
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_calendar_shows_the_month_with_each_days_tasks_and_opens_Boards()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            var asked = SeedAndCatchBoards();
            var admin = GlobalConfig.currentUser!;
            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Survey CT", StartAt = DateTime.Today, EndAt = DateTime.Today.AddDays(1), AssignedUserId = admin.UserId!.Value
            }, [], [], admin);
            var dashboard = new DashboardViewModel();

            // The month as whole weeks, Monday first, with today's task counted and listed (today is chosen at first).
            Assert.Equal(MonthGrid.Days(DateTime.Today), dashboard.CalendarDays.Select(d => d.Date));
            Assert.Equal(DayOfWeek.Monday, dashboard.CalendarDays[0].Date.DayOfWeek);
            var today = dashboard.CalendarDays.Single(d => d.IsToday);
            Assert.Equal(1, today.TaskCount);
            Assert.True(today.IsSelected);
            var task = Assert.Single(dashboard.SelectedDayTasks);
            Assert.Equal("Survey CT", task.Name);

            // Another day: nothing planned; the next month: the grid follows.
            var other = dashboard.CalendarDays.First(d => d.IsCurrentMonth && !d.IsToday && d.Date != DateTime.Today.AddDays(1));
            dashboard.ChooseCalendarDayCommand.Execute(other);
            Assert.Empty(dashboard.SelectedDayTasks);
            Assert.Equal("Nothing planned", dashboard.SelectedDaySummary);
            dashboard.NextMonthCommand.Execute(null);
            Assert.Contains(MonthGrid.FirstOf(DateTime.Today).AddMonths(1), dashboard.CalendarDays.Select(d => d.Date));
            dashboard.ThisMonthCommand.Execute(null);
            Assert.Equal("Survey CT", Assert.Single(dashboard.SelectedDayTasks).Name);

            dashboard.OpenCalendarDayCommand.Execute(null);
            dashboard.OpenAgendaTaskCommand.Execute(task);

            Assert.Equal(2, asked.Count);
            Assert.Equal(DateTime.Today, asked[0].Day);
            Assert.Equal(task.Id, asked[1].TaskId);
        }
        finally
        {
            BoardsNavigator.OpenHandler = null;
            GlobalConfig.currentUser = null;
        }
    }

    [Theory]
    [InlineData(2026, 12, 2026, 11, 30, 35)]   // December 2026 starts on a Tuesday: from Monday 30 November, five weeks
    [InlineData(2027, 2, 2027, 2, 1, 28)]      // February 2027 starts on a Monday and has four weeks exactly
    [InlineData(2026, 8, 2026, 7, 27, 42)]     // August 2026 starts on a Saturday and ends on a Monday: six weeks
    public void A_month_grid_is_whole_weeks_from_Monday(int year, int month, int firstYear, int firstMonth, int firstDay, int days)
    {
        var grid = MonthGrid.Days(new DateTime(year, month, 15));
        Assert.Equal(new DateTime(firstYear, firstMonth, firstDay), grid[0]);
        Assert.Equal(days, grid.Count);
        Assert.Equal(DayOfWeek.Sunday, grid[^1].DayOfWeek);
    }

    [AvaloniaFact]
    public void Plan_Week_and_Open_Boards_go_to_Boards_and_hide_while_Boards_cannot_be_opened()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            BoardsNavigator.OpenHandler = null;
            var hidden = new DashboardViewModel();
            Assert.False(hidden.CanPlanWeek);
            Assert.False(hidden.CanOpenBoards);

            var asked = SeedAndCatchBoards();
            var dashboard = new DashboardViewModel();
            Assert.True(dashboard.CanPlanWeek);
            dashboard.PlanWeekCommand.Execute(null);
            dashboard.OpenBoardsPageCommand.Execute(null);

            Assert.True(asked[0].PlanWeek);
            Assert.Equal(DateTime.Today, asked[1].Day);
            Assert.False(asked[1].PlanWeek);
        }
        finally
        {
            BoardsNavigator.OpenHandler = null;
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_card_opens_full_width_with_a_range_and_a_table_and_Esc_comes_back()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            SeedAndCatchBoards();
            var dashboard = new DashboardViewModel();
            var card = dashboard.ChartCards.First(c => c.Title == DashboardCharts.TestsPerMonth);

            dashboard.OpenDetailCommand.Execute(card);
            Assert.True(dashboard.IsDetailOpen);
            Assert.False(dashboard.ShowsChartGrid);
            Assert.True(dashboard.DetailHasRanges);
            Assert.True(dashboard.IsTwelveMonths);

            dashboard.IsThreeMonths = true;
            Assert.Equal(DashboardViewModel.LastThreeMonths, dashboard.DetailRange);
            Assert.Equal(3, dashboard.DetailMarks.Count);
            Assert.NotEmpty(dashboard.DetailComparison);

            dashboard.DetailAsTable = true;
            Assert.False(dashboard.DetailAsChart);

            Assert.True(dashboard.Back());
            Assert.False(dashboard.IsDetailOpen);
            Assert.False(dashboard.Back());   // nothing left to close: Esc goes on to the shell
        }
        finally
        {
            BoardsNavigator.OpenHandler = null;
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Customise_hides_and_orders_cards_and_keeps_the_layout_for_the_account()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        try
        {
            SeedAndCatchBoards();
            var dashboard = new DashboardViewModel();
            dashboard.CustomiseCommand.Execute(null);
            Assert.True(dashboard.IsCustomising);
            Assert.Equal("Done Customising", dashboard.CustomiseText);

            var first = dashboard.ChartCards[0];
            var second = dashboard.ChartCards[1];
            dashboard.MoveCardDownCommand.Execute(first);
            Assert.Equal(second.Title, dashboard.ChartCards[0].Title);
            dashboard.HideCardCommand.Execute(second);
            Assert.DoesNotContain(dashboard.ChartCards, c => c.Title == second.Title);
            Assert.Contains(second.Title, dashboard.HiddenCards);

            var again = new DashboardViewModel();   // the next visit
            Assert.Equal(first.Title, again.ChartCards[0].Title);
            Assert.DoesNotContain(again.LoadedCharts, c => c.Title == second.Title);   // hidden cards are not computed (DSH-23)

            again.ShowCardCommand.Execute(second.Title);
            Assert.Contains(again.ChartCards, c => c.Title == second.Title);
            Assert.True(again.Back() is false);   // Customise is off on a new visit
            again.ResetLayoutCommand.Execute(null);
            Assert.False(again.HasHiddenCards);
        }
        finally
        {
            BoardsNavigator.OpenHandler = null;
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_failed_read_is_known_by_name_until_it_succeeds()
    {
        var state = new LoadState();
        var fail = true;
        _ = state.Run("the overview", () => fail ? throw new InvalidOperationException("no") : 1, _ => { });
        Assert.True(state.HasFailed("the overview"));
        Assert.False(state.HasFailed("the dashboard charts"));
        fail = false;
        state.RetryCommand.Execute(null);
        Assert.False(state.HasFailed("the overview"));
    }

    [Fact]
    public void A_tile_whose_read_failed_says_so_instead_of_a_skeleton()
    {
        var loading = new DashboardTile("Overdue", "Overdue units", null, "Overdue", "Bad", "");
        var failed = loading with { Error = "Couldn't load overdue units" };
        var known = loading with { Count = 3, Error = "Couldn't load overdue units" };

        Assert.True(loading.ShowsSkeleton);
        Assert.False(failed.ShowsSkeleton);
        Assert.True(failed.HasError);
        Assert.Contains("Couldn't load", failed.AccessibleName);
        Assert.False(known.HasError);   // the last visit's number stays on screen
    }

    [Theory]
    [InlineData(0, Key.Right, 1)]
    [InlineData(5, Key.Right, null)]
    [InlineData(0, Key.Left, null)]
    [InlineData(1, Key.Down, 4)]
    [InlineData(4, Key.Up, 1)]
    [InlineData(5, Key.Down, null)]
    public void Arrow_keys_move_across_a_grid_of_cards(int from, Key key, int? to) =>
        Assert.Equal(to, DashboardView.Target(from, 6, 3, key));   // six chart cards, three to a row (the view's ChartGrid)

    [Fact]
    public void A_one_column_list_moves_with_up_and_down_only() =>
        Assert.Null(DashboardView.Target(0, 3, 1, Key.Right));

    [Fact]
    public void The_dashboard_keys_are_in_the_shortcut_list() =>
        Assert.Contains(KeyboardShortcuts.All, s => s.Area == KeyboardShortcuts.Dashboard && s.Keys.Contains("Space"));

    [AvaloniaFact]
    public void The_page_draws_the_calendar_and_the_detail_without_binding_errors()
    {
        using var db = TestDatabase.Create();
        SignInAdmin(db);
        Window? window = null;
        try
        {
            SeedAndCatchBoards();
            var dashboard = new DashboardViewModel();
            window = new Window { Width = 1600, Height = 1000, Content = new DashboardView { DataContext = dashboard } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            // The calendar is on the page (it went missing once in the UI/UX round 3 redesign): a day button for every day of its grid.
            Assert.True(window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CalendarPanel").IsEffectivelyVisible);
            var grid = window.GetVisualDescendants().OfType<ItemsControl>().Single(b => b.Name == "CalendarGrid");
            Assert.Equal(MonthGrid.Days(DateTime.Today).Count, grid.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("CalendarDay")));

            dashboard.OpenDetailCommand.Execute(dashboard.ChartCards.First(c => c.Title == DashboardCharts.TestsPerMonth));
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ChartDetail").IsVisible);
            Assert.False(window.GetVisualDescendants().OfType<ItemsControl>().Single(b => b.Name == "ChartGrid").IsVisible);
        }
        finally
        {
            window?.Close();
            BoardsNavigator.OpenHandler = null;
            GlobalConfig.currentUser = null;
        }
    }
}
