using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Merged sites and units on the sync service (Q72): who may merge, which merges are refused, that a record of the duplicate stands
/// under the kept site for scopes and checks while its payload is not touched, and what an older app does with them.
/// </summary>
public sealed class MergedRecordTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private async Task<SyncDriver> AdminAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        return admin;
    }

    private async Task<(SyncDriver Driver, string Uid)> AccountAsync(SyncDriver admin, string name, string level, params string[] sites)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(uid, name, level, sites))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private StoredRow Find(string uid) => _s.Get<IRowStore>().Find(uid)!;

    private static PushChange MergeSite(string uid, string name, string? into, long? baseSeq, int minute = 1) =>
        Up("Sites", uid, Row(("SiteName", name), ("MergedIntoID", into is null ? null : Link(into)), ("MergedBy", "Dr Ray"), ("MergedValues", "{}")), baseSeq, Clock.At(minute));

    private static PushChange MergeUnit(string uid, string? into, long? baseSeq, int minute = 1) =>
        Up("Units", uid, Row(("MergedIntoID", into is null ? null : Link(into))), baseSeq, Clock.At(minute));

    private static string Answer(ChangeResult r) => r.Status + (r.Reason is null ? "" : " " + r.Reason);

    [Fact]
    public async Task Records_of_a_merged_site_move_to_the_kept_sites_clients_and_back_on_undo()
    {
        var admin = await AdminAsync();
        var (kept, old, unit, test) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(kept, "North Clinic"), Site(old, "N. Clinic"), Unit(unit, old, "SN-1"), TestSession(test, unit, "Complete"));
        var (client, _) = await AccountAsync(admin, "kept", AccessLevel.Client, kept);
        var (oldClient, _) = await AccountAsync(admin, "old", AccessLevel.Client, old);
        var payload = Find(test).Payload;
        Assert.DoesNotContain(await client.PullAllAsync(), c => c.Uid == test);

        Assert.Equal("accepted", Answer(await admin.PushOneAsync(MergeSite(old, "N. Clinic", kept, Find(old).Seq))));
        Assert.Equal((kept, kept, kept), (Find(old).SiteUid, Find(unit).SiteUid, Find(test).SiteUid));
        Assert.Equal(payload, Find(test).Payload);
        foreach (var who in new[] { client, oldClient })
            Assert.Contains(await who.PullAllAsync(), c => c.Uid == test && c.Op == SyncOp.Upsert);
        var pulled = (await client.PullAllAsync()).Single(c => c.Uid == old);
        Assert.False(pulled.Row!.ContainsKey("MergedBy") || pulled.Row.ContainsKey("MergedValues"));

        // A test saved offline under the duplicate's unit stands under the kept site at once.
        var late = NewUid();
        await admin.PushOneAsync(TestSession(late, unit, "Complete"));
        Assert.Equal(kept, Find(late).SiteUid);

        Assert.Equal("accepted", Answer(await admin.PushOneAsync(MergeSite(old, "N. Clinic", null, Find(old).Seq, 5))));
        Assert.Equal((old, old, old, old), (Find(old).SiteUid, Find(unit).SiteUid, Find(test).SiteUid, Find(late).SiteUid));
        Assert.DoesNotContain(await client.PullAllAsync(), c => c.Uid == test);
        Assert.Contains(await oldClient.PullAllAsync(), c => c.Uid == test);
    }

    [Fact]
    public async Task Merges_of_merges_follow_to_the_last_site_and_unwind_one_by_one()
    {
        var admin = await AdminAsync();
        var (a, b, c, unit) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(a, "A"), Site(b, "B"), Site(c, "C"), Unit(unit, a, "SN-1"));
        await admin.PushOneAsync(MergeSite(a, "A", b, Find(a).Seq));
        await admin.PushOneAsync(MergeSite(b, "B", c, Find(b).Seq));
        Assert.Equal((c, c, c), (Find(a).SiteUid, Find(b).SiteUid, Find(unit).SiteUid));
        await admin.PushOneAsync(MergeSite(b, "B", null, Find(b).Seq, 3));
        Assert.Equal((b, b, b), (Find(a).SiteUid, Find(b).SiteUid, Find(unit).SiteUid));
    }

    [Fact]
    public async Task A_merged_unit_follows_the_kept_unit_to_another_site()
    {
        var admin = await AdminAsync();
        var (siteA, siteB, siteC, kept, other, test) = (NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(siteA, "A"), Site(siteB, "B"), Site(siteC, "C"), Unit(kept, siteB, "SN-1"), Unit(other, siteB, "SN-01"), TestSession(test, other, "Complete"));
        await admin.PushOneAsync(MergeUnit(other, kept, Find(other).Seq));
        Assert.Equal((siteB, siteB), (Find(other).SiteUid, Find(test).SiteUid));
        await admin.PushOneAsync(Unit(kept, siteC, "SN-1", Find(kept).Seq, Clock.At(2)));
        Assert.Equal((siteC, siteC, siteC), (Find(kept).SiteUid, Find(other).SiteUid, Find(test).SiteUid));
        await admin.PushOneAsync(MergeUnit(other, null, Find(other).Seq, 3));
        Assert.Equal((siteB, siteB), (Find(other).SiteUid, Find(test).SiteUid));
    }

    [Fact]
    public async Task A_merge_into_itself_another_kind_of_record_or_a_ring_is_refused_with_the_service_version()
    {
        var admin = await AdminAsync();
        var (site, a, b) = (NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(site, "A"), Unit(a, site, "SN-1"), Unit(b, site, "SN-2"));
        var self = await admin.PushOneAsync(MergeUnit(a, a, Find(a).Seq));
        Assert.Equal("rejected invalid", Answer(self));
        Assert.NotNull(self.Payload);
        Assert.Equal("rejected invalid", Answer(await admin.PushOneAsync(MergeUnit(a, site, Find(a).Seq))));
        Assert.Equal("retry missing parent", Answer(await admin.PushOneAsync(MergeUnit(a, NewUid(), Find(a).Seq))));
        Assert.Equal("accepted", Answer(await admin.PushOneAsync(MergeUnit(a, b, Find(a).Seq))));
        Assert.Equal("rejected invalid", Answer(await admin.PushOneAsync(MergeUnit(b, a, Find(b).Seq, 2))));
    }

    [Fact]
    public async Task Only_administrators_and_physicists_merge()
    {
        var admin = await AdminAsync();
        var (site, a, b) = (NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(site, "A"), Unit(a, site, "SN-1"), Unit(b, site, "SN-2"));
        var (client, _) = await AccountAsync(admin, "cli", AccessLevel.Client, site);
        var (trainee, _) = await AccountAsync(admin, "trainee", AccessLevel.Trainee);
        foreach (var who in new[] { client, trainee })
        {
            Assert.Equal("rejected forbidden", Answer(await who.PushOneAsync(MergeUnit(a, b, Find(a).Seq))));
            Assert.Equal("rejected forbidden", Answer(await who.PushOneAsync(Up("Sites", site, Row(("ArchivedDate", "2026-11-08T00:00:00Z")), Find(site).Seq, Clock.At(1)))));
            Assert.Equal("rejected forbidden", Answer(await who.PushOneAsync(Up("HealthSystems", NewUid(), Row(("Name", "Mine"))))));
        }

        var (physicist, _) = await AccountAsync(admin, "physicist", AccessLevel.Physicist);
        Assert.Equal("accepted", Answer(await physicist.PushOneAsync(MergeUnit(a, b, Find(a).Seq))));
    }

    [Fact]
    public async Task The_duplicate_gives_up_its_serial_number_in_the_same_push_and_a_new_kept_unit_may_come_after_it()
    {
        var admin = await AdminAsync();
        var (site, old, kept, test) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(site, "A"), Unit(old, site, "SN-1"), TestSession(test, old));
        var results = (await admin.PushAsync(MergeUnit(old, kept, Find(old).Seq), Unit(kept, site, "SN-1"))).Results;
        Assert.All(results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.Equal(site, Find(test).SiteUid);
    }

    [Fact]
    public async Task The_kept_record_is_not_deleted_while_another_one_is_merged_into_it()
    {
        var admin = await AdminAsync();
        var (site, a, b) = (NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(site, "A"), Unit(a, site, "SN-1"), Unit(b, site, "SN-2"));
        await admin.PushOneAsync(MergeUnit(b, a, Find(b).Seq));
        Assert.Equal(ChangeStatus.Rejected, (await admin.PushOneAsync(Del("Units", a, Find(a).Seq, at: Clock.At(4)))).Status);
        Assert.False(Find(a).Deleted);
    }

    [Fact]
    public async Task An_older_app_changes_the_merged_unit_without_undoing_the_merge()
    {
        var admin = await AdminAsync();
        var (site, a, b, test) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(site, "A"), Unit(a, site, "SN-1"), Unit(b, site, "SN-2"));
        await admin.PushOneAsync(MergeUnit(b, a, Find(b).Seq));
        var older = new SyncDriver(_s, await _s.SignInAsync("admin", device: "old PC")) { CatalogueVersion = 66 };
        Assert.Equal("accepted", Answer(await older.PushOneAsync(Unit(b, site, "SN-2", Find(b).Seq, Clock.At(5), room: "9"))));
        Assert.Equal("accepted", Answer(await older.PushOneAsync(TestSession(test, b))));
        Assert.Contains(a, Find(b).Payload);
        Assert.Contains("\"9\"", Find(b).Payload);
    }

    [Fact]
    public async Task A_client_writes_for_the_kept_site_and_its_pages_read_the_merged_records_there()
    {
        var admin = await AdminAsync();
        var (kept, old, other, unit, dup, test, foreign) = (NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        static PushChange Full(string uid, string site, string serial) =>
            Up("Units", uid, Row(("SiteID", Link(site)), ("SerialNumber", serial), ("Modality", "CT"), ("Make", "Acme"), ("Model", serial), ("Room", "1")));
        await admin.PushAsync(Site(kept, "North Clinic"), Site(old, "N. Clinic"), Site(other, "South Clinic"), Full(unit, kept, "SN-1"), Full(dup, old, "SN-01"), Full(foreign, other, "SN-9"),
            Up("TestSessions", test, Row(("UnitID", Link(dup)), ("Status", "Complete"), ("TestDate", "2026-06-01"), ("Version", 1L)), null, null,
                new JsonObject { ["TestResults"] = new JsonArray(), ["TestSessionInstruments"] = new JsonArray() }));
        var (client, me) = await AccountAsync(admin, "cli", AccessLevel.Client, old);
        await admin.PushOneAsync(MergeSite(old, "N. Clinic", kept, Find(old).Seq));
        await admin.PushOneAsync(MergeUnit(dup, unit, Find(dup).Seq));

        var units = await ReadAsync<ClientUnitsResponse>(client, "/client/units");
        var only = Assert.Single(units.Units);
        Assert.Equal((unit, kept, "North Clinic", new DateOnly(2026, 6, 1)), (only.UnitUid, only.SiteUid, only.SiteName, only.LastTested!.Value));

        PushChange Request(string site, string unitUid) => Up("ClientRequests", NewUid(), Row(("SiteID", Link(site)), ("UnitID", Link(unitUid)), ("Kind", "Visit"),
            ("PreferredFrom", "2026-12-14"), ("PreferredTo", null), ("Note", "Please come"), ("Status", ClientWrites.Open), ("CreatedByUserID", Link(me)), ("CreatedByName", "Jo"),
            ("CreatedDate", "2026-11-08 10:00:00"), ("DecisionNote", null), ("DecidedBy", null), ("DecidedDate", null)));
        Assert.Equal("accepted", Answer(await client.PushOneAsync(Request(kept, unit))));
        Assert.Equal("rejected forbidden", Answer(await client.PushOneAsync(Request(other, foreign))));
    }

    private async Task<T> ReadAsync<T>(SyncDriver driver, string url)
    {
        var response = await _s.GetAsync(url, driver.Session);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }
}
