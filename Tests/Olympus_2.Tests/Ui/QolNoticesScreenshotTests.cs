using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Models;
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
