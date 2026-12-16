using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>The money tables beside the client limits (Q77) and the read-on pull: what a limited contact and an older app get, and that a kept mark comes back.</summary>
public sealed partial class MoneyWritesTests
{
    private static PushChange History(string uid, string entity, string about) =>
        Up("AuditLog", uid, Row(("At", "2026-11-08"), ("UserName", "admin"), ("Entity", entity), ("EntityUid", about), ("Action", "Created"), ("NewValue", "North Clinic")));

    private async Task<SyncDriver> LimitedContactAsync()
    {
        _s.AddAccount("limited", AccessLevel.Client);
        var user = User(NewUid(), "limited", AccessLevel.Client, _site);
        user.Row![ClientAreas.Column] = ClientArea.Store(["CT"]);
        Accepted(await _admin.PushOneAsync(user));
        return new SyncDriver(_s, await _s.SignInAsync("limited", device: "limited PC"));
    }

    [Fact]
    public async Task No_client_gets_a_money_row_or_its_history_not_even_a_delete()
    {
        await SetUpAsync();
        var limited = await LimitedContactAsync();
        string agreement = NewUid();
        var rows = new[]
        {
            Agreement(agreement, _site), Prices(NewUid(), agreement), Quote(NewUid(), "Issued"), Invoice(NewUid(), "Issued", [Line("100", site: _site)]),
            Expense(NewUid(), _site, _adminUid), Expense(NewUid(), _site, _clientUid),   // also an expense in the contact's own name
            Up(MoneyTables.OutsideWork, NewUid(), Row(("Kind", "Visit"), ("SiteID", Link(_site)), ("VisitDate", "2026-11-05"), ("Reason", "Extra room"))),
            Up(MoneyTables.ReplacementPlans, NewUid(), Row(("UnitID", Link(_unit)), ("EndOfSupport", "2028-12-31")))
        };
        Assert.Empty(MoneyTables.All.Except(rows.Select(r => r.Table!)));
        Assert.All((await _admin.PushAsync(rows)).Results, Accepted);
        var entityOf = SyncSchema.AuditEntities.ToLookup(e => e.Value, e => e.Key);
        var history = rows.SelectMany(r => entityOf[r.Table!].Select(entity => History(NewUid(), entity, r.Uid!))).ToArray();
        Assert.True(history.Length >= 7);
        Assert.All((await _admin.PushAsync(history)).Results, Accepted);

        var named = rows.Concat(history).Select(c => c.Uid!).ToHashSet();
        var staff = (await _admin.PullAllAsync()).Select(c => c.Uid).ToHashSet();
        Assert.True(named.IsSubsetOf(staff));
        foreach (var who in new[] { _client, limited, _trainee })
        {
            var got = await who.PullAllAsync();
            if (who != _trainee) Assert.Contains(got, c => c.Uid == _unit);   // the pull is a real one
            Assert.DoesNotContain(got, c => named.Contains(c.Uid));
        }
    }

    /// <summary>Two thirds of a page of receipts that an older app does not know, then a row for it: the same pull gives the row.</summary>
    [Theory]
    [InlineData(MoneyTables.FirstCatalogue - 1, true)]
    [InlineData(68, true)]
    [InlineData(67, false)]
    public async Task An_older_app_gets_the_row_after_the_receipts_in_the_same_pull(int catalogue, bool namesCatalogue)
    {
        await SetUpAsync();
        var after = (await _admin.PullAllAsync()).Max(c => c.Seq);
        byte[] picture = [0xFF, 0xD8, 0xFF, 0xDA, 0, 2, .. Enumerable.Repeat((byte)0x11, 900_000), 0xFF, 0xD9];
        for (var i = 0; i < 30; i++)
        {
            var change = Expense(NewUid(), _site, _adminUid);
            change.Row!["Receipt"] = new JsonObject { ["blob"] = Convert.ToBase64String(picture) };
            Accepted(await _admin.PushOneAsync(change));
        }

        var site = NewUid();
        Accepted(await _admin.PushOneAsync(Site(site, "West Clinic")));
        (_second.CatalogueVersion, _second.PullNamesCatalogue) = (catalogue, namesCatalogue);
        var page = await _second.PullAsync(after, 500);
        Assert.Equal(site, Assert.Single(page.Changes).Uid);
        Assert.False(page.More);
        Assert.Equal(_s.Get<IRowStore>().CurrentSeq(), page.LastSeq);
    }

    /// <summary>The page ends at a size, not only at a count: the read that goes on keeps the contact's limit, and passes no row of its own.</summary>
    [Theory]
    [InlineData(SyncSchema.Version)]
    [InlineData(70)]
    public async Task A_limited_contact_gets_only_its_units_when_the_size_cuts_the_page(int catalogue)
    {
        await SetUpAsync();
        var limited = await LimitedContactAsync();
        var after = _s.Get<IRowStore>().CurrentSeq();
        PushChange Big(string uid, string modality)
        {
            var unit = Unit(uid, _site, "SN-" + uid[..6]);
            (unit.Row!["Modality"], unit.Row["Notes"]) = (modality, new string('n', 1_000_000));
            return unit;
        }

        var own = new List<string>();
        var others = new List<string>();
        for (var i = 0; i < 50; i++)
        {
            var mine = i is 23 or 24 or 49;
            var uid = NewUid();
            (mine ? own : others).Add(uid);
            Accepted(await _admin.PushOneAsync(Big(uid, mine ? "CT" : "MRI")));
        }

        limited.CatalogueVersion = catalogue;
        var first = await limited.PullAsync(after, 500);
        Assert.NotEmpty(first.Changes);   // past the first page, which holds rows outside the limit only
        var got = await limited.PullAllAsync(after);
        Assert.Equal(own, got.Select(c => c.Uid));
        Assert.DoesNotContain(got, c => others.Contains(c.Uid));
    }

    /// <summary>The sender may have passed the mark in an earlier pull, with its own edit still waiting: it gets a new version, not "nothing changed".</summary>
    [Fact]
    public async Task A_mark_that_the_service_kept_comes_back_to_the_sender()
    {
        await SetUpAsync();
        string invoice = NewUid(), agreement = NewUid();
        var issued = await _admin.PushOneAsync(Invoice(invoice, "Issued", [Line("100")]));
        var paid = await _admin.PushOneAsync(Invoice(invoice, "Issued", [Line("100")], issued.Seq, 10, paid: "2026-11-10", reference: "BACS 1"));
        var kept = await _second.PushOneAsync(Invoice(invoice, "Issued", [Line("100")], issued.Seq, 50));
        Accepted(kept);
        Assert.True(kept.Seq > paid.Seq);
        Assert.Equal("2026-11-10", (string?)Assert.Single((await _second.PullAllAsync(paid.Seq!.Value)), c => c.Uid == invoice).Row!["PaidDate"]);

        var first = await _admin.PushOneAsync(Agreement(agreement, _site));
        var renewal = Agreement(agreement, _site, baseSeq: first.Seq, at: 10);
        renewal.Row!["EndDate"] = "2027-12-31";
        var renewed = await _admin.PushOneAsync(renewal);
        var late = await _second.PushOneAsync(Agreement(agreement, _site, baseSeq: first.Seq, at: 50));
        Accepted(late);
        Assert.True(late.Seq > renewed.Seq);
        Assert.Equal("2027-12-31", (string?)Assert.Single((await _second.PullAllAsync(renewed.Seq!.Value)), c => c.Uid == agreement).Row!["EndDate"]);

        // A repeat of what is stored changes nothing, as before.
        var latest = await LatestAsync(_admin, invoice);
        Assert.Equal(latest!.Seq, (await _admin.PushOneAsync(Invoice(invoice, "Issued", [Line("100")], latest.Seq, 60, paid: "2026-11-10", reference: "BACS 1"))).Seq);
    }

    /// <summary>The answer has what the service kept, so the sender's next edit does not take it off; an ordinary answer stays small.</summary>
    [Fact]
    public async Task The_answer_gives_back_a_kept_mark_and_nothing_for_an_ordinary_change()
    {
        await SetUpAsync();
        string invoice = NewUid(), agreement = NewUid();
        var issued = await _admin.PushOneAsync(Invoice(invoice, "Issued", [Line("100")]));
        var paid = await _admin.PushOneAsync(Invoice(invoice, "Issued", [Line("100")], issued.Seq, 10, paid: "2026-11-10", reference: "BACS 1"));
        Assert.All([issued, paid], r => Assert.Null(r.Payload));
        var sent = await _second.PushOneAsync(Invoice(invoice, "Issued", [Line("100")], issued.Seq, 50, sent: "2026-11-09"));
        Accepted(sent);
        var held = SyncPayload.Row(sent.Payload!);
        Assert.Equal(("2026-11-10", "BACS 1", "2026-11-09"), ((string?)held["PaidDate"], (string?)held["PaidReference"], (string?)held["SentDate"]));

        var first = await _admin.PushOneAsync(Agreement(agreement, _site));
        var renewal = Agreement(agreement, _site, baseSeq: first.Seq, at: 10);
        renewal.Row!["EndDate"] = "2027-12-31";
        Assert.Null((await _admin.PushOneAsync(renewal)).Payload);
        Assert.Equal("2027-12-31", (string?)SyncPayload.Row((await _second.PushOneAsync(Agreement(agreement, _site, "New title", first.Seq, 50))).Payload!)["EndDate"]);
    }

    /// <summary>An app from before these tables can't name a plan or a mark in its delete, so they do not hold the unit up.</summary>
    [Fact]
    public async Task An_older_app_deletes_a_unit_that_has_a_replacement_plan_and_a_marked_test()
    {
        await SetUpAsync();
        string plan = NewUid(), session = NewUid(), mark = NewUid();
        Assert.All((await _admin.PushAsync(TestSession(session, _unit), Up(MoneyTables.ReplacementPlans, plan, Row(("UnitID", Link(_unit)), ("EndOfSupport", "2028-12-31"))),
            Up(MoneyTables.OutsideWork, mark, Row(("Kind", "Test"), ("SiteID", Link(_site)), ("SessionID", Link(session)), ("VisitDate", "2026-11-05"), ("Reason", "Extra test"))))).Results, Accepted);
        _second.CatalogueVersion = MoneyTables.FirstCatalogue - 1;
        var store = _s.Get<IRowStore>();
        var group = await _second.PushAsync(Del("TestSessions", session, store.Find(session)!.Seq, _unit, Clock.At(6)), Del("Units", _unit, store.Find(_unit)!.Seq, _site, Clock.At(6)));
        Assert.All(group.Results, Accepted);
        Assert.True(store.Find(_unit)!.Deleted);
        Assert.True(store.Find(plan)!.Deleted);
    }
}
