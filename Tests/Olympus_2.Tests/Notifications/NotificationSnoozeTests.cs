using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Notifications;
using Olympus_2.ViewModels.Notifications;
using static Olympus_2.Tests.Notifications.NotificationBuilderTests;

namespace Olympus_2.Tests.Notifications;

/// <summary>Snooze a notice (Q9): out of the bell and its count until its time or until it changes; Snoozed (n) lists and wakes them.</summary>
public class NotificationSnoozeTests
{
    private static readonly DateTime Wednesday = new(2026, 12, 8, 9, 30, 0);

    [Fact]
    public void Tomorrow_is_the_next_weekday_at_0800_and_Monday_is_the_next_Monday()
    {
        Assert.Equal(new DateTime(2026, 12, 9, 8, 0, 0), NotificationSnooze.TomorrowStart(Wednesday));
        Assert.Equal(new DateTime(2026, 12, 14, 8, 0, 0), NotificationSnooze.TomorrowStart(new DateTime(2026, 12, 11, 15, 0, 0)));   // Friday
        Assert.Equal(new DateTime(2026, 12, 14, 8, 0, 0), NotificationSnooze.MondayStart(Wednesday));
    }

    [Fact]
    public void A_timed_snooze_holds_until_its_time_and_a_changing_notice_wakes_early()
    {
        var item = new NotificationItem(NotificationKind.UnitOverdue, "unit:1", "CT 1", "Site A", "Overdue", true, Wednesday, null);
        var marks = NotificationSnooze.Snooze(new List<SnoozeMark>(), item, SnoozeUntil.Tomorrow, Wednesday);
        Assert.True(NotificationSnooze.IsSnoozed(item, marks, Wednesday.AddHours(20)));
        Assert.False(NotificationSnooze.IsSnoozed(item, marks, Wednesday.AddDays(1).AddHours(-1).Date.AddHours(8).AddMinutes(1)));
        Assert.False(NotificationSnooze.IsSnoozed(item with { StateText = "Overdue 9 days" }, marks, Wednesday.AddHours(1)));

        var untilChanged = NotificationSnooze.Snooze(new List<SnoozeMark>(), item, SnoozeUntil.Changes, Wednesday);
        Assert.True(NotificationSnooze.IsSnoozed(item, untilChanged, Wednesday.AddDays(30)));
        Assert.False(NotificationSnooze.IsSnoozed(item with { Count = 2 }, untilChanged, Wednesday.AddDays(30)));
    }

    [Fact]
    public void Split_drops_marks_of_gone_notices_and_names_the_woken()
    {
        var a = new NotificationItem(NotificationKind.Task, "a", "A", "", "", false, Wednesday, null);
        var b = new NotificationItem(NotificationKind.Task, "b", "B", "", "", false, Wednesday, null);
        var marks = NotificationSnooze.Snooze(NotificationSnooze.Snooze(new List<SnoozeMark>(), a, SnoozeUntil.Changes, Wednesday), b,
            SnoozeUntil.Changes, Wednesday);
        var split = NotificationSnooze.Split(new[] { a with { Title = "A2" } }, marks, Wednesday);
        Assert.Equal(new[] { "a" }, split.Woken);
        Assert.Empty(split.Marks);   // a changed, b is not listed any more
        Assert.Single(split.Visible);
    }

    private sealed class Fixture
    {
        public readonly User User = new() { UserId = 5, AccessLevel = AccessLevels.Physicist };
        public DateTime Now = Wednesday;
        public readonly NotificationSources Sources = NotificationBuilderTests.Sources(schedule: new[]
        {
            Due(1, DueState.Overdue, Wednesday.Date.AddDays(-3)),
            Due(2, DueState.DueSoon, Wednesday.Date.AddDays(2))
        });
        public readonly NotificationStateStore Store = new(TempFile());

        public NotificationCentreViewModel Create() =>
            new(() => User, () => 0, Store, () => Now, _ => System.Threading.Tasks.Task.FromResult(Sources));

        private static Func<string> TempFile()
        {
            var path = Path.Combine(Path.GetTempPath(), "olympus-notification-tests", Guid.NewGuid().ToString("N"), NotificationStateStore.FileName);
            return () => path;
        }
    }

    [Fact]
    public async Task Snoozing_removes_a_notice_from_the_list_and_count_and_waking_brings_it_back_unread()
    {
        var f = new Fixture();
        var centre = f.Create();
        await centre.RefreshAsync();
        Assert.Equal(2, centre.UnreadCount);

        var row = centre.Groups[0].Rows[0];
        row.SnoozeTomorrowCommand.Execute(null);
        Assert.Equal(1, centre.UnreadCount);
        Assert.Equal((1, "Snoozed (1)"), (centre.SnoozedCount, centre.SnoozedText));
        Assert.Single(centre.Groups);

        centre.ToggleSnoozedCommand.Execute(null);
        Assert.True(centre.ShowsSnoozed);
        Assert.Contains("Until", centre.SnoozedRows[0].UntilText);

        // still snoozed after a new sign-in on this computer
        var again = f.Create();
        await again.RefreshAsync();
        Assert.Equal(1, again.UnreadCount);

        // the snooze runs out: back in the bell, unread
        f.Now = Wednesday.AddDays(1).Date.AddHours(9);
        await again.RefreshAsync();
        Assert.Equal(2, again.UnreadCount);
        Assert.Equal(0, again.SnoozedCount);

        // Wake by hand
        again.Groups[0].Rows[0].SnoozeMondayCommand.Execute(null);
        Assert.Equal(1, again.SnoozedCount);
        again.SnoozedRows[0].WakeCommand.Execute(null);
        Assert.Equal((2, 0), (again.UnreadCount, again.SnoozedCount));
    }
}
