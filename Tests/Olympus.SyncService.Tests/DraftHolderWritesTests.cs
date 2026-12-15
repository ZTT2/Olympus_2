using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Q69 and D306: an account that held a test session's draft never decides its review, on the sync service. The holders are the
/// account Uids in <c>TestSessions.DraftHolders</c>: the list only grows (the service adds what a push leaves out), and a signed record keeps it like any other column.
/// </summary>
public sealed class DraftHolderWritesTests : IDisposable
{
    private const string Holders = "DraftHolders";
    private readonly ServiceFixture _s = new();
    private SyncDriver _admin = null!;
    private readonly string _adminUid = NewUid(), _site = NewUid(), _unit = NewUid();
    private int _minute;

    public void Dispose() => _s.Dispose();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator)));
        Assert.All((await _admin.PushAsync(Site(_site, "A"), Unit(_unit, _site, "SN-A"))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
    }

    private async Task<(SyncDriver Driver, string Uid)> AccountAsync(string name, string level = AccessLevel.Physicist, string? supervisor = null)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        var user = User(uid, name, level);
        if (supervisor is not null) user.Row![TraineeWrites.SupervisorColumn] = Link(supervisor);
        Accepted(await _admin.PushOneAsync(user));
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private PushChange Test(string uid, string creator, string physicist, string? holders, string status = "Complete", string? signed = null,
        long? baseSeq = null, long version = 1, bool sendHolders = true)
    {
        var change = TestSession(uid, _unit, status, signed, version, baseSeq, Clock.At(++_minute), createdBy: creator);
        change.Row!["Physicist"] = physicist;
        if (sendHolders) change.Row![Holders] = holders;
        return change;
    }

    private static PushChange Review(string session, string by, string to, string state = ReviewWrites.Requested, string? request = null) =>
        Up("TestReviews", NewUid(), Row(("SessionID", Link(session)), ("ContentHash", "c1:x"), ("State", state), ("Comment", null),
            ("RequestedByUserID", Link(by)), ("RequestedToUserID", Link(to)), ("RequestedDate", "2026-11-08T10:00:00Z"),
            ("DecidedDate", state == ReviewWrites.Requested ? null : "2026-11-08T10:30:00Z"), ("Supervised", 0), ("RequestID", request is null ? null : Link(request))));

    private JsonObject StoredRowOf(string uid) => SyncPayload.Row(JsonNode.Parse(_s.Get<IRowStore>().Find(uid)!.Payload)!.AsObject());

    private string? HoldersOf(string uid) => StoredRowOf(uid)[Holders]?.GetValue<string>();

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    [Fact]
    public async Task A_former_holder_is_not_asked_for_the_review_and_does_not_decide_it()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (taker, b) = await AccountAsync("taker");
        var (peer, p) = await AccountAsync("peer");

        // A to B to A: the name on the test is A's again, and B still may not review it.
        var session = NewUid();
        var pushed = await author.PushOneAsync(Test(session, a, "author", $"{a} {b}"));
        Accepted(pushed);
        Forbidden(await author.PushOneAsync(Review(session, a, b)));
        Forbidden(await peer.PushOneAsync(Review(session, p, b)));
        var asked = await author.PushOneAsync(Review(session, a, p));
        Accepted(asked);
        Accepted(await peer.PushOneAsync(Review(session, a, p, ReviewWrites.Approved, asked.Uid)));

        // A request asked before the handover does not let the new holder decide.
        var early = NewUid();
        var first = await author.PushOneAsync(Test(early, a, "author", null));
        var request = await author.PushOneAsync(Review(early, a, b));
        Accepted(request);
        Accepted(await author.PushOneAsync(Test(early, a, "author", $"{a} {b}", baseSeq: first.Seq)));
        Forbidden(await taker.PushOneAsync(Review(early, a, b, ReviewWrites.Approved, request.Uid)));
        Forbidden(await taker.PushOneAsync(Review(early, a, b, ReviewWrites.Returned, request.Uid)));
    }

    [Fact]
    public async Task The_person_named_on_the_test_now_and_an_administrator_who_held_it_do_not_decide_its_review()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (_, b) = await AccountAsync("taker");
        var named = NewUid();
        Accepted(await author.PushOneAsync(Test(named, a, " Taker ", null)));
        Forbidden(await author.PushOneAsync(Review(named, a, b)));
        var held = NewUid();
        Accepted(await author.PushOneAsync(Test(held, a, "author", $"{a} {_adminUid}")));
        Forbidden(await author.PushOneAsync(Review(held, a, _adminUid)));
    }

    [Fact]
    public async Task A_trainees_supervisor_who_took_the_draft_does_not_review_it()
    {
        await SetUpAsync();
        var (super, s) = await AccountAsync("super");
        var (trainee, t) = await AccountAsync("trainee", AccessLevel.Trainee, s);
        var session = NewUid();
        var draft = await trainee.PushOneAsync(Test(session, t, "trainee", null, "Draft"));
        Accepted(draft);
        Accepted(await super.PushOneAsync(Test(session, t, "super", $"{t} {s}", baseSeq: draft.Seq)));
        var request = Review(session, t, s);
        request.Row!["Supervised"] = 1;
        Forbidden(await trainee.PushOneAsync(request));
    }

    /// <summary>A push with fewer holders is an ordinary change: the service puts the missing ones back, and nobody's list is refused.</summary>
    [Fact]
    public async Task The_holder_list_only_grows()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (taker, b) = await AccountAsync("taker");
        var (_, c) = await AccountAsync("third");
        var session = NewUid();
        var last = await author.PushOneAsync(Test(session, a, "taker", $"{a} {b}", "Draft"));
        Accepted(last);
        foreach (var driver in new[] { taker, _admin })
            foreach (var fewer in new[] { null, "", a })
            {
                var before = last.Seq;
                last = await driver.PushOneAsync(Test(session, a, "taker", fewer, "Draft", baseSeq: before));
                Accepted(last);
                Assert.Equal($"{a} {b}", HoldersOf(session));
                Assert.True(last.Seq > before);   // a new version, so the pull that follows gives the list back to the computer that lacks it
            }

        // An app that does not know the column leaves it as it is; more holders, in any order, join at the end.
        last = await taker.PushOneAsync(Test(session, a, "taker", null, "Draft", baseSeq: last.Seq, sendHolders: false));
        Accepted(last);
        Assert.Equal($"{a} {b}", HoldersOf(session));
        Accepted(await taker.PushOneAsync(Test(session, a, "third", $"{c} {b} {a}", "Draft", baseSeq: last.Seq)));
        Assert.Equal($"{a} {b} {c}", HoldersOf(session));
    }

    [Fact]
    public async Task A_draft_changed_elsewhere_before_the_handover_arrived_wins_or_loses_by_time_and_the_holders_stay()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (_, b) = await AccountAsync("taker");
        var session = NewUid();
        var first = await author.PushOneAsync(Test(session, a, "author", null, "Draft"));
        var earlier = Test(session, a, "author", null, "Draft", baseSeq: first.Seq);
        Accepted(await author.PushOneAsync(Test(session, a, "taker", $"{a} {b}", "Draft", baseSeq: first.Seq)));

        var lost = await author.PushOneAsync(earlier);
        Assert.Equal(ChangeStatus.Lost, lost.Status);
        Assert.Equal($"{a} {b}", SyncPayload.Row(lost.Payload!)[Holders]!.GetValue<string>());
        Accepted(await author.PushOneAsync(Test(session, a, "author", null, "Draft", baseSeq: first.Seq)));   // the later change, from another computer
        Assert.Equal(("author", $"{a} {b}"), (StoredRowOf(session)["Physicist"]!.GetValue<string>(), HoldersOf(session)));
    }

    [Fact]
    public async Task A_test_signed_offline_before_the_handover_arrived_wins_and_keeps_the_holders()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (taker, b) = await AccountAsync("taker");
        var session = NewUid();
        var first = await author.PushOneAsync(Test(session, a, "author", null, "Draft"));
        var signedOffline = Test(session, a, "author", null, signed: "2026-11-08", baseSeq: first.Seq);
        Accepted(await author.PushOneAsync(Test(session, a, "taker", $"{a} {b}", "Draft", baseSeq: first.Seq)));

        var signed = await author.PushOneAsync(signedOffline);
        Accepted(signed);
        Assert.Equal(("2026-11-08", $"{a} {b}"), (StoredRowOf(session)["SignedDate"]!.GetValue<string>(), HoldersOf(session)));
        // Locked from now on: neither a draft nor another list of holders changes it, and the same record again is no change.
        Assert.NotEqual(ChangeStatus.Accepted, (await taker.PushOneAsync(Test(session, a, "taker", $"{a} {b}", "Draft", baseSeq: signed.Seq))).Status);
        Assert.NotEqual(ChangeStatus.Accepted, (await _admin.PushOneAsync(Test(session, a, "author", $"{a} {b} {_adminUid}", signed: "2026-11-08", baseSeq: signed.Seq))).Status);
        var again = await author.PushOneAsync(Test(session, a, "author", null, signed: "2026-11-08", baseSeq: signed.Seq));
        Assert.Equal((ChangeStatus.Accepted, signed.Seq), (again.Status, again.Seq));
        Assert.Equal($"{a} {b}", HoldersOf(session));
    }

    [Fact]
    public async Task A_signed_record_without_the_column_takes_an_empty_list_as_no_change()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var session = NewUid();
        var signed = await author.PushOneAsync(Test(session, a, "author", null, signed: "2026-11-08", sendHolders: false));
        foreach (var none in new[] { null, "", NewUid() })
        {
            var again = await author.PushOneAsync(Test(session, a, "author", none, signed: "2026-11-08", baseSeq: signed.Seq));
            Assert.Equal((ChangeStatus.Accepted, signed.Seq), (again.Status, again.Seq));
        }

        Assert.False(StoredRowOf(session).ContainsKey(Holders));
    }

    [Fact]
    public async Task A_trainees_push_without_the_column_is_accepted_and_keeps_the_holders()
    {
        await SetUpAsync();
        var (super, s) = await AccountAsync("super");
        var (trainee, t) = await AccountAsync("trainee", AccessLevel.Trainee, s);
        var session = NewUid();
        var draft = await trainee.PushOneAsync(Test(session, t, "trainee", null, "Draft", sendHolders: false));
        Accepted(draft);
        var held = await super.PushOneAsync(Test(session, t, "trainee", s, "Draft", baseSeq: draft.Seq));
        Accepted(held);
        Accepted(await trainee.PushOneAsync(Test(session, t, "trainee", null, "Draft", baseSeq: held.Seq, sendHolders: false)));
        Assert.Equal(s, HoldersOf(session));
    }

    /// <summary>Only live accounts join the list, at most 50 in all; the others are left out and the record is taken.</summary>
    [Fact]
    public async Task Only_live_accounts_join_the_holders_and_at_most_fifty()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (_, gone) = await AccountAsync("gone");
        var kept = NewUid();
        var held = await author.PushOneAsync(Test(kept, a, "author", $"{a} {gone}", "Draft"));
        Accepted(held);
        Accepted(await _admin.PushOneAsync(Del("Users", gone, _s.Get<IRowStore>().Find(gone)!.Seq)));
        Accepted(await author.PushOneAsync(Test(kept, a, "author", a, "Draft", baseSeq: held.Seq)));
        Assert.Equal($"{a} {gone}", HoldersOf(kept));   // once on the list, always on it

        var session = NewUid();
        Accepted(await author.PushOneAsync(Test(session, a, "author", $"nonsense {NewUid()} {_unit} {gone} {a}", "Draft")));
        Assert.Equal(a, HoldersOf(session));

        var many = new List<string>();
        for (var i = 0; i < DraftHolders.Most + 5; i++)
        {
            many.Add(NewUid());
            Accepted(await _admin.PushOneAsync(User(many[^1], "person" + i, AccessLevel.Physicist)));
        }

        var crowd = NewUid();
        var first = await author.PushOneAsync(Test(crowd, a, "author", a, "Draft"));
        Accepted(await author.PushOneAsync(Test(crowd, a, "author", string.Join(' ', many), "Draft", baseSeq: first.Seq)));
        Assert.Equal([a, .. many.Take(DraftHolders.Most - 1)], DraftHolders.Parse(HoldersOf(crowd)));
    }

    [Fact]
    public async Task Taking_a_colleagues_test_over_without_joining_the_holders_is_refused()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (taker, b) = await AccountAsync("taker");
        var session = NewUid();
        var first = await author.PushOneAsync(Test(session, a, "author", null, "Draft"));
        Forbidden(await taker.PushOneAsync(Test(session, a, "taker", null, "Draft", baseSeq: first.Seq)));
        Accepted(await taker.PushOneAsync(Test(session, a, "taker", $"{a} {b}", "Draft", baseSeq: first.Seq)));
    }

    /// <summary>The list is a column of the record, so a signature locks it; records signed before the column exist unchanged.</summary>
    [Fact]
    public async Task A_signed_record_keeps_its_holders_and_an_old_one_its_hash()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (_, b) = await AccountAsync("taker");
        var session = NewUid();
        var signed = await author.PushOneAsync(Test(session, a, "author", null, signed: "2026-11-08", sendHolders: false));
        Accepted(signed);
        var before = StoredRowOf(session).ToJsonString();
        Assert.NotEqual(ChangeStatus.Accepted, (await author.PushOneAsync(Test(session, a, "author", $"{a} {b}", signed: "2026-11-08", baseSeq: signed.Seq))).Status);
        Assert.Equal(before, StoredRowOf(session).ToJsonString());
        Assert.DoesNotContain(Holders, before, StringComparison.Ordinal);
    }

    [Fact]
    public void The_reviewed_content_hash_does_not_depend_on_the_holders()
    {
        JsonObject Payload(string? holders) => new()
        {
            ["row"] = holders is null ? Row(("Status", "Complete"), ("Notes", "n")) : Row(("Status", "Complete"), ("Notes", "n"), (Holders, holders)),
            ["children"] = new JsonObject { ["TestResults"] = new JsonArray(), ["TestSessionInstruments"] = new JsonArray() }
        };
        Assert.Equal(ReviewContent.Hash(Payload(null)), ReviewContent.Hash(Payload("a b")));
    }
}
