using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// D326: the sync service applies the synced reviewer rule (<see cref="ReviewWrites.ReviewerRuleKey"/>) to pushed review
/// rows as the desktop does, from its own records, never from the row: a self-approval only under Self-approval, by the session's
/// creator, on a Complete unsigned session no trainee started or asked about; under Senior reviewers requests and decisions only
/// with active physicists or administrators marked <see cref="ReviewWrites.SeniorReviewerColumn"/>; Supervised only on a trainee's
/// request of its supervisor. Only an administrator changes the rule, the mark or a session's creator.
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

    /// <summary>An account of <paramref name="level"/> and its synced user record (marked senior, supervised when asked).</summary>
    private async Task<(SyncDriver Driver, string Uid)> AccountAsync(string name, string level = AccessLevel.Physicist, bool senior = false,
        string? supervisor = null)
    {
        _s.AddAccount(name, level);
        var uid = NewUid();
        var user = User(uid, name, level);
        user.Row![ReviewWrites.SeniorReviewerColumn] = senior ? 1 : 0;
        if (supervisor is not null) user.Row![TraineeWrites.SupervisorColumn] = Link(supervisor);
        Accepted(await _admin.PushOneAsync(user));
        return (new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC")), uid);
    }

    /// <summary>The administrator changes a synced user record (unmarked unless <paramref name="change"/> marks it).</summary>
    private async Task ChangeUserAsync(string uid, string name, string level, Action<JsonObject> change)
    {
        var user = User(uid, name, level) with { BaseSeq = Store.Find(uid)!.Seq, ChangedAt = Clock.At(++_minute) };
        user.Row![ReviewWrites.SeniorReviewerColumn] = 0;
        change(user.Row!);
        Accepted(await _admin.PushOneAsync(user));
    }

    /// <summary>A test session started by <paramref name="creator"/>, pushed by the administrator.</summary>
    private async Task<string> SessionOfAsync(string? creator, string status = "Complete", string? signed = null)
    {
        var uid = NewUid();
        Accepted(await _admin.PushOneAsync(TestSession(uid, _unit, status, signed, createdBy: creator)));
        return uid;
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
        var (author, a) = await AccountAsync("author");
        var (peer, p) = await AccountAsync("peer");
        var session = await SessionOfAsync(a);
        var adminSession = await SessionOfAsync(_adminUid);

        Forbidden(await author.PushOneAsync(SelfApproval(session, a)));   // Peer review (never set)
        await SetRuleAsync(ReviewWrites.PeerReview);
        Forbidden(await author.PushOneAsync(SelfApproval(session, a)));
        Forbidden(await _admin.PushOneAsync(SelfApproval(adminSession, _adminUid)));   // an administrator's own too

        await SetRuleAsync(ReviewWrites.SelfApproval);
        Forbidden(await author.PushOneAsync(SelfApproval(session, p)));            // in another's name
        Forbidden(await author.PushOneAsync(SelfApproval(session, a, supervised: 1)));
        Forbidden(await author.PushOneAsync(SelfApproval(session, a, at: "2099-01-01T00:00:00Z")));
        var request = await author.PushOneAsync(Review(session, a, p));
        Accepted(request);
        Forbidden(await author.PushOneAsync(SelfApproval(session, a)));            // a review waits
        Accepted(await peer.PushOneAsync(Review(session, a, p, ReviewWrites.Returned, request.Uid, decided: "2026-11-08T10:30:00Z")));
        Accepted(await author.PushOneAsync(SelfApproval(session, a)));
        Accepted(await _admin.PushOneAsync(SelfApproval(adminSession, _adminUid, at: "2026-11-08T11:10:00Z")));

        // A physicist can't change the rule itself.
        Forbidden(await author.PushOneAsync(Up("AppSettings", SyncUid.Deterministic("AppSettings", ReviewWrites.ReviewerRuleKey),
            Row(("Value", ReviewWrites.PeerReview)), _ruleSeq, Clock.At(30))));
    }

    [Fact]
    public async Task Self_approval_only_on_own_complete_unsigned_session()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (_, p) = await AccountAsync("peer");
        await SetRuleAsync(ReviewWrites.SelfApproval);

        Forbidden(await author.PushOneAsync(SelfApproval(await SessionOfAsync(p), a)));          // another's test
        Forbidden(await author.PushOneAsync(SelfApproval(await SessionOfAsync(null), a)));       // nobody's
        Forbidden(await author.PushOneAsync(SelfApproval(await SessionOfAsync(a, "Draft"), a)));
        Forbidden(await author.PushOneAsync(SelfApproval(await SessionOfAsync(a, "Complete", "2026-11-08"), a)));
        Accepted(await author.PushOneAsync(SelfApproval(await SessionOfAsync(a), a)));
    }

    [Fact]
    public async Task A_trainees_session_is_never_self_approved()
    {
        await SetUpAsync();
        var (super, s) = await AccountAsync("super");
        var (trainee, t) = await AccountAsync("trainee", AccessLevel.Trainee, supervisor: s);
        await SetRuleAsync(ReviewWrites.SelfApproval);

        // The trainee's session: its supervisor decides the request, and never approves it itself.
        var asked = await SessionOfAsync(t);
        Forbidden(await super.PushOneAsync(SelfApproval(asked, s)));
        var request = await trainee.PushOneAsync(Review(asked, t, s, supervised: 1));
        Accepted(request);
        Accepted(await super.PushOneAsync(Review(asked, t, s, ReviewWrites.Returned, request.Uid, decided: "2026-11-08T10:30:00Z", supervised: 1)));
        Forbidden(await super.PushOneAsync(SelfApproval(asked, s)));
        Accepted(await super.PushOneAsync(SelfApproval(await SessionOfAsync(s), s)));
    }

    [Fact]
    public async Task Physicist_cannot_reassign_trainee_session_to_self_approve()
    {
        await SetUpAsync();
        var (super, s) = await AccountAsync("super");
        var (_, t) = await AccountAsync("trainee", AccessLevel.Trainee, supervisor: s);
        await SetRuleAsync(ReviewWrites.SelfApproval);
        var session = NewUid();
        var pushed = await _admin.PushOneAsync(TestSession(session, _unit, "Complete", createdBy: t));
        Accepted(pushed);

        Forbidden(await super.PushOneAsync(TestSession(session, _unit, "Complete", baseSeq: pushed.Seq, at: Clock.At(5), createdBy: s)));
        Forbidden(await super.PushOneAsync(TestSession(session, _unit, "Complete", baseSeq: pushed.Seq, at: Clock.At(5), createdBy: null)));
        Accepted(await super.PushOneAsync(TestSession(session, _unit, "Complete", baseSeq: pushed.Seq, at: Clock.At(5), notes: "checked", createdBy: t)));
        Forbidden(await super.PushOneAsync(SelfApproval(session, s)));
    }

    [Fact]
    public async Task Physicist_cannot_mark_own_request_supervised_to_skip_senior_rule()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (peer, p) = await AccountAsync("peer");
        var (trainee, t) = await AccountAsync("trainee", AccessLevel.Trainee, supervisor: p);
        await SetRuleAsync(ReviewWrites.SeniorReviewers);

        Forbidden(await author.PushOneAsync(Review(_session, a, p, supervised: 1)));   // not a trainee
        Forbidden(await author.PushOneAsync(Review(_session, a, p)));
        // A trainee's request of its (not senior) supervisor is Supervised, and the supervisor decides it.
        var own = await SessionOfAsync(t);
        Forbidden(await trainee.PushOneAsync(Review(own, t, a, supervised: 1)));  // not its supervisor
        var request = await trainee.PushOneAsync(Review(own, t, p, supervised: 1));
        Accepted(request);
        Accepted(await peer.PushOneAsync(Review(own, t, p, ReviewWrites.Approved, request.Uid, decided: "2026-11-08T10:30:00Z", supervised: 1)));
    }

    [Fact]
    public async Task Under_senior_reviewers_only_marked_accounts_are_asked_and_decide()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (peer, p) = await AccountAsync("peer");
        var (senior, sr) = await AccountAsync("senior", senior: true);
        await SetRuleAsync(ReviewWrites.SeniorReviewers);

        Forbidden(await author.PushOneAsync(Review(_session, a, p)));   // not a senior reviewer
        var request = await author.PushOneAsync(Review(_session, a, sr));
        Accepted(request);

        await ChangeUserAsync(sr, "senior", AccessLevel.Physicist, _ => { });   // unmarked while the review waits
        Forbidden(await senior.PushOneAsync(Review(_session, a, sr, ReviewWrites.Approved, request.Uid, decided: "2026-11-08T10:30:00Z")));
        await ChangeUserAsync(sr, "senior", AccessLevel.Physicist, row => row[ReviewWrites.SeniorReviewerColumn] = 1);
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
    public async Task Unmarked_admin_cannot_decide_under_senior_rule()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var request = await author.PushOneAsync(Review(_session, a, _adminUid));   // Peer review: the administrator is asked
        Accepted(request);
        await SetRuleAsync(ReviewWrites.SeniorReviewers);
        Forbidden(await _admin.PushOneAsync(Review(_session, a, _adminUid, ReviewWrites.Approved, request.Uid, decided: "2026-11-08T10:30:00Z")));
        await ChangeUserAsync(_adminUid, "admin", AccessLevel.Administrator, row => row[ReviewWrites.SeniorReviewerColumn] = 1);
        Accepted(await _admin.PushOneAsync(Review(_session, a, _adminUid, ReviewWrites.Approved, request.Uid, decided: "2026-11-08T10:30:00Z")));
    }

    [Fact]
    public async Task Senior_flag_on_non_physicist_does_not_count()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (_, c) = await AccountAsync("client", AccessLevel.Client, senior: true);
        var (_, t) = await AccountAsync("trainee", AccessLevel.Trainee, senior: true);
        var (_, gone) = await AccountAsync("suspended", senior: true);
        var (_, ended) = await AccountAsync("ended", senior: true);
        var (_, active) = await AccountAsync("active", senior: true);
        await ChangeUserAsync(gone, "suspended", AccessLevel.Physicist, row =>
        {
            row[ReviewWrites.SeniorReviewerColumn] = 1;
            row["SuspendedDate"] = "2026-11-01T00:00:00Z";
        });
        await ChangeUserAsync(ended, "ended", AccessLevel.Physicist, row =>
        {
            row[ReviewWrites.SeniorReviewerColumn] = 1;
            row["ActiveUntil"] = "2026-10-01";
        });
        await SetRuleAsync(ReviewWrites.SeniorReviewers);

        foreach (var other in new[] { c, t, gone, ended }) Forbidden(await author.PushOneAsync(Review(_session, a, other)));
        Accepted(await author.PushOneAsync(Review(_session, a, active)));
    }

    [Fact]
    public async Task Own_profile_edit_accepted_when_stored_user_predates_senior_column()
    {
        await SetUpAsync();
        _s.AddAccount("old", AccessLevel.Physicist);
        var uid = NewUid();
        Accepted(await _admin.PushOneAsync(User(uid, "old", AccessLevel.Physicist)));   // no SeniorReviewer key: an older installation
        var old = new SyncDriver(_s, await _s.SignInAsync("old", device: "old PC"));

        var edit = User(uid, "old", AccessLevel.Physicist) with { BaseSeq = Store.Find(uid)!.Seq, ChangedAt = Clock.At(5) };
        edit.Row!["Phone"] = "555-0100";
        edit.Row![ReviewWrites.SeniorReviewerColumn] = 0;   // a new installation sends the column's default
        Accepted(await old.PushOneAsync(edit));

        var mark = User(uid, "old", AccessLevel.Physicist) with { BaseSeq = Store.Find(uid)!.Seq, ChangedAt = Clock.At(6) };
        mark.Row![ReviewWrites.SeniorReviewerColumn] = 1;
        Forbidden(await old.PushOneAsync(mark));
    }

    [Fact]
    public async Task Author_cannot_decide_review_of_own_session()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (peer, p) = await AccountAsync("peer");
        var (_, o) = await AccountAsync("other");
        var session = await SessionOfAsync(a);

        // Another physicist asks the author about the author's own test: refused, and the author doesn't decide one either.
        Forbidden(await peer.PushOneAsync(Review(session, p, a)));
        Assert.NotNull(ReviewWrites.Problem(Review(session, p, a, ReviewWrites.Approved, "r1", decided: "2026-11-08T10:30:00Z").Row!, a,
            [("r1", Review(session, p, a).Row!)], DateTimeOffset.Parse("2026-11-08T12:00:00Z"), new ReviewFacts { Session = new ReviewSession(a, "Complete", false, false) }));

        var others = await SessionOfAsync(o);
        var fair = await peer.PushOneAsync(Review(others, p, a));
        Accepted(fair);
        Accepted(await author.PushOneAsync(Review(others, p, a, ReviewWrites.Approved, fair.Uid, decided: "2026-11-08T10:30:00Z")));
    }

    [Fact]
    public async Task Trainee_cannot_request_review_of_others_session()
    {
        await SetUpAsync();
        var (_, s) = await AccountAsync("super");
        var (trainee, t) = await AccountAsync("trainee", AccessLevel.Trainee, supervisor: s);

        Forbidden(await trainee.PushOneAsync(Review(await SessionOfAsync(s), t, s, supervised: 1)));
        Forbidden(await trainee.PushOneAsync(Review(_session, t, s, supervised: 1)));      // nobody's
        Accepted(await trainee.PushOneAsync(Review(await SessionOfAsync(t), t, s, supervised: 1)));
    }

    [Fact]
    public async Task Admin_cannot_forge_request_by_other_account()
    {
        await SetUpAsync();
        var (_, a) = await AccountAsync("author");
        var (_, p) = await AccountAsync("peer");

        Forbidden(await _admin.PushOneAsync(Review(_session, a, p)));             // in another's name
        Forbidden(await _admin.PushOneAsync(Review(_session, _adminUid, _adminUid)));
        Accepted(await _admin.PushOneAsync(Review(_session, _adminUid, p)));
    }

    [Fact]
    public void Own_profile_cannot_add_missing_access_level()
    {
        // A stored Users record without the AccessLevel key: its owner may not fill it in, even with 0 (Administrator in the
        // app's numbering), while a later-added column's default is still accepted.
        var table = SyncSchema.Find("Users")!;
        var uid = NewUid();
        var account = new Account("old", "old", "hash", AccessLevel.Physicist, false, false, uid);
        JsonObject Payload(Action<JsonObject> change)
        {
            var row = new JsonObject { ["Username"] = "old", ["AccessLevel"] = 1L, ["FirstName"] = "old" };
            change(row);
            return SyncPayload.Compose(table, row, null);
        }

        var before = Payload(r => r.Remove("AccessLevel"));
        var stored = new StoredRow("Users", uid, 1, null, null, uid, null, null, false, false, null, "h", before.ToJsonString(),
            Clock.Default, Clock.Default, "admin", "device");
        Assert.False(AccessRules.CanUpsert(account, table, uid, Payload(r => r["AccessLevel"] = 0L), stored, before));
        Assert.True(AccessRules.CanUpsert(account, table, uid, Payload(r =>
        {
            r.Remove("AccessLevel");
            r[ReviewWrites.SeniorReviewerColumn] = 0L;
        }), stored, before));
    }

    [Fact]
    public async Task Physicist_cannot_delete_trainee_session()
    {
        await SetUpAsync();
        var (super, s) = await AccountAsync("super");
        var (trainee, t) = await AccountAsync("trainee", AccessLevel.Trainee, supervisor: s);

        var started = await SessionOfAsync(t);
        Forbidden(await super.PushOneAsync(Del("TestSessions", started, Store.Find(started)!.Seq, at: Clock.At(50))));
        Assert.False(Store.Find(started)!.Deleted);

        var plain = await SessionOfAsync(s);
        Accepted(await super.PushOneAsync(Del("TestSessions", plain, Store.Find(plain)!.Seq, at: Clock.At(51))));
        Accepted(await _admin.PushOneAsync(Del("TestSessions", started, Store.Find(started)!.Seq, at: Clock.At(52))));
    }

    [Fact]
    public async Task Suspended_senior_cannot_decide()
    {
        await SetUpAsync();
        var (author, a) = await AccountAsync("author");
        var (senior, sr) = await AccountAsync("senior", senior: true);
        await SetRuleAsync(ReviewWrites.SeniorReviewers);
        var request = await author.PushOneAsync(Review(_session, a, sr));
        Accepted(request);

        await ChangeUserAsync(sr, "senior", AccessLevel.Physicist, row =>
        {
            row[ReviewWrites.SeniorReviewerColumn] = 1;
            row["SuspendedDate"] = "2026-11-01T00:00:00Z";
        });
        await Assert.ThrowsAsync<HttpRequestException>(() => senior.PushOneAsync(Review(_session, a, sr, ReviewWrites.Approved, request.Uid, decided: "2026-11-08T10:30:00Z")));
        Assert.Single(Store.ReadAfter(0, 10000, null), r => r.Table == ReviewWrites.Table && !r.Deleted);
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
        var facts = new ReviewFacts
        {
            ReviewerRule = ReviewWrites.SeniorReviewers,
            IsTrainee = uid => uid == "trainee",
            SupervisorOf = uid => uid == "trainee" ? "super" : null,
            Session = new ReviewSession("trainee", "Complete", false, true)
        };
        Assert.Null(ReviewWrites.Problem(Row("trainee", "super", ReviewWrites.Requested, null, 1), "trainee", [], now, facts));
        Assert.NotNull(ReviewWrites.Problem(Row("author", "super", ReviewWrites.Requested, null, 1), "author", [], now, facts));   // not a trainee
        Assert.NotNull(ReviewWrites.Problem(Row("author", "super", ReviewWrites.Requested, null, 0), "author", [], now, facts));
        var rows = new List<(string, JsonObject)> { ("r1", Row("trainee", "super", ReviewWrites.Requested, null, 1)) };
        Assert.Null(ReviewWrites.Problem(Row("trainee", "super", ReviewWrites.Approved, "r1", 1), "super", rows, now, facts));
        // The flag alone never skips the senior rule: the asker must be a trainee account.
        var forged = new List<(string, JsonObject)> { ("r2", Row("author", "super", ReviewWrites.Requested, null, 1)) };
        Assert.NotNull(ReviewWrites.Problem(Row("author", "super", ReviewWrites.Approved, "r2", 1), "super", forged, now, facts));
        Assert.Equal(ReviewWrites.PeerReview, ReviewWrites.NormalRule(null));
        Assert.Equal(ReviewWrites.PeerReview, ReviewWrites.NormalRule("nonsense"));
        Assert.Contains(ReviewWrites.ReviewerRuleKey, AdministratorTables.SettingKeys.ToArray());
        Assert.Equal(PushLevel.AdministratorOnly, SyncSchema.Find("Users")!.Column(ReviewWrites.SeniorReviewerColumn)!.Push);
    }
}
