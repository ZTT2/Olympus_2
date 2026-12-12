using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// ADM.16: the sync service honours a physicist's synced permission overrides (<see cref="PermissionOverrides"/>) for what it
/// enforces: no signature or amendment without Sign Tests, no test session delete without Delete Tests, no review asked of or
/// decided by an account without Approve Peer Reviews. Only an administrator pushes the column; an administrator's own overrides
/// change nothing.
/// </summary>
public sealed class PermissionOverrideWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _site = NewUid(), _unit = NewUid(), _adminUid = NewUid();
    private int _minute;

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        var admin = User(_adminUid, "admin", AccessLevel.Administrator);
        admin.Row![PermissionOverrides.Column] = "-SignTests -DeleteTests -ReviewTests";   // counts for nobody but a physicist
        Accepted(await _admin.PushOneAsync(admin));
        Accepted(await _admin.PushOneAsync(Site(_site, "A")));
        Accepted(await _admin.PushOneAsync(Unit(_unit, _site, "SN-A")));
    }

    private async Task<(SyncDriver Driver, string Uid)> AccountAsync(string name, string? overrides = null)
    {
        _s.AddAccount(name, AccessLevel.Physicist);
        var uid = NewUid();
        var user = User(uid, name, AccessLevel.Physicist);
        user.Row![PermissionOverrides.Column] = overrides;
        Accepted(await _admin.PushOneAsync(user));
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private static PushChange Review(string session, string by, string to, string state = ReviewWrites.Requested, string? request = null,
        string? decided = null) =>
        Up("TestReviews", NewUid(), Row(("SessionID", Link(session)), ("ContentHash", "c1:x"), ("State", state), ("Comment", null),
            ("RequestedByUserID", Link(by)), ("RequestedToUserID", Link(to)), ("RequestedDate", "2026-11-08T10:00:00Z"), ("DecidedDate", decided),
            ("Supervised", 0), ("RequestID", request is null ? null : Link(request))));

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    [Fact]
    public async Task A_denied_physicist_neither_signs_amends_nor_deletes_a_test_session()
    {
        await SetUpAsync();
        var (denied, d) = await AccountAsync("denied", "-SignTests -DeleteTests");
        var (allowed, _) = await AccountAsync("allowed");

        var session = NewUid();
        var created = await denied.PushOneAsync(TestSession(session, _unit, "Complete", createdBy: d));
        Accepted(created);   // an unsigned test is still written
        Forbidden(await denied.PushOneAsync(TestSession(session, _unit, "Complete", "2026-11-08", baseSeq: created.Seq, at: Clock.At(++_minute), createdBy: d)));
        var signed = await allowed.PushOneAsync(TestSession(session, _unit, "Complete", "2026-11-08", baseSeq: created.Seq, at: Clock.At(++_minute), createdBy: d));
        Accepted(signed);
        // An amendment of the signed session is refused; sending it back unchanged is no change.
        Forbidden(await denied.PushOneAsync(TestSession(session, _unit, "Complete", "2026-11-08", version: 2, baseSeq: signed.Seq, at: Clock.At(++_minute),
            notes: "Amended", createdBy: d)));

        var draft = NewUid();
        var draftResult = await denied.PushOneAsync(TestSession(draft, _unit, createdBy: d));
        Accepted(draftResult);
        Forbidden(await denied.PushOneAsync(Del("TestSessions", draft, draftResult.Seq)));
        Accepted(await allowed.PushOneAsync(Del("TestSessions", draft, draftResult.Seq)));
    }

    [Fact]
    public async Task A_review_is_never_asked_of_or_decided_by_an_account_without_approve_peer_reviews()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (denied, d) = await AccountAsync("denied", "-ReviewTests");
        var (peer, p) = await AccountAsync("peer");
        var session = NewUid();
        Accepted(await author.PushOneAsync(TestSession(session, _unit, "Complete", createdBy: a)));

        Forbidden(await author.PushOneAsync(Review(session, a, d)));
        var request = await author.PushOneAsync(Review(session, a, p));
        Accepted(request);

        // The administrator takes the permission from the peer after the request: its decision is refused.
        var stored = Store.Find(p)!;
        var user = User(p, "peer", AccessLevel.Physicist) with { BaseSeq = stored.Seq, ChangedAt = Clock.At(++_minute) };
        user.Row![PermissionOverrides.Column] = "-ReviewTests";
        Accepted(await _admin.PushOneAsync(user));
        Forbidden(await peer.PushOneAsync(Review(session, a, p, ReviewWrites.Approved, request.Uid, "2026-11-08T10:30:00Z")));
        Assert.NotNull(denied);
    }

    [Fact]
    public async Task An_administrators_own_overrides_change_nothing()
    {
        await SetUpAsync();   // the administrator's record says "-SignTests -DeleteTests -ReviewTests"
        var session = NewUid();
        var created = await _admin.PushOneAsync(TestSession(session, _unit, "Complete", createdBy: _adminUid));
        Accepted(created);
        var draft = NewUid();
        var draftResult = await _admin.PushOneAsync(TestSession(draft, _unit, createdBy: _adminUid));
        Accepted(draftResult);
        Accepted(await _admin.PushOneAsync(Del("TestSessions", draft, draftResult.Seq)));
        Accepted(await _admin.PushOneAsync(TestSession(session, _unit, "Complete", "2026-11-08", baseSeq: created.Seq, at: Clock.At(++_minute),
            createdBy: _adminUid)));
    }

    [Fact]
    public async Task Only_an_administrator_pushes_the_overrides()
    {
        await SetUpAsync();
        var (phys, uid) = await AccountAsync("phys", "-SignTests");
        var stored = Store.Find(uid)!;
        var own = User(uid, "phys", AccessLevel.Physicist) with { BaseSeq = stored.Seq, ChangedAt = Clock.At(++_minute) };
        own.Row![PermissionOverrides.Column] = null;   // lifting its own deny
        Forbidden(await phys.PushOneAsync(own));
        Assert.True(PermissionOverrides.Denies(SyncPayload.Row(JsonNode.Parse(Store.Find(uid)!.Payload)!.AsObject()), PermissionOverrides.SignTests));
    }
}
