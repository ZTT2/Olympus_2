using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// D-NEW-REVIEW: the sync service applies the synced reviewer rule (<see cref="ReviewWrites.ReviewerRuleKey"/>) to pushed review
/// rows as the desktop does: a self-approval only under Self-approval and never on a trainee's test, and under Senior reviewers
/// requests and decisions only with accounts whose synced Users record is marked <see cref="ReviewWrites.SeniorReviewerColumn"/>.
/// Only an administrator changes the rule or the mark.
/// </summary>
public sealed class ReviewerRuleWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _site = NewUid(), _unit = NewUid(), _session = NewUid(), _adminUid = NewUid();
    private long? _ruleSeq;
    private int _minute;

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(_adminUid, "admin", AccessLevel.Administrator));
        var response = await _admin.PushAsync(Site(_site, "A"), Unit(_unit, _site, "SN-A"), TestSession(_session, _unit, "Complete"));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
    }

    /// <summary>The administrator sets the reviewer rule.</summary>
    private async Task SetRuleAsync(string rule)
    {
        var result = await _admin.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", ReviewWrites.ReviewerRuleKey),
            Row(("Value", rule)), _ruleSeq, Clock.At(++_minute)));
        Accepted(result);
        _ruleSeq = result.Seq;
    }

    /// <summary>A physicist account and its synced user record, marked as a senior reviewer when asked.</summary>
    private async Task<(SyncDriver Driver, string Uid)> PhysicistAsync(string name, bool senior = false)
    {
        _s.AddAccount(name, AccessLevel.Physicist);
        var uid = NewUid();
        var user = User(uid, name, AccessLevel.Physicist);
        user.Row![ReviewWrites.SeniorReviewerColumn] = senior ? 1 : 0;
        Accepted(await _admin.PushOneAsync(user));
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    /// <summary>The administrator marks or unmarks a senior reviewer.</summary>
    private async Task MarkAsync(string uid, string name, bool senior)
    {
        var user = User(uid, name, AccessLevel.Physicist) with { BaseSeq = Store.Find(uid)!.Seq, ChangedAt = Clock.At(++_minute) };
        user.Row![ReviewWrites.SeniorReviewerColumn] = senior ? 1 : 0;
        Accepted(await _admin.PushOneAsync(user));
    }

    private static PushChange Review(string session, string by, string to, string state = ReviewWrites.Requested, string? request = null,
        string requested = "2026-11-08T10:00:00Z", string? decided = null, int supervised = 0) =>
        Up("TestReviews", NewUid(), Row(("SessionID", Link(session)), ("ContentHash", "c1:x"), ("State", state), ("Comment", null),
            ("RequestedByUserID", Link(by)), ("RequestedToUserID", Link(to)), ("RequestedDate", requested), ("DecidedDate", decided),
            ("Supervised", supervised), ("RequestID", request is null ? null : Link(request))));

    /// <summary>A self-approval: Approved, asked by and of the author, naming no request.</summary>
    private static PushChange SelfApproval(string session, string author, string at = "2026-11-08T11:00:00Z", int supervised = 0) =>
        Review(session, author, author, ReviewWrites.Approved, decided: at, requested: at, supervised: supervised);

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    [Fact]
    public async Task A_self_approval_is_accepted_only_under_self_approval_and_never_while_a_review_waits()
    {
        await SetUpAsync();
        var (author, a) = await PhysicistAsync("author");
        var (peer, p) = await PhysicistAsync("peer");

        Forbidden(await author.PushOneAsync(SelfApproval(_session, a)));   // Peer review (never set)
        await SetRuleAsync(ReviewWrites.PeerReview);
        Forbidden(await author.PushOneAsync(SelfApproval(_session, a)));
        Forbidden(await _admin.PushOneAsync(SelfApproval(_session, _adminUid)));   // an administrator's own too

        await SetRuleAsync(ReviewWrites.SelfApproval);
        Forbidden(await author.PushOneAsync(SelfApproval(_session, p)));            // in another's name
        Forbidden(await author.PushOneAsync(SelfApproval(_session, a, supervised: 1)));   // a trainee's test
        Forbidden(await author.PushOneAsync(SelfApproval(_session, a, at: "2099-01-01T00:00:00Z")));
        var request = await author.PushOneAsync(Review(_session, a, p));
        Accepted(request);
        Forbidden(await author.PushOneAsync(SelfApproval(_session, a)));            // a review waits
        Accepted(await peer.PushOneAsync(Review(_session, a, p, ReviewWrites.Returned, request.Uid, decided: "2026-11-08T10:30:00Z")));
        Accepted(await author.PushOneAsync(SelfApproval(_session, a)));
        Accepted(await _admin.PushOneAsync(SelfApproval(_session, _adminUid, at: "2026-11-08T11:10:00Z")));

        // A physicist can't turn self-approval on itself.
        Forbidden(await author.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", ReviewWrites.ReviewerRuleKey),
            Row(("Value", ReviewWrites.PeerReview)), _ruleSeq, Clock.At(30))));
    }

    [Fact]
    public async Task A_trainees_session_is_never_self_approved()
    {
        await SetUpAsync();
        var (super, s) = await PhysicistAsync("super");
        var trainee = NewUid();
        Accepted(await _admin.PushOneAsync(User(trainee, "trainee", AccessLevel.Trainee)));
        await SetRuleAsync(ReviewWrites.SelfApproval);
        // A trainee's request (pushed here by the administrator, who writes any review row), then its decision by the supervisor.
        var request = await _admin.PushOneAsync(Review(_session, trainee, s, supervised: 1));
        Accepted(request);
        Accepted(await super.PushOneAsync(Review(_session, trainee, s, ReviewWrites.Returned, request.Uid, decided: "2026-11-08T10:30:00Z", supervised: 1)));
        Forbidden(await super.PushOneAsync(SelfApproval(_session, s)));   // the session was a trainee's

        // A session the trainee started, before its supervised request arrives.
        var started = NewUid();
        Accepted(await _admin.PushOneAsync(TestSession(started, _unit, "Complete", createdBy: trainee)));
        Forbidden(await super.PushOneAsync(SelfApproval(started, s)));
        var own = NewUid();
        Accepted(await _admin.PushOneAsync(TestSession(own, _unit, "Complete", createdBy: s)));
        Accepted(await super.PushOneAsync(SelfApproval(own, s)));
    }

    [Fact]
    public async Task Under_senior_reviewers_only_marked_accounts_are_asked_and_decide()
    {
        await SetUpAsync();
        var (author, a) = await PhysicistAsync("author");
        var (peer, p) = await PhysicistAsync("peer");
        var (senior, sr) = await PhysicistAsync("senior", senior: true);
        await SetRuleAsync(ReviewWrites.SeniorReviewers);

        Forbidden(await author.PushOneAsync(Review(_session, a, p)));   // not a senior reviewer
        var request = await author.PushOneAsync(Review(_session, a, sr));
        Accepted(request);

        await MarkAsync(sr, "senior", senior: false);   // unmarked while the review waits
        Forbidden(await senior.PushOneAsync(Review(_session, a, sr, ReviewWrites.Approved, request.Uid, decided: "2026-11-08T10:30:00Z")));
        await MarkAsync(sr, "senior", senior: true);
        Accepted(await senior.PushOneAsync(Review(_session, a, sr, ReviewWrites.Approved, request.Uid, decided: "2026-11-08T10:30:00Z")));

        // Peer review again: anyone else is asked.
        await SetRuleAsync(ReviewWrites.PeerReview);
        Accepted(await author.PushOneAsync(Review(_session, a, p, requested: "2026-11-08T11:00:00Z")));

        // A physicist can't mark itself as a senior reviewer.
        var own = User(p, "peer", AccessLevel.Physicist) with { BaseSeq = Store.Find(p)!.Seq, ChangedAt = Clock.At(40) };
        own.Row![ReviewWrites.SeniorReviewerColumn] = 1;
        Forbidden(await peer.PushOneAsync(own));
    }

    [Fact]
    public void A_trainees_review_goes_to_its_supervisor_whatever_the_senior_rule()
    {
        JsonObject Row(string by, string to, string state, string? request, int supervised) => new()
        {
            ["SessionID"] = Link("s1"), ["State"] = state, ["RequestedByUserID"] = Link(by), ["RequestedToUserID"] = Link(to),
            ["RequestedDate"] = "2026-11-08T10:00:00Z", ["DecidedDate"] = state == ReviewWrites.Requested ? null : "2026-11-08T10:30:00Z",
            ["Supervised"] = (long)supervised, ["RequestID"] = request is null ? null : Link(request)
        };

        var now = Clock.Default;
        Func<string, bool> noneSenior = _ => false;
        Assert.Null(ReviewWrites.Problem(Row("trainee", "super", ReviewWrites.Requested, null, 1), "trainee", [], now, ReviewWrites.SeniorReviewers, noneSenior));
        Assert.NotNull(ReviewWrites.Problem(Row("author", "super", ReviewWrites.Requested, null, 0), "author", [], now, ReviewWrites.SeniorReviewers, noneSenior));
        var rows = new List<(string, JsonObject)> { ("r1", Row("trainee", "super", ReviewWrites.Requested, null, 1)) };
        Assert.Null(ReviewWrites.Problem(Row("trainee", "super", ReviewWrites.Approved, "r1", 1), "super", rows, now, ReviewWrites.SeniorReviewers, noneSenior));
        Assert.Equal(ReviewWrites.PeerReview, ReviewWrites.NormalRule(null));
        Assert.Equal(ReviewWrites.PeerReview, ReviewWrites.NormalRule("nonsense"));
        Assert.Contains(ReviewWrites.ReviewerRuleKey, AdministratorTables.SettingKeys.ToArray());
        Assert.Equal(PushLevel.AdministratorOnly, SyncSchema.Find("Users")!.Column(ReviewWrites.SeniorReviewerColumn)!.Push);
    }
}
