using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Models;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Notifications;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using DialogManager = ShadUI.DialogManager;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of the QoL notices dialogs and bars (B1): Remind me, Send later, the practice notice bar, the visit prep list
/// and the wall display, in both themes. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise);
/// OLYMPUS_UI_SHOTS_ONLY must name "QolNotices" (or be empty).
/// </summary>
public sealed class QolNoticesScreenshotTests
{
    private static void Settle()
    {
        for (var i = 0; i < 15; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    [AvaloniaFact]
    public void Screenshots_of_the_notices_dialogs()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("QolNotices")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);
                var remind = new RemindMeViewModel(new DialogManager(), ReminderKind.Unit, "uid", "Siemens Ysio · North Clinic");
                Shoot(new RemindMeView { DataContext = remind }, folder, "Notices-remind-me", theme);
                var later = new SendLaterViewModel(new DialogManager(), 1, "Room 2 door", "See you Thursday at 9. Please have the phantom ready.", service: true);
                Shoot(new SendLaterView { DataContext = later }, folder, "Notices-send-later", theme);
                Shoot(new PrepListView { DataContext = new PrepListViewModel(new DialogManager(), VisitReminders.ScopeSite, 1, "North Clinic") }, folder, "Notices-prep-list", theme);
                var banner = new PracticeNoticeBannerViewModel(() => new User { UserId = 1, AccessLevel = AccessLevels.Physicist }, null, () => new DateTime(2026, 12, 8),
                    _ => new PracticeNotice(1, "u", "The office is closed on Friday 25 December. Visits that week move to Monday.", null, "admin", DateTime.UtcNow));
                banner.Refresh();
                Shoot(new PracticeNoticeBanner { DataContext = banner }, folder, "Notices-practice-banner", theme, 1400, 160);
                var wall = new WallDisplayViewModel(at => new WallDisplayData(at,
                    [new WallLine("Siemens Ysio", "North Clinic · 3 days overdue")], [new WallLine("GE Revolution", "South Hospital · Due in 4 days")],
                    [new WallLine("09:00 North Clinic", "Dana")], [new WallLine("Dana", "North Clinic · 09:00"), new WallLine("Rae", "No visit today")], 1, 1), () => new DateTime(2026, 12, 8, 9, 30, 0));
                Shoot(new WallDisplayWindow { DataContext = wall }, folder, "Notices-wall-display", theme, 1920, 1080, asWindow: true);
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
        }
    }

    [AvaloniaFact]
    public void Screenshots_of_the_scheduled_list_cards_and_bell()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("QolNotices")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        admin.EMail = "dana@practice.test";
        Olympus_2.Data.GlobalConfig.currentUser = admin;
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            var (_, _) = db.AddSiteAndUnit("North Clinic", "SN-1");
            var conversation = Olympus_2.Models.Messages.Conversations.StartAndSend(db.AddSiteAndUnit("South Hospital", "SN-2").Site.SiteID!.Value, "Room 2 door", "Message", null, null, "Hello", null, null, DateTime.Now);
            ScheduledSends.AddMessage(conversation, "See you Thursday at 9. Please have the phantom ready.", DateTime.Now.AddDays(1));
            ScheduledSends.AddEmail("Olympus: Units", "A list", ["rae@site-a.test"], DateTime.Now.AddDays(2));
            var path = Path.Combine(Path.GetTempPath(), "olympus-shots", Guid.NewGuid().ToString("N"), ExportScheduleStore.FileName);
            var store = new ExportScheduleStore(() => path);
            store.Save(admin.UserId!.Value, new ExportScheduleState { Schedules = [
                new ExportSchedule { Source = ExportSource.Units, Frequency = ExportFrequency.MonthlyFirstMonday, Recipients = ["dana@practice.test", "rae@site-a.test"], Search = "MRI", LastPeriod = "2026-12" },
                new ExportSchedule { Source = ExportSource.DueTests, Frequency = ExportFrequency.Weekly, Recipients = ["dana@practice.test"], Active = false, LastProblem = "this account is not active." }] });
            var centre = new NotificationCentreViewModel(() => admin, () => 0, new NotificationStateStore(() => Path.Combine(Path.GetTempPath(), "olympus-shots", Guid.NewGuid().ToString("N"), NotificationStateStore.FileName)),
                () => Olympus_2.Tests.Notifications.NotificationBuilderTests.Now, _ => System.Threading.Tasks.Task.FromResult(Olympus_2.Tests.Notifications.NotificationBuilderTests.Sources(schedule: [Due(1, Olympus_2.Models.Testing.DueState.Overdue, -3), Due(2, Olympus_2.Models.Testing.DueState.DueSoon, 4)]) with
                    {
                        Watched = [new Olympus_2.Models.WatchChange("watch:unit:1", "Siemens Ysio, Room 3 at North Regional Imaging Clinic", "Rae Okafor signed the annual test for the unit you watch",
                            "Signed", Olympus_2.Tests.Notifications.NotificationBuilderTests.Now.AddHours(-3), null)]
                    }));
            centre.RefreshAsync().GetAwaiter().GetResult();
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);
                Shoot(new ScheduledSendsView { DataContext = new ScheduledSendsViewModel(new DialogManager()) }, folder, "Notices-scheduled-list", theme);
                Shoot(new Border { Padding = new Avalonia.Thickness(24), Child = new ExportScheduleCard { DataContext = new ExportScheduleSettingsViewModel(new DialogManager(), store, () => admin.UserId) } }, folder, "Notices-export-card", theme, 1000, 1000);
                Shoot(new Border { Padding = new Avalonia.Thickness(24), Child = new StackPanel { Spacing = 24, Children = { new VisitReminderCard { DataContext = new VisitReminderSettingsViewModel() }, new ExportScheduleCard { DataContext = new ExportScheduleSettingsViewModel(new DialogManager(), store, () => admin.UserId) } } } },
                    folder, "Notices-settings-cards", theme, 1000, 1400);
                var draft = new ExportSchedule { Source = ExportSource.Units, ListName = "Units", Search = "MRI", ColumnFilters = ["Modality: CT, MR"], Recipients = ["dana@practice.test"] };
                Shoot(new Border { Padding = new Avalonia.Thickness(24), Child = new ScheduleExportView { DataContext = new ScheduleExportViewModel(new DialogManager(), draft, true, store: store, userId: () => admin.UserId,
                    practiceAddresses: () => ["dana@practice.test"], sites: []) } }, folder, "Notices-schedule-dialog", theme, 900, 1000);
                var report = new ExportSchedule { Source = ExportSource.SiteAnnualSummary, SiteId = 1, SiteName = "North Clinic", Frequency = ExportFrequency.MonthlyOnDate, MonthDay = 5, Recipients = ["dana@practice.test", "boss@elsewhere.test"] };
                Shoot(new Border { Padding = new Avalonia.Thickness(24), Child = new ScheduleExportView { DataContext = new ScheduleExportViewModel(new DialogManager(), report, true, store: store, userId: () => admin.UserId,
                    practiceAddresses: () => ["dana@practice.test"], sites: [new Olympus_2.Models.Sites { SiteID = 1, Name = "North Clinic" }]) } }, folder, "Notices-schedule-report-dialog", theme, 900, 1100);
                Shoot(new Border { Padding = new Avalonia.Thickness(16), Child = new NotificationCentreFlyoutView { DataContext = centre } }, folder, "Notices-bell", theme, 760, 760);
            }
        }
        finally
        {
            Olympus_2.Data.GlobalConfig.currentUser = null;
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
        }
    }

    private static Olympus_2.Models.Testing.DueItem Due(int id, Olympus_2.Models.Testing.DueState state, int days) =>
        new(new Units { id = id, SiteID = id, Make = "Siemens", Model = "Ysio " + id, Modality = "X-Ray" }, "North Clinic", 12, false, null, new DateTime(2026, 12, 9).AddDays(days), state, new DateTime(2026, 12, 9));

    private static void Shoot(Control control, string folder, string name, string theme, double width = 1000, double height = 700, bool asWindow = false)
    {
        var window = asWindow ? (Window)control : new Window { Width = width, Height = height, Content = control };
        if (asWindow)
        {
            window.WindowState = WindowState.Normal;
            window.WindowDecorations = WindowDecorations.Full;
            window.Width = width;
            window.Height = height;
        }

        window.Show();
        Settle();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
        window.Close();
    }
}
