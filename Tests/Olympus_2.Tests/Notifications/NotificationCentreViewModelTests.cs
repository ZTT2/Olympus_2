using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;
using static Olympus_2.Tests.Notifications.NotificationBuilderTests;

namespace Olympus_2.Tests.Notifications;

/// <summary>The bell's unread count, Open, Mark all read, who gets notifications, and the daily summary toast.</summary>
public class NotificationCentreViewModelTests
{
    private sealed class Fixture
    {
        public User? User = new() { UserId = 5, AccessLevel = AccessLevels.Physicist };
        public DateTime Now = NotificationBuilderTests.Now;
        public NotificationSources Sources = NotificationBuilderTests.Sources(schedule: new[]
        {
            Due(1, DueState.Overdue, NotificationBuilderTests.Now.Date.AddDays(-3)),
            Due(2, DueState.DueSoon, NotificationBuilderTests.Now.Date.AddDays(2))
        });
        public int SyncConflicts;
        public readonly NotificationStateStore Store = new(TempFile());

        public NotificationCentreViewModel Create() =>
            new(() => User, () => SyncConflicts, Store, () => Now, read => System.Threading.Tasks.Task.FromResult(Sources));

        private static Func<string> TempFile()
        {
            var path = Path.Combine(Path.GetTempPath(), "olympus-notification-tests", Guid.NewGuid().ToString("N"), NotificationStateStore.FileName);
            return () => path;
        }
    }

    [Fact]
    public async Task Unread_count_survives_a_new_view_model_and_Mark_all_read_clears_it_until_something_new_comes()
    {
        var f = new Fixture();
        var centre = f.Create();
        await centre.RefreshAsync();
        Assert.True(centre.IsAvailable);
        Assert.Equal((2, "2", "Notifications: 2 unread"), (centre.UnreadCount, centre.BadgeText, centre.ButtonTip));
        Assert.Equal(new[] { "Overdue for testing (1)", "Due this week (1)" }, centre.Groups.Select(g => g.Header));

        centre.MarkAllReadCommand.Execute(null);
        Assert.Equal(0, centre.UnreadCount);

        // Read state is kept per account on this computer: a new sign-in (a new view model) still has nothing unread.
        var again = f.Create();
        await again.RefreshAsync();
        Assert.Equal(0, again.UnreadCount);

        // A sync conflict arrives: one new unread notification, built without reading again.
        f.SyncConflicts = 1;
        again.SyncConflictsChanged();
        Assert.Equal(1, again.UnreadCount);
        Assert.Equal("Sync conflicts (1)", again.Groups.Last().Header);
    }

    [Fact]
    public async Task Open_marks_the_notification_read_and_asks_the_shell_to_go_there()
    {
        var f = new Fixture { SyncConflicts = 3 };
        var centre = f.Create();
        await centre.RefreshAsync();
        var opened = new List<DashboardDestination>();
        var syncAsked = 0;
        centre.OpenRequested += opened.Add;
        centre.SyncStatusRequested += () => syncAsked++;

        var unitRow = centre.Groups[0].Rows[0];
        centre.OpenCommand.Execute(unitRow);
        Assert.Equal(unitRow.Item.Destination, Assert.Single(opened));
        Assert.Equal(2, centre.UnreadCount);
        Assert.False(centre.Groups[0].Rows[0].IsUnread);

        centre.OpenCommand.Execute(centre.Groups.Last().Rows[0]);   // the sync conflicts row
        Assert.Equal(1, syncAsked);
        Assert.Single(opened);
    }

    [Fact]
    public async Task A_client_gets_a_bell_with_its_requests_and_messages_only_and_no_Dashboard_link()
    {
        var f = new Fixture { User = MessageNotificationsTests.Client };
        f.Sources = NotificationSources.Empty with
        {
            Mail = MessageNotificationsTests.Sources(MessageNotificationsTests.Client,
                requests: [MessageNotificationsTests.Request(1, ClientWrites.Acknowledged, acknowledged: Now.AddHours(-1))])
        };
        var centre = f.Create();
        await centre.RefreshAsync();
        Assert.True(centre.IsAvailable);
        Assert.False(centre.ShowsDashboardLink);
        Assert.Equal(new[] { "Client requests (1)" }, centre.Groups.Select(g => g.Header));
    }

    [Theory]
    [InlineData(AccessLevels.Trainee)]
    public async Task Trainees_get_no_bell(int level)
    {
        var f = new Fixture { User = new User { UserId = 6, AccessLevel = level } };
        var centre = f.Create();
        await centre.RefreshAsync();
        Assert.False(centre.IsAvailable);
        Assert.Equal(0, centre.UnreadCount);
        Assert.Empty(centre.Groups);
    }

    [Fact]
    public async Task The_daily_summary_toast_shows_once_a_day_from_seven_and_its_Open_opens_the_notification_centre()
    {
        var f = new Fixture { Now = new DateTime(2026, 12, 8, 6, 45, 0) };
        var centre = f.Create();
        centre.AttachTimer(new FakeTimer());
        var shown = new List<(string Message, Action? Open)>();
        var opened = 0;
        var flashed = 0;
        centre.ShowRequested += () => opened++;
        centre.DailySummaryShown += () => flashed++;
        void Listen(string title, string message, Action? open)
        {
            if (title == NotificationCentreViewModel.SummaryTitle && message.Contains("due this week", StringComparison.Ordinal))
                shown.Add((message, open));
        }
        UserNotices.InfoRaised += Listen;
        try
        {
            await centre.RefreshAsync();                       // 06:45: not yet
            Assert.Empty(shown);

            f.Now = new DateTime(2026, 12, 8, 7, 0, 0);        // the timer's read at 07:00
            await centre.RefreshAsync();
            var (message, open) = Assert.Single(shown);
            Assert.Equal("1 unit overdue · 1 unit due this week", message);
            Assert.Equal(1, flashed);
            open!();
            Assert.Equal(1, opened);

            f.Now = new DateTime(2026, 12, 8, 16, 0, 0);       // later the same day, and a new sign-in
            await centre.RefreshAsync();
            var next = f.Create();
            next.AttachTimer(new FakeTimer());
            await next.RefreshAsync();
            Assert.Single(shown);

            f.Now = new DateTime(2026, 12, 9, 8, 0, 0);        // the next day, the first start after 07:00
            await next.RefreshAsync();
            Assert.Equal(2, shown.Count);

            Assert.True(NotificationCentreViewModel.SaveDailySummarySetting(5, false, f.Store));   // Settings › Daily summary off
            f.Now = new DateTime(2026, 12, 10, 8, 0, 0);
            await next.RefreshAsync();
            Assert.Equal(2, shown.Count);
            Assert.False(NotificationCentreViewModel.ReadDailySummarySetting(5, f.Store));
        }
        finally
        {
            UserNotices.InfoRaised -= Listen;
        }
    }

    [Fact]
    public async Task Without_the_shell_s_timer_no_daily_summary_is_shown()
    {
        var f = new Fixture();
        var centre = f.Create();
        var shown = 0;
        void Listen(string title, string message, Action? open)
        {
            if (title == NotificationCentreViewModel.SummaryTitle && message.Contains("due this week", StringComparison.Ordinal)) shown++;
        }
        UserNotices.InfoRaised += Listen;
        try
        {
            await centre.RefreshAsync();
            Assert.Equal(0, shown);
            Assert.Null(f.Store.Load(5).LastSummaryDay);
        }
        finally
        {
            UserNotices.InfoRaised -= Listen;
        }
    }

    [Fact]
    public void The_timer_reads_again_every_five_minutes()
    {
        var f = new Fixture();
        var centre = f.Create();
        var timer = new FakeTimer();
        centre.AttachTimer(timer);
        Assert.Equal((true, TimeSpan.FromMinutes(5)), (timer.Running, timer.Interval!.Value));
        timer.Fire();
        Assert.Equal(2, centre.UnreadCount);
    }
}
