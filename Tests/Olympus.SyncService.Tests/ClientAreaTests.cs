using System.Net;
using System.Security.Cryptography;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Routing;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Q77: a client account limited to some modalities gets nothing of the other units of its sites, whatever the table, and writes nothing about them. The
/// tables come from the catalogue: a new one that clients may see fails here until it is tied to a unit or listed as open.
/// </summary>
public sealed class ClientAreaTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _site = NewUid(), _ct = NewUid(), _mr = NewUid();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        var r = await _admin.PushAsync(Site(_site, "Harbor"), UnitOf(_ct, "CT"), UnitOf(_mr, "MRI"));
        Assert.All(r.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
    }

    private PushChange UnitOf(string uid, string modality, long? baseSeq = null, int minutes = 0)
    {
        var unit = Unit(uid, _site, "SN-" + uid[..6], baseSeq, Clock.At(minutes));
        unit.Row!["Modality"] = modality;
        return unit;
    }

    private static PushChange Person(string uid, string name, string site, params string[] area)
    {
        var user = User(uid, name, AccessLevel.Client, site);
        user.Row![ClientAreas.Column] = ClientArea.Store(area);
        return user;
    }

    private async Task<(SyncDriver Driver, string Uid)> ContactAsync(string name, params string[] area)
    {
        _s.AddAccount(name, AccessLevel.Client);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Person(uid, name, _site, area))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static HashSet<string> Live(IEnumerable<PulledChange> changes) =>
        changes.Where(c => c.Op == SyncOp.Upsert).Select(c => c.Uid).ToHashSet(StringComparer.Ordinal);

    private async Task<bool> ResetAskedAsync(SyncDriver driver) =>
        (await JsonDocument.ParseAsync(await (await _s.GetAsync("/sync/hello", driver.Session)).Content.ReadAsStreamAsync())).RootElement
        .GetProperty("scopeResetRequired").GetBoolean();

    // ------------------------------------------------------------------ the catalogue

    public static TheoryData<string> ClientTables => new(SyncSchema.Tables.Where(t => t.IsRecord && (t.ClientRows is not null || t.ClientCanPush)).Select(t => t.Name));

    [Theory]
    [MemberData(nameof(ClientTables))]
    public void A_table_that_clients_get_is_tied_to_a_unit_or_open_with_a_reason(string table)
    {
        var tied = ClientAreas.TieOf(table) is not null;
        Assert.True(tied != ClientAreas.Open.ContainsKey(table),
            $"{table}: a client account limited to some modalities gets it, so it needs a link to a unit or a modality, or a row in ClientAreas.Open that says why not.");
    }

    [Fact]
    public void An_open_table_names_no_unit()
    {
        foreach (var name in ClientAreas.Open.Keys)
        {
            var table = SyncSchema.Find(name);
            Assert.NotNull(table);
            var links = table.Columns.Concat(SyncSchema.ChildrenOf(name).Where(c => !c.HiddenFromClients).SelectMany(c => c.Columns))
                .Where(c => c is { Kind: ColumnKind.Link, ClientHidden: false, Target: not null } && ClientAreas.TieOf(c.Target) is not null);
            Assert.True(!links.Any(), $"{name} names a record of one unit: {string.Join(", ", links.Select(l => l.Name))}");
        }
    }

    /// <summary>
    /// One row of every tied table for the CT unit and one for the MR unit, put in the store as visible to clients: the limited account gets every CT
    /// row and no MR row, and no row where only one of several links leads to the MR unit.
    /// </summary>
    [Fact]
    public async Task Every_table_gives_the_limited_contact_its_own_modality_and_nothing_of_the_others()
    {
        await SetUpAsync();
        var (ctContact, ctUid) = await ContactAsync("ct", "CT");
        var (all, _) = await ContactAsync("all");
        var inside = new Dictionary<string, string>(StringComparer.Ordinal) { ["Units"] = _ct };
        var outside = new Dictionary<string, string>(StringComparer.Ordinal) { ["Units"] = _mr };
        var mixed = new List<(string Table, string Link, string Uid)>();

        var waiting = ClientAreas.TiedTables.Where(t => t != "Units").ToList();
        using (var w = Store.BeginWrite())
        {
            while (waiting.Count > 0)
            {
                var ready = waiting.Where(t => ClientAreas.TieOf(t)!.Links.All(l => inside.ContainsKey(l.Target!))).ToList();
                Assert.NotEmpty(ready);   // a circle of links would never end
                foreach (var name in ready)
                {
                    var tie = ClientAreas.TieOf(name)!;
                    inside[name] = Put(w, tie, "CT", _ => inside);
                    outside[name] = Put(w, tie, "MRI", _ => outside);
                    if (!tie.AnyUnit && tie.Links.Count > 1)
                        mixed.AddRange(tie.Links.Select(l => (name, l.Name, Put(w, tie, "CT", link => link == l.Name ? outside : inside))));
                    waiting.Remove(name);
                }
            }
            w.Commit();
        }

        var limited = await ctContact.PullAllAsync();
        var everything = Live(await all.PullAllAsync());
        var got = Live(limited);
        var pulled = ClientAreas.TiedTables.Where(t => SyncSchema.Find(t)!.ClientRows is not null).ToList();
        Assert.All(pulled, t => Assert.True(everything.Contains(outside[t]), $"the unlimited account should get {t}"));
        Assert.All(pulled, t => Assert.True(got.Contains(inside[t]), $"the CT contact should get its {t}"));
        // Nothing at all of the others: not even a delete that names them.
        var named = limited.Select(c => c.Uid).ToHashSet(StringComparer.Ordinal);
        Assert.All(outside, o => Assert.False(named.Contains(o.Value), $"{o.Key} of the MR unit reached the CT contact"));
        Assert.All(mixed, m => Assert.False(named.Contains(m.Uid), $"{m.Table} whose {m.Link} is about the MR unit reached the CT contact"));
        Assert.DoesNotContain(limited, c => c.Row?.ToJsonString().Contains(_mr, StringComparison.Ordinal) == true || c.Children?.ToJsonString().Contains(_mr, StringComparison.Ordinal) == true);

        string Put(IRowWriter writer, AreaTie tie, string modality, Func<string, Dictionary<string, string>> side)
        {
            var table = SyncSchema.Find(tie.Table)!;
            var row = new JsonObject();
            if (table.Column("SiteID") is not null) row["SiteID"] = Link(_site);
            if (tie.UnitLink is { } unit) row[unit] = Link(side(unit)["Units"]);
            foreach (var link in tie.Links) row[link.Name] = Link(side(link.Name)[link.Target!]);
            if (tie.ModalityColumn is { } column) row[column] = modality;
            var children = new JsonObject();
            foreach (var (child, link) in tie.ChildUnits) children[child] = new JsonArray(new JsonObject { [link] = Link(side(link)["Units"]) });
            var payload = SyncPayload.Compose(table, row, children);
            var uid = NewUid();
            writer.Put(new StoredRow(table.Name, uid, writer.AllocateSeq(), table.SitePath is null ? null : _site, RowDerivation.ParentUid(table, row), null, null, null, true, false, null,
                SyncPayload.Hash(payload), SyncPayload.Canonical(payload), Clock.Default, Clock.Default, "admin", "d"), null);
            return uid;
        }
    }

    // ------------------------------------------------------------------ what is tied to no unit

    private PushChange Talk(string uid, string subject, string? modality = null, string? unitOfFirst = null) =>
        Up("Conversations", uid, Row(("SiteID", Link(_site)), ("Subject", subject), ("Kind", ClientWrites.MessageConversation), ("StartedByUserID", Link(_adminUid)),
            ("StartedByName", "admin"), ("StartedDate", "2026-11-08 10:00:00"), ("Modality", modality)));

    private string _adminUid = "";

    [Fact]
    public async Task A_site_wide_record_stays_with_contacts_who_see_the_whole_site_and_with_its_author()
    {
        await SetUpAsync();
        _adminUid = Store.LiveRows("Users").Single().Uid;
        var (ct, me) = await ContactAsync("ct", "CT");
        var (all, _) = await ContactAsync("all");
        var (general, aboutCt, aboutMr, own, ownRequest, othersRequest) = (NewUid(), NewUid(), NewUid(), NewUid(), NewUid(), NewUid());
        await _admin.PushAsync(Talk(general, "Next year"), Talk(aboutCt, "CT", "CT"), Talk(aboutMr, "MR", "MRI"));
        Assert.Equal(ChangeStatus.Accepted, (await ct.PushOneAsync(Up("Conversations", own, Row(("SiteID", Link(_site)), ("Subject", "A question"),
            ("Kind", ClientWrites.MessageConversation), ("StartedByUserID", Link(me)), ("StartedByName", "ct"), ("StartedDate", "2026-11-08 10:00:00"))))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await ct.PushOneAsync(Visit(ownRequest, me))).Status);
        var allUid = Store.LiveRows("Users").Single(u => u.Payload.Contains("\"all\"", StringComparison.Ordinal)).Uid;
        Assert.Equal(ChangeStatus.Accepted, (await all.PushOneAsync(Visit(othersRequest, allUid))).Status);

        var mine = Live(await ct.PullAllAsync());
        Assert.Superset(new HashSet<string> { aboutCt, own, ownRequest, _site, _ct }, mine);
        Assert.All(new[] { general, aboutMr, othersRequest, _mr }, uid => Assert.DoesNotContain(uid, mine));
        Assert.Superset(new HashSet<string> { general, aboutCt, aboutMr, othersRequest, _mr }, Live(await all.PullAllAsync()));
    }

    private PushChange Visit(string uid, string by, string? unit = null) =>
        Up("ClientRequests", uid, Row(("SiteID", Link(_site)), ("UnitID", unit is null ? null : Link(unit)), ("Kind", "Visit"), ("Status", ClientWrites.Open),
            ("CreatedByUserID", Link(by)), ("CreatedByName", "x"), ("CreatedDate", "2026-11-08 10:00:00")));

    [Fact]
    public async Task A_visit_to_both_units_shows_without_the_other_unit_and_the_sites_overall_status_is_left_out()
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        var (both, only) = (NewUid(), NewUid());
        PushChange Task(string uid, string first, params string[] units) => Up("CalendarTasks", uid,
            Row(("Title", "Visit"), ("IsScheduled", 1), ("IsCompleted", 0), ("StartAt", "2026-12-01T09:00:00"), ("SiteID", Link(_site)), ("UnitID", Link(first))), null, null,
            new JsonObject { ["CalendarTaskUnits"] = new JsonArray(units.Select(u => (JsonNode)new JsonObject { ["UnitID"] = Link(u) }).ToArray()) });
        var r = await _admin.PushAsync(Task(both, _mr, _mr, _ct), Task(only, _mr, _mr));
        Assert.All(r.Results, x => Assert.Equal(ChangeStatus.Accepted, x.Status));
        var site = Site(_site, "Harbor", Store.Find(_site)!.Seq, Clock.At(1));
        site.Row!["CurrentTestStatus"] = "Fail";
        await _admin.PushOneAsync(site);

        var pulled = await ct.PullAllAsync();
        var visit = Assert.Single(pulled, c => c.Table == "CalendarTasks" && c.Op == SyncOp.Upsert);
        Assert.Equal(both, visit.Uid);
        Assert.Null(visit.Row!["UnitID"]);
        Assert.Null(Assert.Single(pulled, c => c.Uid == _site && c.Op == SyncOp.Upsert).Row!["CurrentTestStatus"]);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("[\"Teleportation\"]")]
    public async Task A_limit_that_can_not_be_read_shows_no_unit(string stored)
    {
        await SetUpAsync();
        _s.AddAccount("odd", AccessLevel.Client);
        var user = User(NewUid(), "odd", AccessLevel.Client, _site);
        user.Row![ClientAreas.Column] = stored;
        await _admin.PushOneAsync(user);
        var odd = new SyncDriver(_s, await _s.SignInAsync("odd", device: "odd PC"));
        Assert.DoesNotContain(await odd.PullAllAsync(), c => c.Table == "Units");
    }

    // ------------------------------------------------------------------ files, the browser client, writes

    [Fact]
    public async Task Files_and_the_browser_clients_pages_follow_the_limit()
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        var bytes = "MR room photo"u8.ToArray();
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.True((await _s.SendAsync(HttpMethod.Put, "/files/" + sha, _admin.Session, new ByteArrayContent(bytes))).IsSuccessStatusCode);
        var mr = Unit(_mr, _site, "SN-MR", Store.Find(_mr)!.Seq, Clock.At(1), photoSha: sha);
        mr.Row!["Modality"] = "MRI";
        await _admin.PushOneAsync(mr);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/files/" + sha, ct.Session)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/client/units/" + _mr, ct.Session)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/client/units/" + _mr + "/room", ct.Session)).StatusCode);
        var units = await (await _s.GetAsync("/client/units", ct.Session)).Content.ReadAsStringAsync();
        Assert.Contains(_ct, units);
        Assert.DoesNotContain(_mr, units);
        using var dashboard = JsonDocument.Parse(await (await _s.GetAsync("/client/dashboard", ct.Session)).Content.ReadAsStringAsync());
        Assert.Contains("\"unitCount\":1", dashboard.RootElement.GetRawText().Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Every route under /client, each read or refused below or in the test above. A new one needs the limit and a check here.</summary>
    [Fact]
    public void Every_client_endpoint_is_checked_against_the_limit() => Assert.Equal(
        ["/client/conversations", "/client/conversations/{uid}", "/client/conversations/{uid}/messages", "/client/conversations/{uid}/read",
            "/client/dashboard", "/client/units", "/client/units/{uid}", "/client/units/{uid}/room"],
        _s.Get<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Select(e => e.RoutePattern.RawText!)
            .Where(p => p.StartsWith("/client/", StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal));

    [Fact]
    public async Task The_conversation_endpoints_follow_the_limit()
    {
        await SetUpAsync();
        _adminUid = Store.LiveRows("Users").Single().Uid;
        var (ct, _) = await ContactAsync("ct", "CT");
        var (general, aboutCt, aboutMr, card) = (NewUid(), NewUid(), NewUid(), NewUid());
        await _admin.PushAsync(Talk(general, "Next year"), Talk(aboutCt, "Scanner plan", "CT"), Talk(aboutMr, "Magnet plan", "MRI"));
        // A message in the CT conversation that carries the MR unit's card.
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Up("Messages", card, Row(("ConversationID", Link(aboutCt)), ("Side", ClientWrites.PracticeSide),
            ("Body", "The magnet is loud"), ("SentByUserID", Link(_adminUid)), ("SentByName", "admin"), ("SentDate", "2026-11-08 10:05:00"), ("UnitID", Link(_mr)))))).Status);

        var list = await (await _s.GetAsync("/client/conversations", ct.Session)).Content.ReadAsStringAsync();
        Assert.Contains(aboutCt, list);
        Assert.All(new[] { general, aboutMr, "Magnet plan", "magnet is loud" }, text => Assert.DoesNotContain(text, list));
        var detail = await (await _s.GetAsync("/client/conversations/" + aboutCt, ct.Session)).Content.ReadAsStringAsync();
        Assert.DoesNotContain("magnet is loud", detail);

        async Task<HttpStatusCode> Post(string path, object body) => (await _s.SendAsync(HttpMethod.Post, "/client/conversations" + path, ct.Session, JsonContent.Create(body))).StatusCode;
        foreach (var hidden in new[] { general, aboutMr })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/client/conversations/" + hidden, ct.Session)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, await Post($"/{hidden}/messages", new ClientSendMessage("Let me in")));
            Assert.Equal(HttpStatusCode.NotFound, await Post($"/{hidden}/read", new ClientMarkRead()));
        }

        // Its own conversation works as before: started, answered and read back.
        Assert.Equal(HttpStatusCode.OK, await Post("", new ClientStartConversation(_site, "A question", "When do you come?")));
        Assert.Contains("A question", await (await _s.GetAsync("/client/conversations", ct.Session)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, await Post($"/{aboutCt}/messages", new ClientSendMessage("Thank you")));
    }

    [Fact]
    public async Task The_limited_contact_can_not_write_about_the_other_units_or_widen_its_limit()
    {
        await SetUpAsync();
        var (ct, me) = await ContactAsync("ct", "CT");
        Forbidden(await ct.PushOneAsync(Visit(NewUid(), me, _mr)));
        Assert.Equal(ChangeStatus.Accepted, (await ct.PushOneAsync(Visit(NewUid(), me, _ct))).Status);
        Forbidden(await ct.PushOneAsync(Mark(NewUid(), _mr, me)));
        Assert.Equal(ChangeStatus.Accepted, (await ct.PushOneAsync(Mark(NewUid(), _ct, me))).Status);

        var stored = Store.Find(me)!;
        Forbidden(await ct.PushOneAsync(Up("Users", me, Row((ClientAreas.Column, ClientArea.NoLimit)), stored.Seq, Clock.At(1))));
        Forbidden(await ct.PushOneAsync(Up("Users", me, Row((ClientAreas.Column, "[\"CT\",\"MRI\"]")), stored.Seq, Clock.At(1))));
        // Its name is its own to change, and an app from before the limit sends no such column: both keep the limit.
        Assert.Equal(ChangeStatus.Accepted, (await ct.PushOneAsync(Up("Users", me, Row(("FirstName", "Jo")), stored.Seq, Clock.At(2)))).Status);
        Assert.Contains("[\\u0022CT\\u0022]".Replace("\\u0022", "\\\""), Store.Find(me)!.Payload.Replace("\\u0022", "\\\""));
    }

    private string? LimitOf(string user) => SyncPayload.Row(JsonNode.Parse(Store.Find(user)!.Payload)!.AsObject())[ClientAreas.Column]?.GetValue<string>();

    [Fact]
    public async Task An_ordinary_edit_never_takes_a_limit_away()
    {
        await SetUpAsync();
        var (_, me) = await ContactAsync("ct");
        var before = Store.Find(me)!.Seq;
        await _admin.PushOneAsync(Person(me, "ct", _site, "CT") with { BaseSeq = before, ChangedAt = Clock.At(1) });
        var limited = Store.Find(me)!.Seq;

        // Another administrator corrected the phone number offline, on the row from before the limit: the whole row, with a null.
        PushChange Edit(string? area, long baseSeq, int minute, string phone)
        {
            var edit = Person(me, "ct", _site) with { BaseSeq = baseSeq, ChangedAt = Clock.At(minute) };
            edit.Row![ClientAreas.Column] = area;
            edit.Row["Phone"] = phone;
            return edit;
        }
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Edit(null, before, 5, "555-0101"))).Status);
        Assert.Equal("[\"CT\"]", LimitOf(me));
        Assert.Contains("555-0101", Store.Find(me)!.Payload);
        Assert.True(Store.Find(me)!.Seq > limited);

        // Also with a limit of its own from that old row, and with "All" from it: the set limit stays.
        await _admin.PushOneAsync(Edit("[\"MRI\"]", before, 6, "555-0102"));
        await _admin.PushOneAsync(Edit(ClientArea.NoLimit, before, 7, "555-0103"));
        Assert.Equal("[\"CT\"]", LimitOf(me));

        // On the current row a null still takes nothing away (an editor that does not show the limit); the sender gets the limit back.
        var now = Store.Find(me)!.Seq;
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Edit(null, now, 8, "555-0103"))).Status);
        Assert.Equal("[\"CT\"]", LimitOf(me));
        Assert.True(Store.Find(me)!.Seq > now);

        // Only "All" on the current row does.
        await _admin.PushOneAsync(Edit(ClientArea.NoLimit, Store.Find(me)!.Seq, 9, "555-0103"));
        Assert.Null(ClientArea.Parse(LimitOf(me)));

        // An old edit that still carries the limit does not bring it back; a limit that was never here is a new one.
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Edit("[\"CT\"]", now, 10, "555-0104"))).Status);
        Assert.Null(ClientArea.Parse(LimitOf(me)));
        await _admin.PushOneAsync(Edit("[\"PET\"]", now, 11, "555-0105"));
        Assert.Equal("[\"PET\"]", LimitOf(me));
    }

    [Fact]
    public async Task A_merged_unit_is_in_the_area_of_the_unit_that_stays()
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        var (duplicate, test) = (NewUid(), NewUid());
        // A duplicate of the MR unit, entered with the wrong modality, and a test on it: the CT contact sees both by mistake.
        await _admin.PushAsync(UnitOf(duplicate, "CT"), TestSession(test, duplicate, "Complete"));
        Assert.Superset(new HashSet<string> { duplicate, test }, Live(await ct.PullAllAsync()));

        PushChange Merge(string? into, int minute)
        {
            var unit = UnitOf(duplicate, "CT", Store.Find(duplicate)!.Seq, minute);
            unit.Row!["MergedIntoID"] = into is null ? null : Link(into);
            unit.Row["MergedDate"] = into is null ? null : "2026-11-08 10:00:00";
            unit.Row["MergedBy"] = into is null ? null : "admin";
            return unit;
        }
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Merge(_mr, 1))).Status);
        Assert.True(await ResetAskedAsync(ct));
        var after = await ct.PullAllAsync();
        Assert.DoesNotContain(after, c => c.Uid == duplicate || c.Uid == test || c.Row?.ToJsonString().Contains(_mr, StringComparison.Ordinal) == true);
        Assert.Equal(HttpStatusCode.NotFound, (await _s.GetAsync("/client/units/" + _mr, ct.Session)).StatusCode);
        Assert.DoesNotContain(duplicate, await (await _s.GetAsync("/client/units", ct.Session)).Content.ReadAsStringAsync());

        // Into the CT unit instead, after an undo: the test comes back, under the unit that stays.
        await _admin.PushOneAsync(Merge(null, 2));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Merge(_ct, 3))).Status);
        Assert.Superset(new HashSet<string> { _ct, test }, Live(await ct.PullAllAsync()));
        Assert.Contains(test, await (await _s.GetAsync("/client/units/" + _ct, ct.Session)).Content.ReadAsStringAsync());
    }

    private static PushChange Mark(string uid, string unit, string by, string kind = SiteReportWrites.Down, string? note = "Tube fault") =>
        Up("UnitDownMarks", uid, Row(("UnitID", Link(unit)), ("Kind", kind), ("Note", note), ("MarkedByUserID", Link(by)), ("MarkedByName", "x"),
            ("MarkedDate", "2026-11-08 10:00:00"), ("ReceivedDate", null)));

    private static void Forbidden(ChangeResult result) => Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    // ------------------------------------------------------------------ a change of the limit

    [Fact]
    public async Task A_changed_limit_reaches_every_computer_of_the_contact_and_a_stopped_pull_is_asked_for_again()
    {
        await SetUpAsync();
        var (first, me) = await ContactAsync("ct");
        var second = new SyncDriver(_s, await _s.SignInAsync("ct", device: "ct laptop"));
        foreach (var computer in new[] { first, second })
        {
            Assert.Contains(_mr, Live(await computer.PullAllAsync()));
            Assert.False(await ResetAskedAsync(computer));
        }

        await _admin.PushOneAsync(Person(me, "ct", _site, "CT") with { BaseSeq = Store.Find(me)!.Seq, ChangedAt = Clock.At(1) });
        Assert.True(await ResetAskedAsync(first));
        var page = await first.PullAsync(0, limit: 1);
        Assert.True(page.More);
        Assert.True(await ResetAskedAsync(first));   // it stopped after one page: asked again
        Assert.DoesNotContain(_mr, Live(await first.PullAllAsync()));
        Assert.False(await ResetAskedAsync(first));
        Assert.True(await ResetAskedAsync(second));   // the other computer still holds the MR unit

        // Wider again: the MR unit comes back.
        await _admin.PushOneAsync(Person(me, "ct", _site) with { BaseSeq = Store.Find(me)!.Seq, ChangedAt = Clock.At(2) });
        Assert.True(await ResetAskedAsync(first));
        Assert.Contains(_mr, Live(await first.PullAllAsync()));
    }

    /// <summary>An app stops at an empty page: it must get a change, or know that there is nothing more.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task A_page_is_never_empty_while_more_rows_wait(int limit)
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        for (var i = 0; i < 5; i++) await _admin.PushOneAsync(UnitOf(NewUid(), "MRI"));
        var last = NewUid();
        await _admin.PushOneAsync(UnitOf(last, "CT"));
        for (var i = 0; i < 4; i++) await _admin.PushOneAsync(UnitOf(NewUid(), "MRI"));

        var got = new List<string>();
        for (long after = 0; ;)
        {
            var page = await ct.PullAsync(after, limit);
            Assert.True(page.Changes.Count > 0 || !page.More);
            Assert.True(page.Changes.Count <= limit);
            got.AddRange(page.Changes.Select(c => c.Uid));
            if (!page.More)
            {
                Assert.Equal(Store.CurrentSeq(), page.LastSeq);
                break;
            }
            Assert.True(page.LastSeq > after);
            after = page.LastSeq;
        }

        Assert.Contains(last, got);
        Assert.Equal((await ct.PullAllAsync()).Select(c => c.Uid), got);
    }

    /// <summary>A newer app goes on from the cursor of an empty page, so a long read stops; an older one would take it for the end.</summary>
    [Fact]
    public async Task A_long_read_stops_with_its_cursor_for_a_newer_app_only()
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        var start = Store.CurrentSeq();
        for (var i = 0; i < 3; i++) await _admin.PushOneAsync(UnitOf(NewUid(), "MRI"));
        var last = NewUid();
        await _admin.PushOneAsync(UnitOf(last, "CT"));
        _s.Get<PullService>().ReadOnFor = TimeSpan.Zero;

        var page = await ct.PullAsync(start, limit: 1);
        Assert.Equal((0, true), (page.Changes.Count, page.More));
        Assert.True(page.LastSeq > start);
        Assert.Contains(last, (await ct.PullAllAsync(start, limit: 1)).Select(c => c.Uid));

        foreach (var namesCatalogue in new[] { true, false })
        {
            ct.CatalogueVersion = PullService.SaysResetSince - 1;
            ct.PullNamesCatalogue = namesCatalogue;
            Assert.Equal(last, Assert.Single((await ct.PullAsync(start, limit: 1)).Changes).Uid);
        }
    }

    [Fact]
    public async Task A_pull_that_nobody_waits_for_stops()
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        var start = Store.CurrentSeq();
        for (var i = 0; i < 3; i++) await _admin.PushOneAsync(UnitOf(NewUid(), "MRI"));
        var account = _s.Get<AccountStore>().FindByUsername("ct")!;
        Assert.Throws<OperationCanceledException>(() => _s.Get<PullService>().Pull(account, start, 1, cancel: new CancellationToken(true)));
    }

    /// <summary>An app also pulls everything again after an update; that run removes nothing, so it must not count as the reset.</summary>
    [Fact]
    public async Task Only_a_pull_that_says_it_is_the_reset_counts_as_one_and_every_pull_from_the_start_of_an_older_app()
    {
        await SetUpAsync();
        var (ct, me) = await ContactAsync("ct");
        await ct.PullAllAsync();
        await _admin.PushOneAsync(Person(me, "ct", _site, "CT") with { BaseSeq = Store.Find(me)!.Seq, ChangedAt = Clock.At(1) });
        ct.PullIsReset = false;
        await ct.PullAllAsync();
        Assert.True(await ResetAskedAsync(ct));
        ct.PullIsReset = true;
        await ct.PullAllAsync();
        Assert.False(await ResetAskedAsync(ct));

        await _admin.PushOneAsync(Person(me, "ct", _site) with { BaseSeq = Store.Find(me)!.Seq, ChangedAt = Clock.At(2) });
        Assert.True(await ResetAskedAsync(ct));
        (ct.PullIsReset, ct.CatalogueVersion) = (false, PullService.SaysResetSince - 1);
        await ct.PullAllAsync();
        Assert.False(await ResetAskedAsync(ct));
    }

    /// <summary>A pull takes the write lock for the scope state only when that state changes.</summary>
    [Fact]
    public async Task A_computer_without_a_waiting_reset_does_not_write_its_scope_state()
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        await ct.PullAllAsync();
        Assert.False(await ResetAskedAsync(ct));
        var accounts = _s.Get<AccountStore>();
        using var writer = Store.BeginWrite();   // another computer pushes
        await Task.Run(() =>
        {
            accounts.BeginScopeReset(ct.Session.DeviceUid);
            accounts.EndScopeReset(ct.Session.DeviceUid);
        }).WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task A_unit_whose_modality_is_corrected_leaves_or_enters_the_area()
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        var (all, _) = await ContactAsync("all");
        await ct.PullAllAsync();
        await all.PullAllAsync();
        await _admin.PushOneAsync(UnitOf(_ct, "MRI", Store.Find(_ct)!.Seq, 1));
        Assert.True(await ResetAskedAsync(ct));
        Assert.False(await ResetAskedAsync(all));   // sees everything: nothing to drop
        Assert.DoesNotContain(await ct.PullAllAsync(), c => c.Table == "Units");
    }

    [Fact]
    public async Task A_deleted_record_outside_the_area_is_not_named()
    {
        await SetUpAsync();
        var (ct, _) = await ContactAsync("ct", "CT");
        var session = NewUid();
        var r = await _admin.PushAsync(TestSession(session, _mr, "Complete", "2026-11-01"));
        await _admin.PushOneAsync(Del("TestSessions", session, r.Results[0].Seq, at: Clock.At(1)));
        Assert.DoesNotContain(await ct.PullAllAsync(), c => c.Uid == session);
    }
}
