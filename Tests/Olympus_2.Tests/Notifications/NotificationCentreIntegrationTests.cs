using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Views;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Notifications;

/// <summary>The notification centre on a real database: the Dashboard's queries, the QC read, and the shell's Open.</summary>
public class NotificationCentreIntegrationTests
{
    [AvaloniaFact]
    public void The_shell_s_bell_lists_the_database_s_notifications_and_Open_goes_to_the_owning_page()
    {
        var (db, _, unit) = TestUsers.Setup();
        using (db)
        {
            CalendarTaskRepository.EnsureTables();
            var admin = GlobalConfig.currentUser!;
            var now = DateTime.Now;
            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = "Call the site", StartAt = now.Date.AddDays(-1), EndAt = now.Date.AddDays(-1).AddHours(1), IsScheduled = true,
                AssignedUserId = admin.UserId!.Value
            }, [], [], admin);
            var check = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Water CT number", LowLimit = -4, HighLimit = 4, Units = "HU" });
            QualityControl.Record(check, now.Date.AddDays(-2), 9.5, "Tester");                 // out of limit, within 7 days
            QualityControl.Record(check, now.Date.AddDays(-9), 9.5, "Tester");                 // too long ago

            var sources = NotificationSources.Read(admin.UserId!.Value, now);
            var failure = Assert.Single(sources.QcFailures);
            Assert.Equal("Water CT number", failure.CheckName);

            var items = NotificationBuilder.Build(sources, now);
            Assert.Contains(items, i => i.Kind == NotificationKind.Task && i.Title == "Call the site" && i.StateText == "Overdue");
            var qc = Assert.Single(items, i => i.Kind == NotificationKind.QcOutOfLimit);

            // The shell reads them when its start page opens; Open on the QC row opens the QC page.
            var home = new HomeViewModel(new PageFactory(name => name switch
            {
                ApplicationPageNames.Dashboard => new DashboardViewModel(),
                _ => new PageViewModel { PageName = name }
            }));
            Assert.True(home.NotificationCentre.IsAvailable);
            Assert.True(home.NotificationCentre.UnreadCount >= 2);
            var row = home.NotificationCentre.Groups.SelectMany(g => g.Rows).Single(r => r.Item.Key == qc.Key);
            home.NotificationCentre.OpenCommand.Execute(row);
            Assert.Equal(ApplicationPageNames.QualityControl, home.CurrentPageName);
            Assert.False(home.NotificationCentre.Groups.SelectMany(g => g.Rows).Single(r => r.Item.Key == qc.Key).IsUnread);

            var task = home.NotificationCentre.Groups.SelectMany(g => g.Rows).First(r => r.Item.Kind == NotificationKind.Task);
            home.NotificationCentre.OpenCommand.Execute(task);
            Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);

            // The header's bell shows the unread count and opens the flyout of grouped notifications.
            var view = new HomeView { DataContext = home };
            var window = new Window { Width = 1600, Height = 1000, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var bell = view.FindControl<Button>("NotificationButton")!;
                Assert.True(bell.IsEffectivelyVisible);
                Assert.Equal(home.NotificationCentre.BadgeText, view.FindControl<TextBlock>("NotificationBadgeText")!.Text);
                Assert.Equal(home.NotificationCentre.ButtonTip, Avalonia.Automation.AutomationProperties.GetName(bell));

                // The count is never cut (31 corrections, item 1): the text fits its badge, the badge fits the bell, in both themes.
                var unread = home.NotificationCentre.UnreadCount;
                var mode = Olympus_2.Services.UiScaleService.Settings.Theme;
                var colours = Olympus_2.Services.UiScaleService.Settings.Colours;
                foreach (var theme in new[] { "Dark", "Light" })
                {
                    Olympus_2.Services.ThemeService.Apply(theme);
                    foreach (var count in new[] { 3, 42, 150 })
                    {
                        home.NotificationCentre.UnreadCount = count;
                        Dispatcher.UIThread.RunJobs();
                        AssertBadgeFits(view, bell, count > 99 ? "99+" : count.ToString(System.Globalization.CultureInfo.CurrentCulture));
                    }
                }
                Olympus_2.Services.ThemeService.Apply(mode, colours);
                home.NotificationCentre.UnreadCount = unread;
                Dispatcher.UIThread.RunJobs();

                bell.Flyout!.ShowAt(bell);
                Dispatcher.UIThread.RunJobs();
                Assert.True(((Flyout)bell.Flyout).IsOpen);
                home.NotificationCentre.MarkAllReadCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Assert.False(view.FindControl<TextBlock>("NotificationBadgeText")!.IsEffectivelyVisible);
                bell.Flyout.Hide();
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static void AssertBadgeFits(HomeView view, Button bell, string expected)
    {
        var text = view.FindControl<TextBlock>("NotificationBadgeText")!;
        var badge = view.FindControl<Border>("NotificationBadge")!;
        Assert.Equal(expected, text.Text);
        Assert.True(text.IsEffectivelyVisible);
        // The text is given at least the size it asks for, and sits wholly inside the badge.
        Assert.True(text.Bounds.Width + 0.5 >= text.DesiredSize.Width - text.Margin.Left - text.Margin.Right, $"\"{expected}\" is cut across");
        Assert.True(text.Bounds.Height + 0.5 >= text.DesiredSize.Height - text.Margin.Top - text.Margin.Bottom, $"\"{expected}\" is cut top or bottom");
        var inBadge = text.TranslatePoint(new Avalonia.Point(0, 0), badge)!.Value;
        Assert.True(inBadge.X >= -0.5 && inBadge.Y >= -0.5, $"\"{expected}\" starts outside its badge");
        Assert.True(inBadge.X + text.Bounds.Width <= badge.Bounds.Width + 0.5 && inBadge.Y + text.Bounds.Height <= badge.Bounds.Height + 0.5,
            $"\"{expected}\" ends outside its badge");
        // The badge sits wholly inside the bell's content area (the button's padding included).
        var inBell = badge.TranslatePoint(new Avalonia.Point(0, 0), bell)!.Value;
        Assert.True(inBell.Y >= -0.5 && inBell.Y + badge.Bounds.Height <= bell.Bounds.Height + 0.5, $"The \"{expected}\" badge is taller than the bell");
        Assert.True(inBell.X >= -0.5 && inBell.X + badge.Bounds.Width <= bell.Bounds.Width + 0.5, $"The \"{expected}\" badge is wider than the bell");
        Assert.True(badge.Bounds.Height <= bell.Bounds.Height - bell.Padding.Top - bell.Padding.Bottom + 0.5,
            $"The \"{expected}\" badge is taller than the bell's content area");
    }
}
