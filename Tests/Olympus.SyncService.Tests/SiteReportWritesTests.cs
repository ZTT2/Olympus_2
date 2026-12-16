using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// What a site tells the practice about its units and visits (QoL D2): a reported unit change (Q29), a unit marked down or back (Q76) and a visit
/// rating (Q48). The service lets a client account only report: the unit stays as it is until staff change it.
/// </summary>
public sealed class SiteReportWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!, _pat = null!, _client = null!, _other = null!;
    private string _patUid = null!, _me = null!, _otherUid = null!;
    private readonly string _site = NewUid(), _siteB = NewUid(), _unit = NewUid(), _unitB = NewUid(), _session = NewUid(), _delivery = NewUid(), _unread = NewUid();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        PushChange Tested(string uid)
        {
            var test = TestSession(uid, _unit, "Complete", "2026-11-01");
            test.Row!["TestDate"] = uid == _session ? "2026-11-01" : "2026-10-01";
            return test;
        }
        var r = await _admin.PushAsync(Site(_site, "Harbor"), Site(_siteB, "Other"), Unit(_unit, _site, "SN-1"), Unit(_unitB, _siteB, "SN-2"), Tested(_session), Tested(_unread),
            Up("ReportDeliveries", _delivery, Row(("SessionID", Link(_session)), ("SentDate", "2026-11-03"), ("AcknowledgedDate", null))),
            Up("ReportDeliveries", NewUid(), Row(("SessionID", Link(_unread)), ("SentDate", "2026-11-03"), ("AcknowledgedDate", null))));
        Assert.All(r.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
        (_pat, _patUid) = await AccountAsync("pat", AccessLevel.Physicist);
        (_client, _me) = await AccountAsync("cli", AccessLevel.Client);
        (_other, _otherUid) = await AccountAsync("cli2", AccessLevel.Client);
    }

    private async Task<(SyncDriver, string)> AccountAsync(string name, string level)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, name, level, level == AccessLevel.Client ? [_site] : []))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static void Forbidden(ChangeResult result) => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    private JsonObject Stored(string uid) => SyncPayload.Row(JsonNode.Parse(Store.Find(uid)!.Payload)!.AsObject());

    private static string? Text(JsonObject row, string column) => row[column]?.ToString();

    // ------------------------------------------------------------------ an edit on an old row (Q76)

    [Fact]
    public async Task An_offline_edit_of_the_unit_does_not_undo_the_sites_mark_or_the_answer_to_it()
    {
        await SetUpAsync();
        var old = Store.Find(_unit)!.Seq;
        PushChange Edit(long baseSeq, int minute, string? status, string room)
        {
            var unit = Unit(_unit, _site, "SN-1", baseSeq, Clock.At(minute), room: room);
            unit.Row!["ServiceStatus"] = status;
            return unit;
        }
        PushChange Mark(string kind, string by, int minute) => Up("UnitDownMarks", NewUid(), Row(("UnitID", Link(_unit)), ("Kind", kind), ("Note", "No X-rays"),
            ("MarkedByUserID", Link(by)), ("MarkedByName", "x"), ("MarkedDate", "2026-11-08 10:00:00"), ("ReceivedDate", null)), null, Clock.At(minute));

        var down = Mark(SiteReportWrites.Down, _me, 1);
        Accepted(await _client.PushOneAsync(down));
        Accepted(await _admin.PushOneAsync(Edit(Store.Find(_unit)!.Seq, 2, "Out of service", "1")));
        Accepted(await _pat.PushOneAsync(Mark(SiteReportWrites.Confirmed, _patUid, 2)));

        // A room corrected offline, on the row from before all this: the room changes, the rest stays.
        Accepted(await _admin.PushOneAsync(Edit(old, 5, null, "7")));
        Assert.Equal(("7", "Out of service"), (Text(Stored(_unit), "Room"), Text(Stored(_unit), "ServiceStatus")));
        Assert.False(Store.Find(down.Uid!)!.Deleted);

        // Who saw the answer changes the status, and a retirement wins from any row.
        Accepted(await _admin.PushOneAsync(Edit(Store.Find(_unit)!.Seq, 6, null, "7")));
        Assert.Null(Text(Stored(_unit), "ServiceStatus"));
        Accepted(await _admin.PushOneAsync(Edit(old, 7, "Retired", "7")));
        Assert.Equal("Retired", Text(Stored(_unit), "ServiceStatus"));
    }

    // ------------------------------------------------------------------ Q29

    private PushChange Change(string kind, string? unit = null, params (string Column, JsonNode? Value)[] more)
    {
        var row = Row(("SiteID", Link(_site)), ("UnitID", unit is null ? null : Link(unit)), ("Kind", kind), ("Note", "New scanner since Monday"), ("Status", ClientWrites.Open),
            ("CreatedByUserID", Link(_me)), ("CreatedByName", "someone else"), ("CreatedDate", "2026-11-08 10:00:00"), ("EventDate", "2026-11-06"));
        foreach (var (column, value) in more) row[column] = value?.DeepClone();
        return Up("ClientRequests", NewUid(), row);
    }

    private static readonly (string, JsonNode?)[] NewUnit = [("Modality", "CT"), ("Make", "Example"), ("Model", "One"), ("SerialNumber", "X1"), ("Room", "3")];

    [Fact]
    public async Task A_client_reports_a_unit_change_and_the_unit_register_stays_as_it_is()
    {
        await SetUpAsync();
        var before = Store.Find(_unit)!.Seq;
        var added = Change(SiteReportWrites.UnitAdded, null, NewUnit);
        Accepted(await _client.PushOneAsync(added));
        Accepted(await _client.PushOneAsync(Change(SiteReportWrites.UnitRemoved, _unit)));
        Accepted(await _client.PushOneAsync(Change(SiteReportWrites.UnitReplaced, _unit, NewUnit)));
        Assert.Equal("cli", Text(Stored(added.Uid!), "CreatedByName"));
        Assert.Equal(before, Store.Find(_unit)!.Seq);
        Assert.Equal(2, Store.LiveRows("Units").Count);

        // The client can not say itself that staff accepted it, nor touch the register.
        Forbidden(await _client.PushOneAsync(Up("ClientRequests", added.Uid!, Row(("Status", SiteReportWrites.Accepted)), Store.Find(added.Uid!)!.Seq, Clock.At(1))));
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitAdded, null, [.. NewUnit, ("Status", SiteReportWrites.Accepted)])));
        Forbidden(await _client.PushOneAsync(Unit(_unit, _site, "SN-1", before, Clock.At(1), room: "9")));
        Forbidden(await _client.PushOneAsync(Unit(NewUid(), _site, "SN-9")));
        Accepted(await _pat.PushOneAsync(Up("ClientRequests", added.Uid!, Row(("Status", SiteReportWrites.Accepted), ("UnitID", Link(_unit))), Store.Find(added.Uid!)!.Seq, Clock.At(2))));
        // Accepted is final for the site.
        Forbidden(await _client.PushOneAsync(Up("ClientRequests", added.Uid!, Row(("Status", ClientWrites.Withdrawn)), Store.Find(added.Uid!)!.Seq, Clock.At(3))));
    }

    [Fact]
    public async Task A_reported_unit_change_needs_its_parts_and_only_those()
    {
        await SetUpAsync();
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitAdded)));                                        // no unit described
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitAdded, _unit, NewUnit)));                        // names an old one
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitRemoved)));                                      // which one?
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitRemoved, _unit, NewUnit)));
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitRemoved, _unitB)));                              // another site's
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitAdded, null, [.. NewUnit, ("Modality", "Warp core")])));
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitAdded, null, [.. NewUnit, ("Make", new string('x', 101))])));
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitAdded, null, [.. NewUnit, ("EventDate", "soon")])));
        Forbidden(await _client.PushOneAsync(Change(SiteReportWrites.UnitAdded, null, [.. NewUnit, ("CreatedByUserID", Link(_otherUid))])));
        Forbidden(await _client.PushOneAsync(Change("Visit", null, NewUnit)));                                            // a visit request carries no unit details
        Forbidden(await _client.PushOneAsync(Change("Unit exploded", _unit)));
    }

    [Fact]
    public async Task An_app_from_before_the_reports_does_not_get_one_and_gets_it_after_its_update()
    {
        await SetUpAsync();
        var report = Change(SiteReportWrites.UnitRemoved, _unit);
        Accepted(await _client.PushOneAsync(report));
        _pat.CatalogueVersion = 68;
        Assert.DoesNotContain(await _pat.PullAllAsync(), c => c.Uid == report.Uid);
        _pat.CatalogueVersion = SyncSchema.Version;
        Assert.Contains(await _pat.PullAllAsync(), c => c.Uid == report.Uid && c.Op == SyncOp.Upsert);
    }

    // ------------------------------------------------------------------ Q76

    private static PushChange Mark(string unit, string by, string kind = SiteReportWrites.Down, string? note = "Tube fault", string? received = null, string? uid = null) =>
        Up("UnitDownMarks", uid ?? NewUid(), Row(("UnitID", Link(unit)), ("Kind", kind), ("Note", note), ("MarkedByUserID", Link(by)), ("MarkedByName", "someone else"),
            ("MarkedDate", "2026-11-08 10:00:00"), ("ReceivedDate", received)));

    [Fact]
    public async Task A_client_marks_its_unit_down_and_back_and_only_staff_confirm_it()
    {
        await SetUpAsync();
        var down = Mark(_unit, _me, received: "2020-01-01T00:00:00Z");
        Accepted(await _client.PushOneAsync(down));
        var stored = Stored(down.Uid!);
        Assert.Equal("cli", Text(stored, "MarkedByName"));
        Assert.Equal(ClientWrites.Stamp(_s.Time.GetUtcNow()), Text(stored, "ReceivedDate"));   // the service's time, never the client's
        Accepted(await _client.PushOneAsync(Mark(_unit, _me, SiteReportWrites.Back, null)));

        Forbidden(await _client.PushOneAsync(Mark(_unitB, _me)));                                   // another site
        Forbidden(await _client.PushOneAsync(Mark(_unit, _otherUid)));                              // another person
        Forbidden(await _client.PushOneAsync(Mark(_unit, _me, note: null)));                        // no reason
        Forbidden(await _client.PushOneAsync(Mark(_unit, _me, note: "  ")));
        foreach (var answer in new[] { SiteReportWrites.Confirmed, SiteReportWrites.NotDown, SiteReportWrites.Returned })
            Forbidden(await _client.PushOneAsync(Mark(_unit, _me, answer)));                        // the practice's words
        Forbidden(await _client.PushOneAsync(Up("UnitDownMarks", down.Uid!, Row(("Note", "never mind")), Store.Find(down.Uid!)!.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Rejected, (await _client.PushOneAsync(Del("UnitDownMarks", down.Uid!, Store.Find(down.Uid!)!.Seq))).Status);
        // What pauses due dates is the unit's own status, which a client can not write.
        Forbidden(await _client.PushOneAsync(Up("Units", _unit, Row(("ServiceStatus", "Out of service")), Store.Find(_unit)!.Seq, Clock.At(1))));

        Accepted(await _pat.PushOneAsync(Mark(_unit, _patUid, SiteReportWrites.Confirmed, null)));
        Forbidden(await _pat.PushOneAsync(Mark(_unit, _patUid)));                                   // staff never mark in a site's name
        Forbidden(await _pat.PushOneAsync(Mark(_unit, _me, SiteReportWrites.Confirmed, null)));
        Forbidden(await _admin.PushOneAsync(Up("UnitDownMarks", down.Uid!, Row(("Note", "changed")), Store.Find(down.Uid!)!.Seq, Clock.At(1))));
        Assert.Equal(ChangeStatus.Rejected, (await _pat.PushOneAsync(Del("UnitDownMarks", down.Uid!, Store.Find(down.Uid!)!.Seq))).Status);
    }

    [Fact]
    public async Task A_unit_with_marks_the_deleting_app_does_not_know_is_deleted_all_the_same()
    {
        await SetUpAsync();
        var mark = Mark(_unitB, _patUid, SiteReportWrites.Confirmed, null);
        Accepted(await _pat.PushOneAsync(mark));
        _admin.CatalogueVersion = 68;
        Accepted(await _admin.PushOneAsync(Del("Units", _unitB, Store.Find(_unitB)!.Seq, at: Clock.At(5))));
        Assert.True(Store.Find(_unitB)!.Deleted);
        Assert.True(Store.Find(mark.Uid!)!.Deleted);

        // An app that knows them names them itself, so one it never saw still keeps the unit.
        var unseen = Mark(_unit, _me);
        Accepted(await _client.PushOneAsync(unseen));
        Assert.Equal(ChangeStatus.Rejected, (await _pat.PushOneAsync(Del("Units", _unit, Store.Find(_unit)!.Seq, at: Clock.At(5)))).Status);
        Assert.False(Store.Find(_unit)!.Deleted);
    }

    // ------------------------------------------------------------------ Q48

    private PushChange Rating(string by, string session, string visit = "2026-11-01", JsonNode? stars = null, string? comment = "Quick and clear", string? uid = null) =>
        Up("VisitRatings", uid ?? NewUid(), Row(("SiteID", Link(_site)), ("SessionID", Link(session)), ("VisitDate", visit), ("Stars", stars ?? 4), ("Comment", comment),
            ("RatedByUserID", Link(by)), ("RatedByName", "x"), ("RatedDate", "2026-11-08T10:00:00Z")));

    private async Task AcknowledgeAsync() =>
        Accepted(await _client.PushOneAsync(Up("ReportDeliveries", _delivery, Row(("AcknowledgedDate", "2026-11-08")), Store.Find(_delivery)!.Seq, Clock.At(1))));

    [Fact]
    public async Task A_contact_rates_a_visit_once_after_the_report_is_acknowledged_and_changes_it_for_seven_days()
    {
        await SetUpAsync();
        Forbidden(await _client.PushOneAsync(Rating(_me, _session)));   // nobody acknowledged the report
        await AcknowledgeAsync();
        var mine = Rating(_me, _session);
        Accepted(await _client.PushOneAsync(mine));
        Assert.Equal(ClientWrites.Stamp(_s.Time.GetUtcNow()), Text(Stored(mine.Uid!), "RatedDate"));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Duplicate), Result(await _client.PushOneAsync(Rating(_me, _session))));   // one for each visit and contact
        Accepted(await _other.PushOneAsync(Rating(_otherUid, _session, stars: 2)));

        Forbidden(await _client.PushOneAsync(Rating(_me, _unread, "2026-10-01")));              // sent, not acknowledged
        Forbidden(await _other.PushOneAsync(Rating(_otherUid, _session, "2026-11-02")));        // not the day of that test
        Forbidden(await _other.PushOneAsync(Rating(_me, _session)));                            // in another's name
        foreach (var stars in new JsonNode[] { 0, 6, 3.5, "5" }) Forbidden(await _client.PushOneAsync(Edit(mine.Uid!, stars)));
        Forbidden(await _client.PushOneAsync(Edit(mine.Uid!, 5, ("Comment", new string('x', SiteReportWrites.MaxCommentLength + 1)))));
        Forbidden(await _client.PushOneAsync(Edit(mine.Uid!, 5, ("RatedDate", "2026-12-01T00:00:00Z"))));   // can not make the 7 days longer
        Forbidden(await _other.PushOneAsync(Edit(mine.Uid!, 1)));

        _s.Time.Advance(TimeSpan.FromDays(6));
        _client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC 2"));
        Accepted(await _client.PushOneAsync(Edit(mine.Uid!, 5)));
        _s.Time.Advance(TimeSpan.FromDays(2));
        _client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC 3"));
        Forbidden(await _client.PushOneAsync(Edit(mine.Uid!, 1)));
        Assert.Equal("5", Text(Stored(mine.Uid!), "Stars"));

        static (string, string?) Result(ChangeResult r) => (r.Status, r.Reason);
        PushChange Edit(string uid, JsonNode stars, params (string, JsonNode?)[] more) =>
            Up("VisitRatings", uid, Row([("Stars", stars), .. more]), Store.Find(uid)!.Seq, _s.Time.GetUtcNow());
    }

    /// <summary>A site merged into another (Q72) is the same site for a contact: one visit, one rating, whichever of the two sites the rating names.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_visit_at_a_merged_site_is_rated_once(bool ratedBefore)
    {
        await SetUpAsync();
        await AcknowledgeAsync();
        if (ratedBefore) Accepted(await _client.PushOneAsync(Rating(_me, _session)));
        // The site was entered twice: Harbor goes into the other one. The contact is assigned to both.
        Accepted(await _admin.PushOneAsync(User(_me, "cli", AccessLevel.Client, _site, _siteB) with { BaseSeq = Store.Find(_me)!.Seq, ChangedAt = Clock.At(2) }));
        var merged = Site(_site, "Harbor", Store.Find(_site)!.Seq, Clock.At(3));
        merged.Row!["MergedIntoID"] = Link(_siteB);
        merged.Row["MergedDate"] = "2026-11-08 10:00:00";
        merged.Row["MergedBy"] = "admin";
        Accepted(await _admin.PushOneAsync(merged));

        PushChange At(string site)
        {
            var rating = Rating(_me, _session);
            rating.Row!["SiteID"] = Link(site);
            return rating;
        }
        Assert.Equal(ChangeStatus.Rejected, (await _client.PushOneAsync(At(_site))).Status);
        Assert.Equal(ratedBefore ? ChangeStatus.Rejected : ChangeStatus.Accepted, (await _client.PushOneAsync(At(_siteB))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await _client.PushOneAsync(At(_site))).Status);
        Assert.Single(Store.LiveRows("VisitRatings"));
    }

    [Fact]
    public async Task Nobody_deletes_a_mark_or_a_rating_on_its_own_and_it_goes_with_its_unit_or_site()
    {
        await SetUpAsync();
        await AcknowledgeAsync();
        var (rating, mark) = (Rating(_me, _session), Up("UnitDownMarks", NewUid(), Row(("UnitID", Link(_unitB)), ("Kind", SiteReportWrites.Down), ("Note", "x"),
            ("MarkedByUserID", Link(_me)), ("MarkedByName", "x"), ("MarkedDate", "2026-11-08 10:00:00"), ("ReceivedDate", null))));
        Accepted(await _admin.PushOneAsync(User(_me, "cli", AccessLevel.Client, _site, _siteB) with { BaseSeq = Store.Find(_me)!.Seq, ChangedAt = Clock.At(2) }));
        Accepted(await _client.PushOneAsync(rating));
        Accepted(await _client.PushOneAsync(mark));
        foreach (var staff in new[] { _pat, _admin })
            foreach (var (table, uid) in new[] { ("VisitRatings", rating.Uid!), ("UnitDownMarks", mark.Uid!) })
            {
                Assert.Equal(ChangeStatus.Rejected, (await staff.PushOneAsync(Del(table, uid, Store.Find(uid)!.Seq, at: Clock.At(5)))).Status);
                Assert.False(Store.Find(uid)!.Deleted);
            }

        var group = await _admin.PushAsync(Del("UnitDownMarks", mark.Uid!, Store.Find(mark.Uid!)!.Seq, _unitB, Clock.At(6)),
            Del("Units", _unitB, Store.Find(_unitB)!.Seq, at: Clock.At(6)));
        Assert.All(group.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.True(Store.Find(mark.Uid!)!.Deleted);
    }

    /// <summary>
    /// Marks must go in the delete group of their unit, for an administrator too: a group near the most the service takes goes through. (A site with
    /// a rating has a signed report, so it is never deleted at all.)
    /// </summary>
    [Fact]
    public async Task A_very_large_site_is_deleted_with_its_marks()
    {
        await SetUpAsync();
        var site = NewUid();
        Accepted(await _admin.PushOneAsync(Site(site, "Large")));
        PushChange Mark(string unit, string kind) => Up("UnitDownMarks", NewUid(), Row(("UnitID", Link(unit)), ("Kind", kind), ("Note", "No X-rays"),
            ("MarkedByUserID", Link(_patUid)), ("MarkedByName", "x"), ("MarkedDate", "2026-11-08 10:00:00"), ("ReceivedDate", null)), null, Clock.At(1));
        var units = Enumerable.Range(0, 640).Select(i => Unit(NewUid(), site, "L-" + i)).ToList();
        foreach (var batch in units.Chunk(PushRequest.MaxUpserts)) Assert.All((await _admin.PushAsync(batch)).Results, Accepted);
        foreach (var kind in new[] { SiteReportWrites.Confirmed, SiteReportWrites.Returned })
            foreach (var batch in units.Chunk(PushRequest.MaxUpserts)) Assert.All((await _pat.PushAsync(batch.Select(u => Mark(u.Uid!, kind)).ToArray())).Results, Accepted);

        var marks = Store.LiveRows("UnitDownMarks").Select(r => Store.Find(r.Uid)!).ToList();
        Assert.Equal(1280, marks.Count);
        var below = new List<PushChange> { Del("Sites", site, Store.Find(site)!.Seq, at: Clock.At(6)) };
        below.AddRange(marks.Select(m => Del("UnitDownMarks", m.Uid, m.Seq, m.ParentUid, Clock.At(6))));
        below.AddRange(units.Select(u => Del("Units", u.Uid!, Store.Find(u.Uid!)!.Seq, site, Clock.At(6))));
        Assert.InRange(below.Count, 1900, PushRequest.MaxDeleteMarkers);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var answer = await _admin.PushAsync([.. below]);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), $"The delete took {watch.Elapsed.TotalSeconds:0} s.");
        TestContext.Current.TestOutputHelper?.WriteLine($"{below.Count} records deleted in {watch.Elapsed.TotalSeconds:0.0} s");
        Assert.All(answer.Results, Accepted);
        Assert.Empty(Store.LiveRows("UnitDownMarks"));
        Assert.DoesNotContain(Store.LiveRows("Units"), u => u.SiteUid == site);
    }

    [Fact]
    public async Task A_contact_gets_only_its_own_ratings_and_staff_write_none()
    {
        await SetUpAsync();
        await AcknowledgeAsync();
        var (mine, others) = (Rating(_me, _session), Rating(_otherUid, _session, stars: 1));
        Accepted(await _client.PushOneAsync(mine));
        Accepted(await _other.PushOneAsync(others));
        Assert.Equal([mine.Uid!], (await _client.PullAllAsync()).Where(c => c.Table == "VisitRatings").Select(c => c.Uid));
        Assert.Equal(2, (await _pat.PullAllAsync()).Count(c => c.Table == "VisitRatings"));

        foreach (var staff in new[] { _pat, _admin })
        {
            Forbidden(await staff.PushOneAsync(Rating(_patUid, _session)));
            Forbidden(await staff.PushOneAsync(Up("VisitRatings", others.Uid!, Row(("Stars", 5)), Store.Find(others.Uid!)!.Seq, Clock.At(9))));
        }
        Assert.Equal(ChangeStatus.Rejected, (await _pat.PushOneAsync(Del("VisitRatings", others.Uid!, Store.Find(others.Uid!)!.Seq))).Status);
    }
}
