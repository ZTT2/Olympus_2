using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels.Notifications;
using static Olympus_2.Tests.Notifications.NotificationBuilderTests;

namespace Olympus_2.Tests.Notifications;

/// <summary>Quiet hours (SET.02) and the toast and taskbar channels of each kind of notice (SET.03).</summary>
public class NotificationRoutingTests
{
    [Theory]
    [InlineData("2026-12-08 19:00", true)]    // Tuesday evening, inside 18:00 to 07:00
    [InlineData("2026-12-08 06:59", true)]
    [InlineData("2026-12-08 07:00", false)]
    [InlineData("2026-12-08 12:00", false)]
    [InlineData("2026-12-12 12:00", true)]    // Saturday: all weekend
    public void Quiet_hours_run_overnight_and_all_weekend(string when, bool quiet)
    {
        var setting = new QuietHoursSetting { On = true, From = "18:00", Until = "07:00", Weekends = true };
        Assert.Equal(quiet, NotificationRouting.IsQuiet(setting, DateTime.Parse(when, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.False(NotificationRouting.IsQuiet(new QuietHoursSetting { On = false }, DateTime.Parse(when, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Daytime_quiet_hours_and_bad_times_are_handled()
    {
        var lunch = new QuietHoursSetting { On = true, From = "12:00", Until = "13:00", Weekends = false };
        Assert.True(NotificationRouting.IsQuiet(lunch, new DateTime(2026, 12, 12, 12, 30, 0)));
        Assert.False(NotificationRouting.IsQuiet(lunch, new DateTime(2026, 12, 12, 13, 0, 0)));
        Assert.False(NotificationRouting.IsQuiet(new QuietHoursSetting { On = true, From = "x", Until = "07:00", Weekends = false }, Now));
    }

    [Fact]
    public void Channels_are_stored_by_kind_name()
    {
        var state = new NotificationUserState();
        Assert.True(NotificationRouting.Uses(state, NotificationKind.QcOutOfLimit, NotificationChannel.Bell));
        Assert.False(NotificationRouting.Uses(state, NotificationKind.QcOutOfLimit, NotificationChannel.Toast));
        NotificationRouting.Set(state, NotificationKind.QcOutOfLimit, NotificationChannel.Toast, true);
        NotificationRouting.Set(state, NotificationKind.QcOutOfLimit, NotificationChannel.Bell, false);
        Assert.Equal(["QcOutOfLimit"], state.ToastKinds);
        Assert.Equal(["QcOutOfLimit"], state.HiddenFromBell);
        NotificationRouting.Set(state, NotificationKind.QcOutOfLimit, NotificationChannel.Toast, false);
        Assert.Empty(state.ToastKinds);
    }

    private sealed class Fixture
    {
        public DateTime Now = NotificationBuilderTests.Now;
        public List<DueItem> Schedule = [Due(1, DueState.Overdue, NotificationBuilderTests.Now.Date.AddDays(-3))];
        public readonly NotificationStateStore Store = new(TempFile());
        private readonly User _user = new() { UserId = 5, AccessLevel = AccessLevels.Physicist };

        public NotificationCentreViewModel Create() =>
            new(() => _user, () => 0, Store, () => Now, _ => System.Threading.Tasks.Task.FromResult(Sources(schedule: Schedule.ToArray())));

        public void Route(Action<NotificationUserState> change)
        {
            var state = Store.Load(5);
            change(state);
            Store.Save(5, state);
        }

        private static Func<string> TempFile()
        {
            var path = Path.Combine(Path.GetTempPath(), "olympus-notification-tests", Guid.NewGuid().ToString("N"), NotificationStateStore.FileName);
            return () => path;
        }
    }

    [Fact]
    public async Task A_new_notice_of_a_kind_routed_to_a_toast_pops_up_and_one_routed_to_the_taskbar_flashes()
    {
        var f = new Fixture();
        f.Route(s =>
        {
            NotificationRouting.Set(s, NotificationKind.UnitOverdue, NotificationChannel.Toast, true);
            NotificationRouting.Set(s, NotificationKind.UnitOverdue, NotificationChannel.Taskbar, true);
        });
        var centre = f.Create();
        centre.AttachTimer(new FakeTimer());
        var toasts = new List<string>();
        var flashes = 0;
        centre.AttentionRequested += () => flashes++;
        void Listen(string title, string message, Action? open)
        {
            if (title == NotificationItem.GroupTitle(NotificationKind.UnitOverdue) && message.Contains("Model 2", StringComparison.Ordinal))
                toasts.Add(message);
        }
        UserNotices.InfoRaised += Listen;
        try
        {
            await centre.RefreshAsync();                 // the first read: what is there at sign-in does not pop up
            Assert.Equal(0, flashes);
            f.Schedule.Add(Due(2, DueState.Overdue, f.Now.Date.AddDays(-1)));
            await centre.RefreshAsync();
            Assert.Single(toasts);
            Assert.Equal(1, flashes);
            await centre.RefreshAsync();                 // nothing new
            Assert.Single(toasts);
        }
        finally
        {
            UserNotices.InfoRaised -= Listen;
        }
    }

    [Fact]
    public async Task Quiet_hours_hide_the_badge_and_count_new_notices_in_one_notice_when_they_end()
    {
        var f = new Fixture { Now = new DateTime(2026, 12, 8, 20, 0, 0) };
        f.Route(s =>
        {
            s.QuietHours = new QuietHoursSetting { On = true, From = "18:00", Until = "07:00", Weekends = false };
            NotificationRouting.Set(s, NotificationKind.UnitOverdue, NotificationChannel.Toast, true);
        });
        var centre = f.Create();
        centre.AttachTimer(new FakeTimer());
        var held = new List<string>();
        void Listen(string title, string message, Action? open)
        {
            if (message.Contains("while quiet hours were on", StringComparison.Ordinal)) held.Add(message);
        }
        UserNotices.InfoRaised += Listen;
        try
        {
            await centre.RefreshAsync();
            Assert.True(centre.IsQuiet);
            Assert.True(centre.UnreadCount > 0);
            Assert.False(centre.HasUnread);           // no badge
            Assert.Equal("Notifications: quiet hours", centre.ButtonTip);

            f.Schedule.Add(Due(2, DueState.Overdue, f.Now.Date.AddDays(-1)));
            await centre.RefreshAsync();
            Assert.Empty(held);

            f.Now = new DateTime(2026, 12, 9, 7, 5, 0);
            await centre.RefreshAsync();
            Assert.False(centre.IsQuiet);
            Assert.True(centre.HasUnread);
            Assert.Equal(["1 new notice while quiet hours were on"], held);
        }
        finally
        {
            UserNotices.InfoRaised -= Listen;
        }
    }
}
