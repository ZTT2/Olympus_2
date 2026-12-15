using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Planning;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.VisitPlanning;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using Olympus_2.ViewModels.Planning;
using Olympus_2.Views;
using ShadUI;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;
using DialogHost = ShadUI.DialogHost;
using DialogManager = ShadUI.DialogManager;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of the planning screens (QoL B2): the Dashboard's planning cards, the shaded days, the cover marks, the settings
/// and each dialog, dark and light, with demonstration data and a made-up weather answer. Set OLYMPUS_UI_SHOTS to an output folder
/// (skipped otherwise); OLYMPUS_UI_SHOTS_ONLY filters by name prefix (or names "Planning" for all).
/// </summary>
public sealed class PlanningScreenshotTests
{
    private static async Task Settle(int rounds = 12)
    {
        for (var i = 0; i < rounds; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await System.Threading.Tasks.Task.Delay(40);
        }
    }

    private static void Run(object vm, string command, object? parameter = null) =>
        ((System.Windows.Input.ICommand)vm.GetType().GetProperty(command)!.GetValue(vm)!).Execute(parameter);

    private static async Task Reveal(Window window, string text)
    {
        await Settle();
        var block = window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text == text)
                    ?? throw new InvalidOperationException($"No visible text \"{text}\".");
        block.BringIntoView(new Avalonia.Rect(0, 0, block.Bounds.Width, 700));
        await Settle(5);
    }

    [AvaloniaFact]
    public async Task Screenshots_of_the_planning_screens()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        var only = (Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        bool Wanted(string name) => only.Length == 0 || only.Contains("Planning") || only.Any(o => name.StartsWith(o, StringComparison.Ordinal));

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        DemoDataService.Add(DateTime.Today, includeImages: false);
        var me = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = me;
        var site = Seed(me);

        var pages = new List<(string Name, Func<HomeViewModel, Window, Task> Go)>
        {
            ("Dashboard", async (h, _) => { Run(h, "GoToDashboardCommand"); await Settle(); }),
            ("Dashboard-horizon", async (h, w) => { Run(h, "GoToDashboardCommand"); await Reveal(w, "Due in the next 12 weeks"); }),
            ("Dashboard-weather", async (h, w) => { Run(h, "GoToDashboardCommand"); await Reveal(w, "Weather for your visits"); }),
            ("Dashboard-sites", async (h, w) => { Run(h, "GoToDashboardCommand"); await Reveal(w, "Sites needing attention"); }),
            ("Admin-holidays", async (h, w) => { Run(h, "GoToAdminCommand"); ((AdminViewModel)h.CurrentView!).SelectedTab = AdminViewModel.PracticeTab; await Reveal(w, "Public Holidays"); }),
            ("Admin-forecast", async (h, w) => { Run(h, "GoToAdminCommand"); ((AdminViewModel)h.CurrentView!).SelectedTab = AdminViewModel.PracticeTab; await Reveal(w, "Visit Forecast"); }),
            ("Boards-weeks", async (h, _) => { Run(h, "GoToBoardsCommand"); await Settle(); ((BoardsViewModel)h.CurrentView!).IsMonthView = false; }),
            ("Boards-month", async (h, _) => { Run(h, "GoToBoardsCommand"); await Settle(); ((BoardsViewModel)h.CurrentView!).IsMonthView = true; }),
            ("Boards-timeline", async (h, _) => await View(h, BoardTabKind.Timeline)),
            ("Boards-mytasks", async (h, w) =>
            {
                await View(h, BoardTabKind.MyTasks);
                ((BoardsViewModel)h.CurrentView!).IsWeekStripOpen = false;
                await Settle();
                var card = w.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && t.Text == "Annual survey");
                card.FindAncestorOfType<ScrollViewer>()!.ScrollToEnd();   // the covered card is the last one, and the list is virtualised
            }),
            ("Boards-planweek", async (h, _) => { Run(h, "GoToBoardsCommand"); await Settle(); Run(h.CurrentView!, "PlanWeekCommand"); }),
            ("Boards-warning", async (h, w) =>
            {
                Run(h, "GoToBoardsCommand");
                await Settle();
                var task = CalendarTaskRepository.GetTasksAssignedTo(me.UserId!.Value, DateTime.Now).First(t => t.Name == "Survey on the holiday");
                Run(h.CurrentView!, "OpenCardCommand", TaskCards.Create(task, me, false, null, null));
                await Reveal(w, "Ends");
            }),
            ("FollowUps-cover", async (h, _) => { Run(h, "GoToFollowUpsCommand"); await Settle(); }),
            ("Equipment-cover", async (h, _) => { Run(h, "GoToEquipmentManagerCommand"); await Settle(); }),
        };
        var dialogs = new List<(string Name, Func<DialogManager, Task> Show)>
        {
            ("Dialog-reschedule", async d => { RescheduleDayViewModel.Show(d, Reschedule(d, me), () => { }, _ => { }); await Settle(); }),
            ("Dialog-reschedule-drafts", async d =>
            {
                var vm = Reschedule(d, me);
                RescheduleDayViewModel.Show(d, vm, () => { }, _ => { });
                await Settle();
                DayReschedulePlan? moved = null;
                vm.OnMoved += plan => moved = plan;
                vm.MoveCommand.Execute(null);
                await Settle();
                if (moved is not null) DayReschedule.Undo(moved, me);   // the dark pictures start from the same day
            }),
            ("Dialog-timeoff", async d =>
            {
                var vm = new TimeOffViewModel(d, me, CalendarTaskRepository.GetUsers(), DateTime.Today);
                vm.Person = vm.People.First(p => p.DisplayName == "Dana Reyes");
                TimeOffViewModel.Show(d, vm, () => { });
                await Settle();
            }),
            ("Dialog-directions", async d => { DirectionsViewModel.Show(d, EquipmentManager.GetSite(site)); await Settle(); }),
            ("Dialog-handover", async d =>
            {
                HandOverDraftViewModel.Show(d, new HandOverDraftViewModel(d, 1, "GE Optima CT660 · Annual", me.DisplayName, CalendarTaskRepository.GetUsers(), me), _ => { });
                await Settle();
            }),
            ("Dialog-mileage", async d => { VisitMileageViewModel.Show(d, new VisitMileageViewModel(d, site, "Cedar Ridge", DateTime.Today.AddDays(-1)), () => { }); await Settle(); }),
            ("Dialog-visitdays", async d =>
            {
                UnitTabDialogs.Ensure<VisitPlannerView, VisitPlannerViewModel>(d);
                var units = EquipmentManager.GetUnits().Where(u => u.SiteID is not null).Take(5)
                    .Select(u => new PlanUnit(u.id!.Value, Units.MakeModelLabel(u), u.Modality, u.Room, null, 4, "Overdue", true)).ToList();
                d.CreateDialog(new VisitPlannerViewModel(d, "Cedar Ridge", units, DateTime.Today.AddDays(1), (_, _) => string.Empty,
                    (ids, day) => BookingWarnings.Text(BookingGuard.Read([Booking.Visit(me, site, ids, day)])))).Show();
                await Settle();
            }),
        };

        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        var weather = ForecastService.ForApp;
        var holidays = HolidayService.ForApp;
        ForecastService.ForApp = new ForecastService(new FakeWeb(VisitForecastTests.Weather(DateTime.Today, alert: "Winter Storm Warning")));
        HolidayService.ForApp = new HolidayService(new FakeWeb(_ => "[]"));
        var failures = new List<string>();
        async Task Shoot(string name, string theme, Control content, Func<Window, Task> go)
        {
            try
            {
                ThemeService.Apply(theme);
                var window = new Window { Width = 1920, Height = 1200, Content = content };
                window.Show();
                await Settle();
                await go(window);
                await Settle();
                using (var frame = window.CaptureRenderedFrame()) frame!.Save(Path.Combine(folder, $"{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
                window.Close();
            }
            catch (Exception e)
            {
                failures.Add($"{name} {theme}: {e.GetType().Name}: {(e as TargetInvocationException)?.InnerException?.Message ?? e.Message}");
            }
        }

        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                foreach (var (name, go) in pages.Where(p => Wanted(p.Name)))
                {
                    var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
                    await Shoot(name, theme, new HomeView { DataContext = home }, w =>
                    {
                        home.Tour.IsOffered = false;
                        return go(home, w);
                    });
                    (home.CurrentView as IDisposable)?.Dispose();
                }

                if (Wanted("Bell-planning"))
                    await Shoot("Bell-planning", theme, new Border { Padding = new Avalonia.Thickness(16), Width = 760, Height = 760, Child = new NotificationCentreFlyoutView { DataContext = await BellAsync(me) } }, _ => Settle());
                foreach (var (name, show) in dialogs.Where(p => Wanted(p.Name)))
                {
                    var manager = new DialogManager();
                    await Shoot(name, theme, new DialogHost { Manager = manager }, _ => show(manager));
                }
            }
        }
        finally
        {
            ForecastService.ForApp = weather;
            HolidayService.ForApp = holidays;
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>The bell with a day given to this account and two moved visits that another computer changed later.</summary>
    private static async Task<Olympus_2.ViewModels.Notifications.NotificationCentreViewModel> BellAsync(User me)
    {
        var now = DateTime.Now;
        var text = $"@{me.DisplayName} You have 2 new tasks on {PlanningText.Day(now.AddDays(2))}: Annual CT survey, Call the vendor.";
        var sources = Olympus_2.Services.Notifications.NotificationSources.Empty with
        {
            Mentions = [new Olympus_2.Models.Records.RecordComment(1, CalendarTaskRepository.Entity, 1, Olympus_2.Models.Records.CommentKind.Comment, 2, "Dana Reyes", now, text)],
            LostMoves = [new Olympus_2.Services.Sync.LostMove("a", "Annual CT survey", true, now.Date.AddDays(3), "Dana Reyes"), new Olympus_2.Services.Sync.LostMove("b", "Mammography MEE", true, now.Date.AddDays(4), "Lee Cho")]
        };
        var centre = new Olympus_2.ViewModels.Notifications.NotificationCentreViewModel(() => me, () => 2,
            new Olympus_2.Services.Notifications.NotificationStateStore(() => Path.Combine(Path.GetTempPath(), "olympus-shots", Guid.NewGuid().ToString("N"), Olympus_2.Services.Notifications.NotificationStateStore.FileName)),
            () => now, _ => System.Threading.Tasks.Task.FromResult(sources));
        await centre.RefreshAsync();
        return centre;
    }

    private static RescheduleDayViewModel Reschedule(DialogManager d, User me) => new(d, me, CalendarTaskRepository.GetUsers(), DateTime.Today.AddDays(1), me);

    private static async Task View(HomeViewModel home, BoardTabKind kind)
    {
        Run(home, "GoToBoardsCommand");
        await Settle();
        var boards = (BoardsViewModel)home.CurrentView!;
        boards.SelectedView = boards.ViewTabs.First(t => t.Kind == kind);
    }

    /// <summary>A holiday, time off and cover, located sites, visits on the next days, and a visit day yesterday with work left.</summary>
    private static int Seed(User me)
    {
        var dana = Account("dreyes", "Dana", "Reyes");
        Account("lcho", "Lee", "Cho");
        var today = DateTime.Today;
        var sites = EquipmentManager.GetSites().Take(3).ToList();
        Db.Execute("UPDATE Sites SET Latitude = 39.7, Longitude = -105.0 WHERE Latitude IS NULL");
        Db.Execute("UPDATE Units SET Owner = 'Dana Reyes' WHERE SiteID = $s", ("$s", sites[0].SiteID));
        Db.Execute("UPDATE Sites SET Owner = 'Dana Reyes' WHERE ID = $s", ("$s", sites[0].SiteID));
        PublicHolidays.SaveSettings(true, "US-CO");
        PublicHolidays.Save(0, new DateTime(today.Year, 12, 25), "Christmas Day");
        PublicHolidays.Save(0, today.AddDays(2), "Founders Day");
        PublicHolidays.Remove(PublicHolidays.Save(0, new DateTime(today.Year, 10, 12), "Columbus Day"));
        VisitForecastSetting.Save(true);
        TimeOffStore.Save(0, dana.UserId!.Value, today, today.AddDays(4), "Family visit", me);
        WorkCoverStore.Add(dana.UserId.Value, me.UserId!.Value, today, today.AddDays(4), me);
        Task(dana, today.AddDays(1).AddHours(13), today.AddDays(1).AddHours(16), "Annual survey", siteId: sites[0].SiteID, actor: me);
        Task(me, today.AddDays(1).AddHours(9), today.AddDays(1).AddHours(12), "Annual survey", siteId: sites[1].SiteID);
        Task(me, today.AddDays(1).AddHours(14), today.AddDays(1).AddHours(16), "Retest", TaskKind.Visit, sites[^1].SiteID);
        Task(me, today.AddDays(2).AddHours(9), today.AddDays(2).AddHours(12), "Survey on the holiday", siteId: sites[1].SiteID);
        var yesterday = today.AddDays(-1);
        Task(me, yesterday.AddHours(9), yesterday.AddHours(14), "Site visit", siteId: sites[1].SiteID);
        var unit = EquipmentManager.GetUnits().First(u => u.SiteID == sites[1].SiteID);
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = unit.Modality ?? "X-Ray", TestDate = yesterday, TestType = TestSession.TestTypes[0], Physicist = me.DisplayName, Status = TestSession.Complete,
            Results = { new Models.Testing.TestResult { TestId = "a", TestName = "Half-value layer", Status = TestStatus.Fail, SortOrder = 1 } }
        };
        TestManager.SaveSession(session);
        TestIssues.OpenForFailures(session, yesterday);
        Db.Execute("""
            INSERT INTO ImageSeries (Uid, UnitID, Kind, ScanSetting, Modality, AcquisitionDate, TechniqueJson, ImageCount, SizeBytes, Folder, Anonymised, SourceUidHash, TestSessionID,
                                     CreatedBy, CreatedAt, ModifiedAt)
            VALUES ('22222222222222222222222222222222', $unit, 'Test', $set, 'OT', $day, '{}', 1, 1, 'x', 1, 'h', $session, 'Admin', $day, $day)
            """, ("$unit", unit.id), ("$set", PhonePhoto.ScanSetting), ("$day", yesterday), ("$session", session.Id));
        InstrumentBookings.CheckOut(InstrumentManager.GetInstruments().First().Id!.Value, yesterday, me.UserId, me.DisplayName);
        return sites[1].SiteID!.Value;
    }
}
