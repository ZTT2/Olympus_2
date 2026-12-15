using System.Net.Http.Json;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Calendar;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>An archived client on the sync service (Q75): read only for its client accounts, with nothing due and nothing planned, until it is restored.</summary>
public sealed class ArchivedSiteTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static PushChange Request(string uid, string site, string by) =>
        Up("ClientRequests", uid, Row(("SiteID", Link(site)), ("UnitID", null), ("Kind", "Visit"), ("PreferredFrom", "2026-12-14"), ("PreferredTo", null), ("Note", "Please"),
            ("Status", ClientWrites.Open), ("CreatedByUserID", Link(by)), ("CreatedByName", "Jo"), ("CreatedDate", "2026-11-08 10:00:00"), ("DecisionNote", null),
            ("DecidedBy", null), ("DecidedDate", null)));

    private static PushChange Archived(string site, string? day, long seq, int minute)
    {
        var change = Site(site, "A");
        change.Row!["ArchivedDate"] = day;
        return Up("Sites", site, change.Row, seq, Clock.At(minute));
    }

    [Fact]
    public async Task Its_client_accounts_read_but_never_write_and_nothing_is_due_or_planned_until_it_is_restored()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        string adminUid = NewUid(), me = NewUid(), site = NewUid(), unit = NewUid(), task = NewUid();
        await admin.PushOneAsync(User(adminUid, "admin", AccessLevel.Administrator));
        Assert.All((await admin.PushAsync(Site(site, "A"), Unit(unit, site, "SN-1"), TestSession(NewUid(), unit, "Complete", "2024-11-01"),
            Up("CalendarTasks", task, Row(("Name", "Visit"), ("StartAt", "2026-12-20T09:00:00"), ("EndAt", "2026-12-20T12:00:00"), ("AssignedUserID", Link(adminUid)),
                ("CreatedByUserID", Link(adminUid)), ("IsCompleted", 0), ("IsApproved", 0), ("IsScheduled", 1), ("SiteID", Link(site)))))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _s.AddAccount("rae", AccessLevel.Client);
        await admin.PushOneAsync(User(me, "rae", AccessLevel.Client, [site]));
        var client = new SyncDriver(_s, await _s.SignInAsync("rae", device: "rae PC"));
        var store = _s.Get<IRowStore>();

        async Task<string> DueAsync()
        {
            var response = await _s.GetAsync("/client/units", client.Session);
            return (await response.Content.ReadFromJsonAsync<ClientUnitsResponse>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)))!.Units.Single().State;
        }

        var due = await DueAsync();
        Assert.NotEqual(UnitDueState.NotScheduled, due);
        Assert.Single(CalendarFeed.Events(store, adminUid, new DateTime(2026, 12, 15)));

        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Archived(site, "2026-12-01 09:00:00", store.Find(site)!.Seq, 5))).Status);
        var refused = await client.PushOneAsync(Request(NewUid(), site, me));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (refused.Status, refused.Reason));
        Assert.Equal(UnitDueState.NotScheduled, await DueAsync());
        Assert.Empty(CalendarFeed.Events(store, adminUid, new DateTime(2026, 12, 15)));
        Assert.Contains(await client.PullAllAsync(), c => c.Table == "TestSessions");   // the past tests stay readable

        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Archived(site, null, store.Find(site)!.Seq, 9))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await client.PushOneAsync(Request(NewUid(), site, me))).Status);
        Assert.Equal(due, await DueAsync());
        Assert.Single(CalendarFeed.Events(store, adminUid, new DateTime(2026, 12, 15)));
    }
}
