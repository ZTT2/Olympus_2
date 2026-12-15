using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services.Notifications;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.Notifications;

/// <summary>Remind me (Q8) and Watch (Q22): own rows only, the bell items, and watch notices never for your own changes.</summary>
public class ReminderAndWatchTests
{
    private static (int SiteId, int UnitId) SiteWithUnit()
    {
        var site = new Sites { Name = "North", FacilityName = "North Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = "NOR" };
        Assert.True(EquipmentManager.AddSite(site));
        var unit = new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = "S1", Room = "3", Department = "Radiology" };
        Assert.True(EquipmentManager.AddUnit(unit));
        return (site.SiteID!.Value, EquipmentManager.GetUnits().Single(u => u.SerialNumber == "S1").id!.Value);
    }

    [Fact]
    public void A_day_typed_as_an_ISO_date_or_in_plain_words_gives_eight_in_the_morning()
    {
        var now = new DateTime(2026, 12, 8, 9, 30, 0);
        Assert.Equal(new DateTime(2026, 12, 20, 8, 0, 0), Reminders.ParseDay("2026-12-20", now));
        Assert.Equal(new DateTime(2026, 12, 9, 8, 0, 0), Reminders.ParseDay("tomorrow", now));
        Assert.Null(Reminders.ParseDay("not a date", now));
    }

    [Fact]
    public void A_reminder_is_own_rows_only_comes_due_at_its_time_and_opens_its_record()
    {
        using var db = TestDatabase.Create();
        var (siteId, unitId) = SiteWithUnit();
        var me = TestUsers.AddAccount("remind-me", AccessLevels.Physicist);
        var other = TestUsers.AddAccount("remind-other", AccessLevels.Physicist);
        var uid = Reminders.UidOf("Units", unitId)!;
        var now = new DateTime(2026, 12, 8, 9, 30, 0);

        Assert.Throws<UnauthorizedAccessException>(() => Reminders.Add(me.UserId!.Value, ReminderKind.Unit, uid, "Check room", now.AddDays(1)));
        GlobalConfig.currentUser = me;
        try
        {
            Reminders.Add(me.UserId!.Value, ReminderKind.Unit, uid, "Check the room", Reminders.Tomorrow(now));
            Assert.Throws<UnauthorizedAccessException>(() => Reminders.Add(other.UserId!.Value, ReminderKind.Unit, uid, "x", now.AddDays(1)));

            Assert.Empty(Reminders.Notices(me.UserId!.Value, now));   // not due yet
            Assert.Empty(Reminders.Notices(other.UserId!.Value, now.AddDays(3)));   // never another account's
            var notice = Assert.Single(Reminders.Notices(me.UserId!.Value, now.AddDays(2)));
            Assert.Equal("Check the room", notice.Text);
            Assert.Equal(DashboardDestination.Hub(SiteWorkspaceRequest.Unit(siteId, unitId, WorkspaceTabKind.Overview)), notice.Destination);

            var item = Assert.Single(NotificationBuilder.Build(NotificationSources.Empty with { Reminders = new[] { notice } }, now.AddDays(2)));
            Assert.Equal(NotificationKind.Reminder, item.Kind);
            Assert.StartsWith("reminder:", item.Key);

            Reminders.Done(other.UserId!.Value, notice.Id);   // another account's done changes nothing
            Assert.Single(Reminders.Notices(me.UserId!.Value, now.AddDays(2)));
            Reminders.Done(me.UserId!.Value, notice.Id);
            Assert.Empty(Reminders.Notices(me.UserId!.Value, now.AddDays(2)));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_client_account_has_no_reminders_and_the_dialog_checks_text_and_time()
    {
        using var db = TestDatabase.Create();
        var client = TestUsers.AddAccount("remind-client", AccessLevels.Client);
        GlobalConfig.currentUser = client;
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => Reminders.Add(client.UserId!.Value, ReminderKind.Site, "abc", "x", DateTime.Now.AddDays(1)));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        var now = new DateTime(2026, 12, 8, 9, 30, 0);   // a Tuesday
        Assert.NotNull(Reminders.Problem(" ", now.AddDays(1), now));
        Assert.NotNull(Reminders.Problem("x", null, now));
        Assert.NotNull(Reminders.Problem("x", now.AddHours(-1), now));
        Assert.Null(Reminders.Problem("x", Reminders.Tomorrow(now), now));
        Assert.Equal(new DateTime(2026, 12, 9, 8, 0, 0), Reminders.Tomorrow(now));
        Assert.Equal(new DateTime(2026, 12, 14, 8, 0, 0), Reminders.NextWeek(now));
        Assert.Equal(new DateTime(2026, 12, 9, 8, 0, 0), Reminders.ParseDay("tomorrow", now));
        Assert.Null(Reminders.ParseDay("whenever", now));
    }

    private static ChangeFeedEntry Entry(string user, string entity, string id, string action, string? field = null, string? oldValue = null, string? newValue = null) =>
        new(DateTime.UtcNow, user, entity, id, action, field, oldValue, newValue);

    [Fact]
    public void Watch_notices_cover_a_signed_test_a_new_follow_up_a_status_change_and_a_document_but_never_your_own_changes()
    {
        var watches = new[] { new Watch(1, 7, 10, null), new Watch(2, 7, null, 20) };
        WatchedPlace? Locate(string entity, string id) => (entity, id) switch
        {
            ("TestSession", "1") => new WatchedPlace(10, 5, "CT 1", SessionId: 1),
            ("TestIssue", "2") => new WatchedPlace(11, 20, "CT 2", IssueId: 2),
            ("Unit", "10") => new WatchedPlace(10, 5, "CT 1"),
            ("SiteDocument", "3") => new WatchedPlace(null, 20, "Licence", DocumentId: 3),
            ("TestSession", "9") => new WatchedPlace(99, 99, "Elsewhere", SessionId: 9),
            _ => null
        };
        var entries = new[]
        {
            Entry("dana", "TestSession", "1", AuditTrail.Signed),
            Entry("dana", "TestIssue", "2", AuditTrail.Created),
            Entry("dana", "Unit", "10", AuditTrail.Changed, "ServiceStatus", null, "Out of service"),
            Entry("dana", "SiteDocument", "3", AuditTrail.Created),
            Entry("me", "TestSession", "1", AuditTrail.Signed),   // my own change
            Entry("dana", "TestSession", "9", AuditTrail.Signed),   // not watched
            Entry("dana", "Unit", "10", AuditTrail.Changed, "Room", "3", "4")   // not a status
        };

        var all = WatchFeed.Changes(entries, watches, "me", Locate, null).ToList();
        Assert.Equal(4, all.Count);
        Assert.DoesNotContain(all, c => c.Detail.Contains("· me ·"));
        Assert.All(all, c => Assert.NotNull(c.Destination));

        // a watcher who lost access to the site gets nothing from it
        Assert.Equal(2, WatchFeed.Changes(entries, watches, "me", Locate, new HashSet<int> { 5 }).Count());
        Assert.Empty(WatchFeed.Changes(entries, watches, "me", Locate, new HashSet<int>()));

        var items = NotificationBuilder.Build(NotificationSources.Empty with { Watched = all }, DateTime.Now);
        Assert.Equal(4, items.Count(i => i.Kind == NotificationKind.Watch));
    }

    [Fact]
    public void A_watch_is_kept_once_per_unit_or_site_for_the_signed_in_staff_account_only()
    {
        using var db = TestDatabase.Create();
        var (siteId, unitId) = SiteWithUnit();
        var me = TestUsers.AddAccount("watcher", AccessLevels.Physicist);
        var id = me.UserId!.Value;
        Assert.Throws<UnauthorizedAccessException>(() => Watches.Add(id, unitId, null));
        GlobalConfig.currentUser = me;
        try
        {
            Watches.Add(id, unitId, null);
            Watches.Add(id, unitId, null);
            Watches.Add(id, null, siteId);
            Assert.Equal(2, Watches.For(id).Count);
            Assert.True(Watches.IsWatching(id, unitId, null));
            Assert.Throws<ArgumentException>(() => Watches.Add(id, unitId, siteId));
            Watches.Remove(id, unitId, null);
            Assert.False(Watches.IsWatching(id, unitId, null));
            Assert.Empty(Watches.Notices(null, DateTime.Now));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
