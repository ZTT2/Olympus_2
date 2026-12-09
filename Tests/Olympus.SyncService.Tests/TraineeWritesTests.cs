using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// D306: what a supervised trainee may push (<see cref="TraineeWrites"/>): unsigned Draft and Complete test sessions and its own
/// review request to its supervisor; sessions it started only (it is named as who tested). Never a signature, a change of a signed
/// session or of another's, a move to another unit, a decision, a delete or a restore.
/// </summary>
public sealed class TraineeWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _site = NewUid(), _unit = NewUid(), _physicist = NewUid(), _other = NewUid(), _signed = NewUid();
    private readonly Dictionary<string, long> _seq = new();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        var response = await _admin.PushAsync(Site(_site, "A"), Unit(_unit, _site, "SN-A"), User(_physicist, "phys", AccessLevel.Physicist),
            User(_other, "other", AccessLevel.Physicist), TestSession(_signed, _unit, "Complete", "2026-11-01"));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        foreach (var r in response.Results) _seq[r.Uid] = r.Seq!.Value;
    }

    /// <summary>A trainee account and its synced user record, supervised by <paramref name="supervisor"/> (or nobody).</summary>
    private async Task<(SyncDriver Driver, string UserUid)> TraineeAsync(string name, string? supervisor)
    {
        _s.AddAccount(name, AccessLevel.Trainee);
        var uid = NewUid();
        var user = User(uid, name, AccessLevel.Trainee);
        user.Row![TraineeWrites.SupervisorColumn] = supervisor is null ? null : Link(supervisor);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(user)).Status);
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static PushChange Review(string session, string by, string to, string state = TraineeWrites.Requested, int supervised = 1,
        string? decided = null) =>
        Up("TestReviews", NewUid(), Row(("SessionID", Link(session)), ("ContentHash", "c1:x"), ("State", state), ("Comment", null),
            ("RequestedByUserID", Link(by)), ("RequestedToUserID", Link(to)), ("RequestedDate", "2026-11-08 10:00:00"),
            ("DecidedDate", decided), ("Supervised", supervised)));

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    [Fact]
    public async Task A_supervised_trainee_pushes_its_unsigned_sessions_and_its_own_request_to_its_supervisor()
    {
        await SetUpAsync();
        var (trainee, me) = await TraineeAsync("trainee", _physicist);
        var session = NewUid();
        var draft = await trainee.PushOneAsync(TestSession(session, _unit, "Draft", createdBy: me));
        Assert.Equal(ChangeStatus.Accepted, draft.Status);
        var complete = await trainee.PushOneAsync(TestSession(session, _unit, "Complete", baseSeq: draft.Seq, at: Clock.At(1), createdBy: me));
        Assert.Equal(ChangeStatus.Accepted, complete.Status);
        Assert.Equal(ChangeStatus.Accepted, (await trainee.PushOneAsync(Review(session, me, _physicist))).Status);
    }

    [Fact]
    public async Task A_trainee_never_signs_changes_a_signed_session_or_deletes()
    {
        await SetUpAsync();
        var (trainee, me) = await TraineeAsync("trainee", _physicist);
        Forbidden(await trainee.PushOneAsync(TestSession(NewUid(), _unit, "Complete", "2026-11-08", createdBy: me)));
        Forbidden(await trainee.PushOneAsync(TestSession(NewUid(), _unit, "Amended", createdBy: me)));
        Forbidden(await trainee.PushOneAsync(TestSession(_signed, _unit, "Complete", "2026-11-01", notes: "changed", baseSeq: _seq[_signed], at: Clock.At(1), createdBy: me)));

        var session = NewUid();
        var added = await trainee.PushOneAsync(TestSession(session, _unit, "Draft", createdBy: me));
        Assert.Equal(ChangeStatus.Accepted, added.Status);
        Forbidden(await trainee.PushOneAsync(Del("TestSessions", session, added.Seq, at: Clock.At(1))));
        Assert.False(Store.Find(session)!.Deleted);
    }

    [Fact]
    public async Task A_trainee_only_asks_its_supervisor_and_never_decides_a_review()
    {
        await SetUpAsync();
        var (trainee, me) = await TraineeAsync("trainee", _physicist);
        var session = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await trainee.PushOneAsync(TestSession(session, _unit, "Complete", createdBy: me))).Status);

        Forbidden(await trainee.PushOneAsync(Review(session, me, _other)));                                        // not its supervisor
        Forbidden(await trainee.PushOneAsync(Review(session, _other, _physicist)));                                // in another's name
        Forbidden(await trainee.PushOneAsync(Review(session, me, _physicist, "Approved", decided: "2026-11-08")));  // a decision
        Forbidden(await trainee.PushOneAsync(Review(session, me, _physicist, supervised: 0)));
        var request = await trainee.PushOneAsync(Review(session, me, _physicist));
        Assert.Equal(ChangeStatus.Accepted, request.Status);
        Forbidden(await trainee.PushOneAsync(Del("TestReviews", request.Uid, request.Seq, at: Clock.At(1))));
    }

    [Fact]
    public async Task An_unsupervised_trainee_writes_no_test_and_can_not_name_its_own_supervisor()
    {
        await SetUpAsync();
        var (trainee, me) = await TraineeAsync("trainee", supervisor: null);
        Forbidden(await trainee.PushOneAsync(TestSession(NewUid(), _unit, "Draft", createdBy: me)));

        var stored = Store.Find(me)!;
        var promote = User(me, "trainee", AccessLevel.Trainee) with { BaseSeq = stored.Seq, ChangedAt = Clock.At(1) };
        promote.Row![TraineeWrites.SupervisorColumn] = Link(_physicist);
        Forbidden(await trainee.PushOneAsync(promote));
        Assert.DoesNotContain(_physicist, Store.Find(me)!.Payload);
    }

    [Fact]
    public async Task A_trainee_never_brings_a_deleted_session_back()
    {
        await SetUpAsync();
        var (trainee, me) = await TraineeAsync("trainee", _physicist);
        var session = NewUid();
        var added = await trainee.PushOneAsync(TestSession(session, _unit, "Draft", createdBy: me));
        Assert.Equal(ChangeStatus.Accepted, added.Status);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del("TestSessions", session, added.Seq, at: Clock.At(1)))).Status);

        var restore = await trainee.PushOneAsync(TestSession(session, _unit, "Complete", baseSeq: added.Seq, at: Clock.At(2), createdBy: me));
        Assert.NotEqual(ChangeStatus.Accepted, restore.Status);
        Assert.True(Store.Find(session)!.Deleted);
    }

    [Fact]
    public async Task A_trainee_changes_only_its_own_sessions_on_their_unit_and_is_named_as_who_tested()
    {
        await SetUpAsync();
        var (trainee, me) = await TraineeAsync("trainee", _physicist);
        var (peer, peerUid) = await TraineeAsync("peer", _physicist);
        Forbidden(await trainee.PushOneAsync(TestSession(NewUid(), _unit, "Draft")));                       // no creator
        Forbidden(await trainee.PushOneAsync(TestSession(NewUid(), _unit, "Draft", createdBy: peerUid)));   // in another's name

        var session = NewUid();
        var mine = TestSession(session, _unit, "Complete", createdBy: me);
        mine.Row!["Physicist"] = "Dr. Somebody Else";
        var added = await trainee.PushOneAsync(mine);
        Assert.Equal(ChangeStatus.Accepted, added.Status);
        Assert.Equal("trainee", SyncPayload.Row(JsonNode.Parse(Store.Find(session)!.Payload)!.AsObject())["Physicist"]!.GetValue<string>());

        // Another trainee neither changes it nor takes it back to Draft, whatever creator it names.
        Forbidden(await peer.PushOneAsync(TestSession(session, _unit, "Draft", baseSeq: added.Seq, at: Clock.At(1), createdBy: me)));
        Forbidden(await peer.PushOneAsync(TestSession(session, _unit, "Draft", baseSeq: added.Seq, at: Clock.At(1), createdBy: peerUid)));
        // The trainee itself never moves it to another unit, nor hands it to another.
        var otherUnit = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Unit(otherUnit, _site, "SN-B"))).Status);
        Forbidden(await trainee.PushOneAsync(TestSession(session, otherUnit, "Complete", baseSeq: added.Seq, at: Clock.At(1), createdBy: me)));
        Forbidden(await trainee.PushOneAsync(TestSession(session, _unit, "Complete", baseSeq: added.Seq, at: Clock.At(1), createdBy: peerUid)));
        // A physicist's unsigned Complete session: a trainee never reopens it.
        var theirs = NewUid();
        var physicists = await _admin.PushOneAsync(TestSession(theirs, _unit, "Complete", createdBy: _physicist));
        Assert.Equal(ChangeStatus.Accepted, physicists.Status);
        Forbidden(await trainee.PushOneAsync(TestSession(theirs, _unit, "Draft", baseSeq: physicists.Seq, at: Clock.At(1), createdBy: me)));
        // Its own goes back to Draft.
        Assert.Equal(ChangeStatus.Accepted,
            (await trainee.PushOneAsync(TestSession(session, _unit, "Draft", baseSeq: added.Seq, at: Clock.At(2), createdBy: me))).Status);
    }

    [Fact]
    public void The_trainee_rules_name_real_columns()
    {
        Assert.Equal("Users", SyncSchema.Find("TestSessions")!.Column(TraineeWrites.CreatorColumn)!.Target);
        Assert.NotNull(SyncSchema.Find("TestSessions")!.Column(TraineeWrites.PhysicistColumn));
        foreach (var column in TraineeWrites.SignatureColumns) Assert.NotNull(SyncSchema.Find("TestSessions")!.Column(column));
        Assert.Equal("Users", SyncSchema.Find("Users")!.Column(TraineeWrites.SupervisorColumn)!.Target);
        Assert.Equal(PushLevel.AdministratorOnly, SyncSchema.Find("Users")!.Column(TraineeWrites.SupervisorColumn)!.Push);
        Assert.NotNull(SyncSchema.Find("TestReviews"));
    }
}
