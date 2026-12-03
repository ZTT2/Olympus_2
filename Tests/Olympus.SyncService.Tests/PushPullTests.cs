using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Push and pull through the HTTP API (design §6, §8, §16.3, §16.7 2): sequence numbers, batch replay, parents, duplicates,
/// conflicts, delete groups and restores, insert-only changes, patient fields, and the resolver table driven end to end.
/// </summary>
public sealed class PushPullTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    /// <summary>An administrator, signed in, whose synced Users record is linked to the account.</summary>
    private async Task<SyncDriver> AdminAsync(string name = "admin")
    {
        _s.AddAccount(name, AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync(name));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(NewUid(), name, AccessLevel.Administrator))).Status);
        return admin;
    }

    /// <summary>Another account of <paramref name="level"/>, linked by a Users record the administrator pushes.</summary>
    private async Task<(SyncDriver Driver, string UserUid)> AccountAsync(SyncDriver admin, string name, string level, params string[] sites)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(uid, name, level, sites))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static string Status(ChangeResult r) => r.Status + (r.Reason is null ? "" : " " + r.Reason);

    // ------------------------------------------------------------------ basics

    [Fact]
    public async Task Pushed_records_get_increasing_numbers_and_come_back_in_order()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        var unit = NewUid();
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"));
        Assert.All(r.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
        Assert.True(r.Results[1].Seq > r.Results[0].Seq);

        var pulled = await admin.PullAllAsync();
        var mine = pulled.Where(c => c.Uid == site || c.Uid == unit).ToList();
        Assert.Equal([site, unit], mine.Select(c => c.Uid));
        Assert.Equal("SN-1", mine[1].Row!["SerialNumber"]!.GetValue<string>());
        Assert.Equal(site, mine[1].Row!["SiteID"]!["uid"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_page_says_when_there_is_more()
    {
        var admin = await AdminAsync();
        for (var i = 0; i < 5; i++) await admin.PushOneAsync(Site(NewUid(), "Site " + i));
        var page = await admin.PullAsync(0, limit: 2);
        Assert.Equal(2, page.Changes.Count);
        Assert.True(page.More);
        Assert.Equal(page.Changes[^1].Seq, page.LastSeq);
        var rest = await admin.PullAllAsync(page.LastSeq);
        Assert.Equal(4, rest.Count);   // three sites and the administrator's Users record came first
    }

    [Fact]
    public async Task A_repeated_batch_gets_the_stored_answer_and_changes_nothing()
    {
        var admin = await AdminAsync();
        var batch = admin.NextBatchId();
        var first = await admin.PushBatchAsync(batch, Site(NewUid(), "North"));
        var seq = _s.Get<IRowStore>().CurrentSeq();
        var again = await admin.PushBatchAsync(batch, Site(NewUid(), "Somewhere else"));
        Assert.Equal(first.Results.Single().Seq, again.Results.Single().Seq);
        Assert.Equal(seq, _s.Get<IRowStore>().CurrentSeq());
    }

    [Fact]
    public async Task A_batch_id_of_another_device_is_refused()
    {
        var admin = await AdminAsync();
        var response = await admin.PushRawAsync("some-other-device:1", Site(NewUid(), "North"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_batch", await _s.ErrorOf(response));
    }

    [Fact]
    public async Task A_record_whose_parent_is_not_on_the_server_is_retried()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        var r = await admin.PushOneAsync(Unit(NewUid(), site, "SN-1"));
        Assert.Equal(ChangeStatus.Retry, r.Status);
        Assert.Equal(site, r.OtherUid);
        Assert.Null(_s.Get<IRowStore>().Find(r.Uid));
    }

    [Fact]
    public async Task A_second_record_with_the_same_natural_key_is_a_duplicate()
    {
        var admin = await AdminAsync();
        var first = NewUid();
        await admin.PushOneAsync(Site(first, "North"));
        var r = await admin.PushOneAsync(Site(NewUid(), " north "));
        Assert.Equal("rejected duplicate", Status(r));
        Assert.Equal(first, r.OtherUid);
    }

    [Fact]
    public async Task Patient_fields_and_local_keys_are_refused()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        await admin.PushOneAsync(Site(site, "North"));
        var report = Row(("SiteID", Link(site)), ("ExamType", "CT"), ("PatientName", "Doe^Jane"));
        Assert.Equal("rejected invalid", Status(await admin.PushOneAsync(Up("DoseReports", NewUid(), report))));
        Assert.Equal("rejected invalid", Status(await admin.PushOneAsync(Up("Sites", NewUid(), Row(("ID", 4), ("SiteName", "South"))))));
        var clean = Row(("SiteID", Link(site)), ("ExamType", "CT"), ("ExamDate", "2026"));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Up("DoseReports", NewUid(), clean))).Status);
    }

    [Fact]
    public async Task An_identical_payload_keeps_its_number()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        var first = await admin.PushOneAsync(Site(site, "North"));
        var again = await admin.PushOneAsync(Site(site, "North", baseSeq: first.Seq));
        Assert.Equal(first.Seq, again.Seq);
    }

    [Fact]
    public async Task A_partial_push_changes_only_the_columns_it_sends()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        var first = await admin.PushOneAsync(Site(site, "North"));
        await admin.PushOneAsync(Up("Sites", site, Row(("City", "Nome")), first.Seq));
        var stored = JsonNode.Parse(_s.Get<IRowStore>().Find(site)!.Payload)!["row"]!;
        Assert.Equal("North", stored["SiteName"]!.GetValue<string>());
        Assert.Equal("Nome", stored["City"]!.GetValue<string>());
    }

    // ------------------------------------------------------------------ conflicts (§8.1, §8.2)

    [Fact]
    public async Task Two_offline_edits_of_one_unit_the_later_wins_and_the_loser_is_kept()
    {
        var admin = await AdminAsync();
        var (pat, _) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        var site = NewUid();
        var unit = NewUid();
        var created = (await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"))).Results[1];

        var later = await pat.PushOneAsync(Unit(unit, site, "SN-1", baseSeq: created.Seq, at: Clock.At(5), room: "Pat's room"));
        Assert.Equal(ChangeStatus.Accepted, later.Status);
        var earlier = await admin.PushOneAsync(Unit(unit, site, "SN-1", baseSeq: created.Seq, at: Clock.At(2), room: "Admin's room"));
        Assert.Equal(ChangeStatus.Lost, earlier.Status);
        Assert.Equal("Pat's room", earlier.Payload!["row"]!["Room"]!.GetValue<string>());
        Assert.Equal(later.Seq, earlier.Seq);
        Assert.Equal(1, Count("SELECT COUNT(*) FROM Conflicts WHERE Uid = $u AND Kind = 'lost'", unit));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM RowHistory WHERE Uid = $u AND Reason = 'lost'", unit));
    }

    [Fact]
    public async Task The_resolver_table_holds_through_the_API_for_test_sessions()
    {
        var admin = await AdminAsync();
        var (site, unit) = (NewUid(), NewUid());
        await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"));
        var s = NewUid();
        var draft = await admin.PushOneAsync(TestSession(s, unit));
        var signed = await admin.PushOneAsync(TestSession(s, unit, "Complete", "2026-11-08", baseSeq: draft.Seq, at: Clock.At(1)));
        Assert.Equal(ChangeStatus.Accepted, signed.Status);

        // A draft edit made offline before the signature loses, whatever its time.
        Assert.Equal("lost", Status(await admin.PushOneAsync(TestSession(s, unit, notes: "late draft", baseSeq: draft.Seq, at: Clock.At(4)))));
        // A second signature of the same draft is a signed conflict, kept in the conflicts list.
        Assert.Equal("rejected signed conflict",
            Status(await admin.PushOneAsync(TestSession(s, unit, "Complete", "2026-11-08", notes: "other signature", baseSeq: draft.Seq, at: Clock.At(4)))));
        // An amendment on the latest version is accepted; a second amendment of the same version is not.
        var amended = await admin.PushOneAsync(TestSession(s, unit, "Complete", "2026-11-08", version: 2, notes: "amended", baseSeq: signed.Seq, at: Clock.At(5)));
        Assert.Equal(ChangeStatus.Accepted, amended.Status);
        Assert.Equal("rejected amendment conflict",
            Status(await admin.PushOneAsync(TestSession(s, unit, "Complete", "2026-11-08", version: 2, notes: "other amendment", baseSeq: signed.Seq, at: Clock.At(6)))));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM Conflicts WHERE Uid = $u AND Kind = 'signed conflict'", s));
        Assert.Equal(2, Count("SELECT COUNT(*) FROM RowHistory WHERE Uid = $u AND Reason = 'replaced'", s));   // every accepted version is kept: two replaced, the third is current
    }

    [Fact]
    public async Task Shielding_designs_through_the_API_lock_when_Approved_and_still_archive()
    {
        var admin = await AdminAsync();
        var (site, unit) = (NewUid(), NewUid());
        await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"));
        var d = NewUid();
        var draft = await admin.PushOneAsync(Design(d, unit, "Draft"));
        var approved = await admin.PushOneAsync(Design(d, unit, "Approved", baseSeq: draft.Seq, at: Clock.At(1)));
        Assert.Equal("lost", Status(await admin.PushOneAsync(Design(d, unit, "Draft", notes: "x", baseSeq: draft.Seq, at: Clock.At(9)))));
        var archived = await admin.PushOneAsync(Design(d, unit, "Archived", baseSeq: approved.Seq, at: Clock.At(2), modified: "m2"));
        Assert.Equal(ChangeStatus.Accepted, archived.Status);
        var reopened = await admin.PushOneAsync(Design(d, unit, "Draft", baseSeq: archived.Seq, at: Clock.At(3), modified: "m3"));
        Assert.Equal(ChangeStatus.Accepted, reopened.Status);
    }

    // ------------------------------------------------------------------ delete groups and restores (§8.4)

    [Fact]
    public async Task A_unit_with_a_signed_session_is_not_deleted_and_the_group_comes_back()
    {
        var admin = await AdminAsync();
        var (site, unit, s) = (NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"), TestSession(s, unit, "Complete", "2026-11-08"));
        var answer = await admin.PushAsync(Del("Units", unit, r.Results[1].Seq, site), Del("TestSessions", s, r.Results[2].Seq, unit));
        Assert.All(answer.Results, x => Assert.Equal("rejected signed delete", Status(x)));
        var top = answer.Results.Single(x => x.Uid == unit);
        Assert.Equal(new[] { unit, s }.Order(), top.Restored!.Select(c => c.Uid).Order());
        Assert.False(_s.Get<IRowStore>().Find(unit)!.Deleted);
        Assert.False(_s.Get<IRowStore>().Find(s)!.Deleted);
    }

    [Fact]
    public async Task A_delete_that_misses_a_session_another_physicist_added_is_stale()
    {
        var admin = await AdminAsync();
        var (pat, _) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        var (site, unit) = (NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"));
        var added = NewUid();
        await pat.PushOneAsync(TestSession(added, unit));

        var answer = await admin.PushOneAsync(Del("Units", unit, r.Results[1].Seq, site));
        Assert.Equal("rejected stale delete", Status(answer));
        Assert.Contains(answer.Restored!, c => c.Uid == added);
        Assert.False(_s.Get<IRowStore>().Find(unit)!.Deleted);
    }

    [Fact]
    public async Task An_Approved_design_is_deleted_with_its_unit()
    {
        var admin = await AdminAsync();
        var (site, unit, d) = (NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"), Design(d, unit, "Approved"));
        var answer = await admin.PushAsync(Del("Units", unit, r.Results[1].Seq, site), Del("ShieldingDesigns", d, r.Results[2].Seq, unit));
        Assert.All(answer.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
        Assert.True(_s.Get<IRowStore>().Find(d)!.Deleted);
    }

    // A verification's parent is its unit, so it is its own delete group; it points at its design through a required link.
    private static PushChange Verification(string uid, string unitUid, string designUid) =>
        Up("ShieldingVerifications", uid, Row(("UnitID", Link(unitUid)), ("DesignID", Link(designUid)), ("Status", "Draft"), ("Version", 1)));

    [Fact]
    public async Task A_design_with_a_live_verification_made_elsewhere_is_not_deleted_and_comes_back()
    {
        var admin = await AdminAsync();
        var (pat, _) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        var (site, unit, d, v) = (NewUid(), NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"), Design(d, unit, "Draft"));
        Assert.Equal(ChangeStatus.Accepted, (await pat.PushOneAsync(Verification(v, unit, d))).Status);

        var answer = await admin.PushOneAsync(Del("ShieldingDesigns", d, r.Results[2].Seq, unit));
        Assert.Equal("rejected still linked", Status(answer));
        Assert.Contains(answer.Restored!, c => c.Uid == d);
        Assert.False(_s.Get<IRowStore>().Find(d)!.Deleted);
        Assert.False(_s.Get<IRowStore>().Find(v)!.Deleted);
    }

    [Fact]
    public async Task A_design_deleted_with_its_verifications_in_one_batch_goes_whatever_the_order()
    {
        var admin = await AdminAsync();
        var (site, unit, d, v) = (NewUid(), NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"), Design(d, unit, "Draft"), Verification(v, unit, d));

        // The design's marker comes first: its verification's group must be judged before it.
        var answer = await admin.PushAsync(Del("ShieldingDesigns", d, r.Results[2].Seq, unit), Del("ShieldingVerifications", v, r.Results[3].Seq, unit));
        Assert.All(answer.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
        Assert.True(_s.Get<IRowStore>().Find(d)!.Deleted);
        Assert.True(_s.Get<IRowStore>().Find(v)!.Deleted);
    }

    [Fact]
    public async Task A_design_whose_verification_delete_is_refused_in_the_same_batch_stays_too()
    {
        var admin = await AdminAsync();
        var (site, unit, d, v) = (NewUid(), NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"), Design(d, unit, "Draft"), Verification(v, unit, d));

        // A stale base for the verification refuses its group, so the design still has a live verification.
        var answer = await admin.PushAsync(Del("ShieldingDesigns", d, r.Results[2].Seq, unit), Del("ShieldingVerifications", v, r.Results[3].Seq - 1, unit));
        Assert.Equal("rejected stale delete", Status(answer.Results.Single(x => x.Uid == v)));
        Assert.Equal("rejected still linked", Status(answer.Results.Single(x => x.Uid == d)));
        Assert.False(_s.Get<IRowStore>().Find(d)!.Deleted);
    }

    [Fact]
    public async Task A_design_whose_verification_was_deleted_before_is_deleted()
    {
        var admin = await AdminAsync();
        var (site, unit, d, v) = (NewUid(), NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"), Design(d, unit, "Draft"), Verification(v, unit, d));
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Del("ShieldingVerifications", v, r.Results[3].Seq, unit))).Status);

        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Del("ShieldingDesigns", d, r.Results[2].Seq, unit))).Status);
        Assert.True(_s.Get<IRowStore>().Find(d)!.Deleted);
    }

    [Fact]
    public void Every_required_link_to_a_design_is_known_and_a_childs_link_to_its_root_is_not()
    {
        var links = SyncSchema.RequiredLinksTo("ShieldingDesigns");
        Assert.Contains(new RequiredLink("ShieldingVerifications", null, "DesignID"), links);
        Assert.DoesNotContain(links, l => l.ChildTable == "ShieldingBarriers");
    }

    [Fact]
    public async Task An_edit_of_a_deleted_record_restores_its_whole_group_with_new_numbers()
    {
        var admin = await AdminAsync();
        var (pat, _) = await AccountAsync(admin, "pat", AccessLevel.Physicist);
        var (site, unit, s) = (NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"), TestSession(s, unit, notes: "draft"));
        var deleted = await admin.PushAsync(Del("Units", unit, r.Results[1].Seq, site), Del("TestSessions", s, r.Results[2].Seq, unit));
        Assert.All(deleted.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));

        // Pat edited the session offline, with the payload unchanged except the notes; the edit brings back the unit too.
        var edit = await pat.PushOneAsync(TestSession(s, unit, notes: "edited offline", baseSeq: r.Results[2].Seq, at: Clock.At(10)));
        Assert.Equal(ChangeStatus.Accepted, edit.Status);
        var store = _s.Get<IRowStore>();
        Assert.False(store.Find(unit)!.Deleted);
        Assert.True(store.Find(unit)!.Seq > deleted.Results.Max(x => x.Seq!.Value));
    }

    [Fact]
    public async Task A_restore_with_an_unchanged_payload_still_gets_a_new_number()
    {
        var admin = await AdminAsync();
        var site = NewUid();
        var created = await admin.PushOneAsync(Site(site, "North"));
        var deleted = await admin.PushOneAsync(Del("Sites", site, created.Seq));
        var restored = await admin.PushOneAsync(Site(site, "North", baseSeq: created.Seq, at: Clock.At(5)));
        Assert.Equal(ChangeStatus.Accepted, restored.Status);
        Assert.True(restored.Seq > deleted.Seq);
        Assert.False(_s.Get<IRowStore>().Find(site)!.Deleted);
    }

    [Fact]
    public async Task An_ancestor_in_another_delete_group_comes_back_alone()
    {
        var admin = await AdminAsync();
        var (site, unit1, unit2) = (NewUid(), NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit1, site, "SN-1"), Unit(unit2, site, "SN-2"));
        await admin.PushOneAsync(Del("Units", unit1, r.Results[1].Seq, site));                                          // group 1: unit 1
        await admin.PushAsync(Del("Sites", site, r.Results[0].Seq), Del("Units", unit2, r.Results[2].Seq, site));        // group 2: site and unit 2

        var edit = await admin.PushOneAsync(Unit(unit1, site, "SN-1", baseSeq: r.Results[1].Seq, at: Clock.At(10), room: "back"));
        Assert.Equal(ChangeStatus.Accepted, edit.Status);
        var store = _s.Get<IRowStore>();
        Assert.False(store.Find(site)!.Deleted);    // the chain
        Assert.True(store.Find(unit2)!.Deleted);    // not the rest of the site's group
    }

    [Fact]
    public async Task A_restore_that_would_take_a_live_serial_number_restores_nothing()
    {
        var admin = await AdminAsync();
        var (site, old) = (NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(old, site, "SN-1"));
        await admin.PushOneAsync(Del("Units", old, r.Results[1].Seq, site));
        var replacement = NewUid();
        await admin.PushOneAsync(Unit(replacement, site, "SN-1"));

        var edit = await admin.PushOneAsync(Unit(old, site, "SN-1", baseSeq: r.Results[1].Seq, at: Clock.At(10), room: "x"));
        Assert.Equal("rejected duplicate", Status(edit));
        Assert.Equal(replacement, edit.OtherUid);
        Assert.True(_s.Get<IRowStore>().Find(old)!.Deleted);
    }

    // ------------------------------------------------------------------ insert-only (§6.2, §14.3) and seeds (§8.3)

    [Fact]
    public async Task An_insert_only_change_never_overwrites_restores_or_numbers()
    {
        var admin = await AdminAsync();
        var (site, unit) = (NewUid(), NewUid());
        var r = await admin.PushAsync(Site(site, "North"), Unit(unit, site, "SN-1"));
        var seq = _s.Get<IRowStore>().CurrentSeq();
        Assert.Equal("skipped already present", Status(await admin.PushOneAsync(Up("Sites", site, Row(("SiteName", "Other")), insertOnly: true))));
        await admin.PushOneAsync(Del("Units", unit, r.Results[1].Seq, site));
        seq = _s.Get<IRowStore>().CurrentSeq();
        Assert.Equal("skipped already present", Status(await admin.PushOneAsync(Unit(unit, site, "SN-1") with { InsertOnly = true })));
        Assert.Equal(seq, _s.Get<IRowStore>().CurrentSeq());

        var site2 = NewUid();
        var s2 = await admin.PushOneAsync(Site(site2, "South"));
        await admin.PushOneAsync(Del("Sites", site2, s2.Seq));
        Assert.Equal("skipped parent deleted", Status(await admin.PushOneAsync(Unit(NewUid(), site2, "SN-9") with { InsertOnly = true })));
        Assert.True(_s.Get<IRowStore>().Find(site2)!.Deleted);
    }

    [Fact]
    public async Task A_seeded_suite_the_server_holds_differently_keeps_the_first_copy()
    {
        var admin = await AdminAsync();
        var suite = SyncUid.Deterministic("TestSuites", "CT");
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Up("TestSuites", suite, Row(("Modality", "CT"), ("Name", "CT"))))).Status);
        var second = await admin.PushOneAsync(Up("TestSuites", suite, Row(("Modality", "CT"), ("Name", "CT (older seed)"))));
        Assert.Equal("rejected seed conflict", Status(second));
        Assert.Equal("CT", second.Payload!["row"]!["Name"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_audit_entry_is_never_changed_or_deleted_on_its_own()
    {
        var admin = await AdminAsync();
        var entry = NewUid();
        var first = await admin.PushOneAsync(Up("AuditLog", entry, Row(("Action", "Created"), ("Entity", "Site"))));
        Assert.Equal("rejected append only", Status(await admin.PushOneAsync(Up("AuditLog", entry, Row(("Action", "Changed")), first.Seq))));
        Assert.Equal("rejected append only", Status(await admin.PushOneAsync(Del("AuditLog", entry, first.Seq))));
    }

    [Fact]
    public async Task A_client_push_of_an_older_catalogue_for_an_aggregate_whose_children_changed_is_refused()
    {
        var admin = await AdminAsync();
        admin.CatalogueVersion = 8;
        var r = await admin.PushOneAsync(Up("Releases", NewUid(), Row(("Name", "R1"), ("State", "Draft"))));
        Assert.Equal("rejected upgrade required", Status(r));
    }

    private long Count(string sql, string uid)
    {
        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$u", uid);
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
