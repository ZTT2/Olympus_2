using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// B4.20: a comment pinned to a test in progress (a Draft test session) is written on the sync service only by the people who worked
/// on it and the physicists and administrators who may review it; the junior's draft is read by staff as before. Refusals are
/// tested here, the same rule shows in the app (<c>LiveWatch</c>).
/// </summary>
public sealed class LiveWatchWritesTests : IDisposable
{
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

    private async Task<(SyncDriver Driver, string Uid)> AccountAsync(string name, string level = AccessLevel.Physicist, bool senior = false,
        string? permissions = null)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        var user = User(uid, name, level);
        user.Row![ReviewWrites.SeniorReviewerColumn] = senior ? 1 : 0;
        if (permissions is not null) user.Row![PermissionOverrides.Column] = permissions;
        Accepted(await _admin.PushOneAsync(user));
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    private async Task<string> SessionAsync(string creator, string status = "Draft")
    {
        var uid = NewUid();
        Accepted(await _admin.PushOneAsync(TestSession(uid, _unit, status, createdBy: creator, at: Clock.At(++_minute))));
        return uid;
    }

    private static PushChange Comment(string session, string author, string body = "[test:ctdi] Recheck the chamber position", string entity = "TestSession") =>
        Up("RecordComments", NewUid(), Row(("Entity", entity), ("EntityUid", session), ("Kind", "Comment"), ("UserID", Link(author)),
            ("CreatedAt", "2026-12-01T10:00:00Z"), ("Body", body)));

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    [Fact]
    public async Task A_senior_pins_a_comment_on_a_draft_and_the_junior_may_answer()
    {
        await SetUpAsync();
        var (junior, j) = await AccountAsync("junior");
        var (senior, s) = await AccountAsync("senior");
        var draft = await SessionAsync(j);

        Accepted(await senior.PushOneAsync(Comment(draft, s)));
        Accepted(await junior.PushOneAsync(Comment(draft, j, "[test:ctdi] Done, moved it")));   // the author answers
        Accepted(await _admin.PushOneAsync(Comment(draft, _adminUid)));
    }

    [Fact]
    public async Task An_account_whose_permissions_take_review_away_may_not_comment_on_a_draft_but_may_elsewhere()
    {
        await SetUpAsync();
        var (_, j) = await AccountAsync("junior");
        var (blocked, b) = await AccountAsync("blocked", permissions: "-" + PermissionOverrides.ReviewTests);
        var draft = await SessionAsync(j);
        var complete = await SessionAsync(j, "Complete");

        Forbidden(await blocked.PushOneAsync(Comment(draft, b)));
        Accepted(await blocked.PushOneAsync(Comment(complete, b)));   // only a test in progress is held to the rule
        Accepted(await blocked.PushOneAsync(Comment(draft, b, entity: "Unit")));   // a comment on anything else is not a test comment
    }

    [Fact]
    public async Task Under_senior_reviewers_only_a_senior_reviewer_comments_on_a_draft()
    {
        await SetUpAsync();
        var (_, j) = await AccountAsync("junior");
        var (peer, p) = await AccountAsync("peer");
        var (senior, s) = await AccountAsync("senior", senior: true);
        var draft = await SessionAsync(j);
        Accepted(await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", ReviewWrites.ReviewerRuleKey),
            Row(("Value", ReviewWrites.SeniorReviewers)), null, Clock.At(++_minute))));

        Forbidden(await peer.PushOneAsync(Comment(draft, p)));
        Accepted(await senior.PushOneAsync(Comment(draft, s)));
    }

    [Fact]
    public async Task Under_senior_reviewers_a_seniors_ActiveUntil_is_judged_at_the_push_time()
    {
        await SetUpAsync();
        var (_, j) = await AccountAsync("junior");
        var (ended, e) = await AccountAsync("ended", senior: true);
        var draft = await SessionAsync(j);
        var user = User(e, "ended", AccessLevel.Physicist) with { BaseSeq = _s.Get<IRowStore>().Find(e)!.Seq, ChangedAt = Clock.At(++_minute) };
        user.Row![ReviewWrites.SeniorReviewerColumn] = 1;
        user.Row!["ActiveUntil"] = "2026-11-20";   // after the push time (2026-11-08), before the test machine's clock
        Accepted(await _admin.PushOneAsync(user));
        Accepted(await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", ReviewWrites.ReviewerRuleKey),
            Row(("Value", ReviewWrites.SeniorReviewers)), null, Clock.At(++_minute))));

        Accepted(await ended.PushOneAsync(Comment(draft, e)));   // still a senior reviewer at the push's time
    }

    [Fact]
    public async Task A_comment_in_another_accounts_name_is_still_refused()
    {
        await SetUpAsync();
        var (_, j) = await AccountAsync("junior");
        var (senior, _) = await AccountAsync("senior");
        var draft = await SessionAsync(j);

        Forbidden(await senior.PushOneAsync(Comment(draft, j)));
    }

    [Fact]
    public async Task A_client_account_never_writes_a_comment_on_a_test()
    {
        await SetUpAsync();
        var (_, j) = await AccountAsync("junior");
        var (client, c) = await AccountAsync("client", AccessLevel.Client);
        var draft = await SessionAsync(j);

        Forbidden(await client.PushOneAsync(Comment(draft, c)));
    }
}
