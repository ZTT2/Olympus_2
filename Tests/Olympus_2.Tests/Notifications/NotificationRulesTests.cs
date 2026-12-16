using Olympus_2.Services.Notifications;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.Notifications;

/// <summary>Unread notifications, the daily summary's once-a-day rule and its text, and the per-account state file.</summary>
public class NotificationRulesTests
{
    private static NotificationItem Item(string key, NotificationKind kind = NotificationKind.UnitOverdue, int count = 1) =>
        new(kind, key, key, "", "", false, NotificationBuilderTests.Now, null, count);

    [Fact]
    public void Unread_is_every_listed_notification_not_read_and_reading_drops_keys_no_longer_listed()
    {
        var items = new[] { Item("a"), Item("b"), Item("c") };
        Assert.Equal(3, NotificationReads.UnreadCount(items, Array.Empty<string>()));

        var read = NotificationReads.MarkRead(new[] { "gone", "a" }, "b", items);
        Assert.Equal(new[] { "a", "b" }, read);                     // "gone" is no longer listed
        Assert.Equal(1, NotificationReads.UnreadCount(items, read));

        var groups = NotificationReads.Groups(items, read);
        Assert.Equal(new[] { false, false, true }, Assert.Single(groups).Rows.Select(r => r.IsUnread));

        var all = NotificationReads.MarkAllRead(items);
        Assert.Equal(0, NotificationReads.UnreadCount(items, all));
        // A new notification (or the same thing in a new situation, so a new key) is unread again.
        Assert.Equal(1, NotificationReads.UnreadCount(items.Append(Item("d")), all));
    }

    [Theory]
    [InlineData("2026-12-08 06:59", true, null, false)]          // before 07:00
    [InlineData("2026-12-08 07:00", true, null, true)]           // at 07:00 while the app runs
    [InlineData("2026-12-08 13:15", true, "2026-12-07", true)]   // first start after 07:00, shown yesterday
    [InlineData("2026-12-08 13:15", true, "2026-12-08", false)]  // already shown today
    [InlineData("2026-12-08 13:15", false, null, false)]         // turned off
    [InlineData("2026-12-09 07:05", true, "2026-12-08", true)]   // the next day
    public void The_daily_summary_is_due_once_a_day_from_seven(string now, bool enabled, string? lastShown, bool due)
    {
        var at = DateTime.ParseExact(now, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(due, DailySummary.IsDue(at, enabled, lastShown));
    }

    [Fact]
    public void The_daily_summary_counts_each_kind_in_group_order()
    {
        var items = new[]
        {
            Item("f1", NotificationKind.FollowUp), Item("u1", NotificationKind.UnitDueThisWeek), Item("c1", NotificationKind.Calibration),
            Item("u2", NotificationKind.UnitDueThisWeek), Item("f2", NotificationKind.FollowUp), Item("u3", NotificationKind.UnitDueThisWeek),
            Item("s", NotificationKind.SyncConflict, count: 4)
        };
        Assert.Equal("3 units due this week · 1 calibration due · 2 escalated follow-ups · 4 sync conflicts", DailySummary.Text(items));
        Assert.Equal(string.Empty, DailySummary.Text(Array.Empty<NotificationItem>()));
    }

    [Fact]
    public void Only_a_sync_conflict_is_called_a_sync_conflict_in_the_daily_summary()
    {
        Assert.Equal("1 client request · 3 new messages · 2 conversations waiting too long", DailySummary.Text(
        [
            Item("r", NotificationKind.ClientRequest), Item("m", NotificationKind.Message, count: 3), Item("w1", NotificationKind.MessageWaiting), Item("w2", NotificationKind.MessageWaiting)
        ]));
        foreach (var kind in Enum.GetValues<NotificationKind>())
        {
            var text = DailySummary.Text([Item("x", kind)]);
            Assert.Equal(kind == NotificationKind.SyncConflict, text.Contains("sync conflict", StringComparison.Ordinal));
            Assert.DoesNotContain("notification", text);   // a new kind needs its own words
        }
    }

    [Fact]
    public void The_state_file_keeps_each_account_apart_and_gives_defaults_when_unreadable()
    {
        var path = Path.Combine(Path.GetTempPath(), "olympus-notification-tests", Guid.NewGuid().ToString("N"), NotificationStateStore.FileName);
        var store = new NotificationStateStore(() => path);
        Assert.True(store.Load(1).DailySummary);                      // on by default

        Assert.True(store.Save(1, new NotificationUserState { Read = new() { "a" }, DailySummary = false, LastSummaryDay = "2026-12-08" }));
        Assert.True(store.Save(2, new NotificationUserState { Read = new() { "b" } }));
        var one = store.Load(1);
        Assert.Equal(new[] { "a" }, one.Read);
        Assert.Equal((false, "2026-12-08"), (one.DailySummary, one.LastSummaryDay));
        Assert.Equal(new[] { "b" }, store.Load(2).Read);

        File.WriteAllText(path, "{ not json");
        Assert.Empty(store.Load(1).Read);
    }
}
