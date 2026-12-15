using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// D306: who may push a peer review row (<see cref="ReviewWrites"/>). Rows are only added: a request of the pushing account to
/// another, a decision by the account the session's newest open request was asked of (never its author), naming that request.
/// No change, no delete except with the session, no date ahead of the service's clock; an administrator never decides its own.
/// </summary>
public sealed class ReviewWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _site = NewUid(), _unit = NewUid(), _session = NewUid(), _adminUid = NewUid();
    private long _sessionSeq;

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator));
        var response = await _admin.PushAsync(Site(_site, "A"), Unit(_unit, _site, "SN-A"), TestSession(_session, _unit, "Complete"));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _sessionSeq = response.Results[^1].Seq!.Value;
    }

    /// <summary>A physicist account and its synced user record.</summary>
    private async Task<(SyncDriver Driver, string Uid)> PhysicistAsync(string name)
    {
        _s.AddAccount(name, AccessLevel.Physicist);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(uid, name, AccessLevel.Physicist))).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static PushChange Review(string session, string by, string to, string state = ReviewWrites.Requested, string? request = null,
        string requested = "2026-11-08T10:00:00Z", string? decided = null, string? uid = null) =>
        Up("TestReviews", uid ?? NewUid(), Row(("SessionID", Link(session)), ("ContentHash", "c1:x"), ("State", state), ("Comment", null),
            ("RequestedByUserID", Link(by)), ("RequestedToUserID", Link(to)), ("RequestedDate", requested), ("DecidedDate", decided),
            ("Supervised", 0), ("RequestID", request is null ? null : Link(request))));

    private static PushChange Decision(string session, string by, string to, string? request, string state = ReviewWrites.Approved,
        string decided = "2026-11-08T11:00:00Z") =>
        Review(session, by, to, state, request, decided: decided);

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    [Fact]
    public async Task An_imported_test_is_never_reviewed()
    {
        await SetUpAsync();
        var (author, a) = await PhysicistAsync("author");
        var (_, p) = await PhysicistAsync("peer");
        var imported = NewUid();
        Accepted(await author.PushOneAsync(Up("TestSessions", imported, Row(("UnitID", Link(_unit)), ("TestDate", "2021-04-03"), ("Status", "Imported"), ("Version", 1),
            ("ImportedDate", "2026-11-08 12:00:00"), ("ImportedByUserID", Link(a)), ("ImportedBy", "author")))));
        Forbidden(await author.PushOneAsync(Review(imported, a, p)));
        Forbidden(await _admin.PushOneAsync(Review(imported, _adminUid, p)));
    }

    [Fact]
    public async Task A_physicist_asks_another_and_only_the_one_asked_decides_the_newest_open_request()
    {
        await SetUpAsync();
        var (author, a) = await PhysicistAsync("author");
        var (peer, p) = await PhysicistAsync("peer");
        var (other, o) = await PhysicistAsync("other");

        Forbidden(await author.PushOneAsync(Review(_session, a, a)));    // of itself
        Forbidden(await author.PushOneAsync(Review(_session, p, o)));    // in another's name
        Forbidden(await author.PushOneAsync(Review(_session, a, p, decided: "2026-11-08T10:30:00Z")));   // a request is not decided
        var request = await author.PushOneAsync(Review(_session, a, p));
        Accepted(request);

        Forbidden(await other.PushOneAsync(Decision(_session, a, o, request.Uid)));    // not asked of it
        Forbidden(await other.PushOneAsync(Decision(_session, a, p, request.Uid)));    // in the reviewer's name
        Forbidden(await author.PushOneAsync(Decision(_session, a, p, request.Uid)));   // the author
        Forbidden(await peer.PushOneAsync(Decision(_session, a, p, request: null)));   // names no request
        Forbidden(await peer.PushOneAsync(Review(_session, a, p, ReviewWrites.Approved, request.Uid)));   // undated
        Forbidden(await peer.PushOneAsync(Decision(_session, a, p, request.Uid, state: "Signed")));
        Accepted(await peer.PushOneAsync(Decision(_session, a, p, request.Uid)));
        Forbidden(await peer.PushOneAsync(Decision(_session, a, p, request.Uid, ReviewWrites.Returned)));   // already decided

        var again = await author.PushOneAsync(Review(_session, a, p, requested: "2026-11-08T11:30:00Z"));
        Accepted(again);
        Forbidden(await peer.PushOneAsync(Decision(_session, a, p, request.Uid, ReviewWrites.Returned)));   // not the newest request
        Accepted(await peer.PushOneAsync(Decision(_session, a, p, again.Uid, ReviewWrites.Returned, "2026-11-08T11:45:00Z")));
    }

    [Fact]
    public async Task A_review_row_is_never_changed_or_deleted_alone_but_goes_with_its_session()
    {
        await SetUpAsync();
        var (author, a) = await PhysicistAsync("author");
        var (peer, p) = await PhysicistAsync("peer");
        var request = await author.PushOneAsync(Review(_session, a, p));
        Accepted(request);

        var changed = Review(_session, a, p, uid: request.Uid) with { BaseSeq = request.Seq, ChangedAt = Clock.At(1) };
        changed.Row!["Comment"] = "edited";
        Forbidden(await author.PushOneAsync(changed));
        Forbidden(await author.PushOneAsync(Del("TestReviews", request.Uid, request.Seq, _session, Clock.At(1))));
        Forbidden(await peer.PushOneAsync(Del("TestReviews", request.Uid, request.Seq, _session, Clock.At(1))));
        Assert.False(Store.Find(request.Uid)!.Deleted);

        // Deleting the (unsigned) session deletes its review rows with it.
        var gone = await author.PushAsync(Del("TestSessions", _session, _sessionSeq, at: Clock.At(2)),
            Del("TestReviews", request.Uid, request.Seq, _session, Clock.At(2)));
        Assert.All(gone.Results, Accepted);
        Assert.True(Store.Find(request.Uid)!.Deleted);
    }

    [Fact]
    public async Task A_review_row_dated_ahead_of_the_service_clock_is_refused()
    {
        await SetUpAsync();   // the service's clock: 2026-11-08 12:00 UTC
        var (author, a) = await PhysicistAsync("author");
        var (peer, p) = await PhysicistAsync("peer");
        Forbidden(await author.PushOneAsync(Review(_session, a, p, requested: "2026-11-08T12:30:00Z")));
        Forbidden(await author.PushOneAsync(Review(_session, a, p, requested: "2099-01-01 00:00:00")));
        Forbidden(await author.PushOneAsync(Review(_session, a, p, requested: "soon")));
        var request = await author.PushOneAsync(Review(_session, a, p, requested: "2026-11-08T12:05:00Z"));   // within the skew allowed
        Accepted(request);
        Forbidden(await peer.PushOneAsync(Decision(_session, a, p, request.Uid, decided: "2026-11-09T00:00:00Z")));
        Accepted(await peer.PushOneAsync(Decision(_session, a, p, request.Uid, decided: "2026-11-08T12:06:00Z")));
    }

    [Fact]
    public async Task An_administrator_writes_review_rows_but_never_decides_its_own_request()
    {
        await SetUpAsync();
        var (author, a) = await PhysicistAsync("author");
        var (_, p) = await PhysicistAsync("peer");
        var own = await _admin.PushOneAsync(Review(_session, _adminUid, p));
        Accepted(own);
        Forbidden(await _admin.PushOneAsync(Decision(_session, _adminUid, p, own.Uid)));          // its own request
        Forbidden(await _admin.PushOneAsync(Decision(_session, _adminUid, _adminUid, own.Uid)));  // asked of itself
        Forbidden(await _admin.PushOneAsync(Decision(_session, p, p, null)));                     // anyone's self-approval

        var request = await author.PushOneAsync(Review(_session, a, p, requested: "2026-11-08T11:00:00Z"));
        Accepted(request);
        // D326: an administrator's decision is checked like anyone's: only the account asked decides.
        Forbidden(await _admin.PushOneAsync(Decision(_session, a, p, request.Uid, decided: "2026-11-08T11:30:00Z")));
        var ofAdmin = await author.PushOneAsync(Review(_session, a, _adminUid, requested: "2026-11-08T11:40:00Z"));
        Accepted(ofAdmin);
        Accepted(await _admin.PushOneAsync(Decision(_session, a, _adminUid, ofAdmin.Uid, decided: "2026-11-08T11:45:00Z")));
    }

    [Fact]
    public void The_content_hash_covers_what_the_reviewer_saw_and_nothing_else()
    {
        static JsonObject Payload(Action<JsonObject, JsonArray, JsonArray>? change = null)
        {
            var row = new JsonObject
            {
                ["UnitID"] = Link("u1"), ["TestDate"] = "2026-11-02 00:00:00", ["Status"] = "Complete", ["OverallResult"] = "Pass",
                ["Notes"] = "ok", ["Physicist"] = "Ann", ["ModifiedDate"] = "2026-11-02 10:00:00", ["Version"] = 1
            };
            var results = new JsonArray(
                new JsonObject { ["TestID"] = "kvp", ["ResultValue"] = 80.2, ["Status"] = "Pass", ["Notes"] = null, ["SortOrder"] = 0 },
                new JsonObject { ["TestID"] = "hvl", ["ResultValue"] = 3.1, ["Status"] = "Pass", ["Notes"] = null, ["SortOrder"] = 1 });
            var instruments = new JsonArray(new JsonObject { ["InstrumentID"] = Link("i1"), ["SerialNumber"] = "S1" });
            change?.Invoke(row, results, instruments);
            return new JsonObject
            {
                ["row"] = row, ["children"] = new JsonObject { ["TestResults"] = results, ["TestSessionInstruments"] = instruments }
            };
        }

        var hash = ReviewContent.Hash(Payload());
        Assert.StartsWith(ReviewContent.Prefix, hash);
        // Not the version stamps, the name or the order an installation reads the rows in; a round trip through JSON text either.
        Assert.Equal(hash, ReviewContent.Hash(Payload((r, _, _) => { r["ModifiedDate"] = "2027-01-01"; r["Version"] = 3; r["Physicist"] = "Bo"; })));
        Assert.Equal(hash, ReviewContent.Hash(Payload((_, res, _) => { var first = res[0]!; res.RemoveAt(0); res.Add(first); })));
        Assert.Equal(hash, ReviewContent.Hash(JsonNode.Parse(Payload().ToJsonString())!.AsObject()));
        // Every reviewed value.
        Assert.NotEqual(hash, ReviewContent.Hash(Payload((_, res, _) => res[0]!["ResultValue"] = 80.3)));
        Assert.NotEqual(hash, ReviewContent.Hash(Payload((_, res, _) => res[1]!["Status"] = "Not performed")));
        Assert.NotEqual(hash, ReviewContent.Hash(Payload((_, res, _) => res[1]!["Notes"] = "moved the chamber")));
        Assert.NotEqual(hash, ReviewContent.Hash(Payload((_, _, ins) => ins[0]!["SerialNumber"] = "S2")));
        Assert.NotEqual(hash, ReviewContent.Hash(Payload((r, _, _) => r["Notes"] = "changed")));
        Assert.NotEqual(hash, ReviewContent.Hash(Payload((r, _, _) => r["Status"] = "Draft")));
        Assert.NotEqual(hash, ReviewContent.Hash(Payload((r, _, _) => r["TestDate"] = "2026-11-03 00:00:00")));
        Assert.NotEqual(hash, ReviewContent.Hash(Payload((r, _, _) => r["UnitID"] = Link("u2"))));
        // Room conditions (added later): no value keeps the old hash, a value or a change of it clears an approval.
        Assert.Equal(hash, ReviewContent.Hash(Payload((r, _, _) => r["RoomConditions"] = null)));
        Assert.Equal(hash, ReviewContent.Hash(Payload((r, _, _) => r["RoomConditions"] = "")));
        var withRoom = ReviewContent.Hash(Payload((r, _, _) => r["RoomConditions"] = "{\"T\":21}"));
        Assert.NotEqual(hash, withRoom);
        Assert.NotEqual(withRoom, ReviewContent.Hash(Payload((r, _, _) => r["RoomConditions"] = "{\"T\":24}")));
        foreach (var column in ReviewContent.OptionalSessionColumns) Assert.NotNull(SyncSchema.Find("TestSessions")!.Column(column));
        foreach (var column in ReviewContent.SessionColumns) Assert.NotNull(SyncSchema.Find("TestSessions")!.Column(column));
        Assert.Equal("TestReviews", SyncSchema.Find(ReviewWrites.Table)!.Column(ReviewWrites.RequestColumn)!.Target);
    }
}
