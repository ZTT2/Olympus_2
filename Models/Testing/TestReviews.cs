using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services.Sync;

namespace Olympus_2.Models.Testing;

/// <summary>The practice-wide "Peer review before signing" setting (D306): which completed test sessions need a review.</summary>
public enum PeerReviewRule
{
    /// <summary>No test needs a review (a trainee's test always does).</summary>
    Off,

    /// <summary>A test with a failed item (overall result Fail) needs a review.</summary>
    FailedTests,

    /// <summary>Every test needs a review.</summary>
    AllTests
}

/// <summary>
/// The practice-wide reviewer rule "Who reviews" (D326), beside <see cref="PeerReviewRule"/>: who may approve a test that
/// needs a review. A trainee's test always goes to its supervisor, whatever the rule.
/// </summary>
public enum ReviewerRule
{
    /// <summary>Any other physicist reviews; nobody reviews their own test (the default).</summary>
    PeerReview,

    /// <summary>The author may also approve its own test (a solo practice); the approval shows as Self-approved.</summary>
    SelfApproval,

    /// <summary>Only accounts an administrator marked as senior reviewers (<see cref="User.SeniorReviewer"/>) review.</summary>
    SeniorReviewers
}

/// <summary>
/// One row of a test session's peer review (D306): a request (State Requested) or a decision (Approved or Returned, with a
/// comment, naming its request: <see cref="RequestId"/>). The newest row of a session counts. <see cref="ContentHash"/> is the
/// session's content hash (<see cref="ReviewContent"/>) when the row was made, so an approval is of that content only.
/// <see cref="Supervised"/> marks a trainee's test. Dates are stored in UTC and read as local time.
/// </summary>
public sealed record TestReview(int Id, int SessionId, string? ContentHash, string State, string? Comment, int? RequestedById,
    int? RequestedToId, DateTime RequestedDate, DateTime? DecidedDate, bool Supervised)
{
    /// <summary>The request a decision decides (its row id), or null for a request.</summary>
    public int? RequestId { get; init; }

    /// <summary>The display name of who asked for the review (the test's author).</summary>
    public string RequestedByName { get; init; } = string.Empty;

    /// <summary>The display name of the reviewer.</summary>
    public string RequestedToName { get; init; } = string.Empty;

    public bool IsRequested => State == TestReviews.Requested;
    public bool IsApproved => State == TestReviews.Approved;
    public bool IsReturned => State == TestReviews.Returned;

    /// <summary>The author approved its own test under the reviewer rule Self-approval (D326): asked by and of itself, no request.</summary>
    public bool IsSelfApproved => IsApproved && RequestId is null && RequestedById is not null && RequestedById == RequestedToId;

    /// <summary>When it was decided, or asked for while still waiting.</summary>
    public DateTime When => DecidedDate ?? RequestedDate;
}

/// <summary>A session's review as the sign check needs it: the newest row (null: never asked) and whether a trainee tested it.</summary>
public sealed record ReviewStanding(TestReview? Latest, bool Supervised)
{
    public static readonly ReviewStanding None = new(null, false);

    /// <summary>The trainee who tested a supervised session (who asked for its review), or null.</summary>
    public string? TestedBy { get; init; }

    /// <summary>The session's content hash now (<see cref="ReviewContent"/>): an approval counts only while it is the same.</summary>
    public string? CurrentHash { get; init; }

    /// <summary>The account asked for the newest review has worked on the test since (it took the draft over, Q69), so it can't decide it.</summary>
    public bool ReviewerWorkedOn { get; init; }

    /// <summary>A review waits for an account that may still decide it; without one, another physicist can be asked.</summary>
    public bool IsWaiting => Latest is { IsRequested: true } && !ReviewerWorkedOn;
}

/// <summary>A review waiting for the signed-in account (the Dashboard's Reviews for me): the test session, its unit and who asked.</summary>
public sealed record ReviewRequest(int SessionId, int UnitId, int? SiteId, string UnitLabel, string? SiteName, DateTime TestDate,
    string RequestedByName, DateTime RequestedDate, bool Supervised)
{
    /// <summary>The row's second line: "Cedar Ridge · 12/1/2026 · asked by Sam Lee (trainee)".</summary>
    public string Detail => string.Join(" · ", new[]
    {
        SiteName, TestDate.ToString("d", CultureInfo.CurrentCulture), $"asked by {RequestedByName}{(Supervised ? " (trainee)" : string.Empty)}"
    }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>
/// Peer review of completed test sessions (D306): the practice setting, requests, decisions, and the check that gates signing.
/// Rows are append-only (<c>TestReviews</c>, synced group C). A review is asked of another physicist (never yourself); only
/// that reviewer approves or returns it; a session that needs one is signed only with an approval of its current version.
/// A supervised trainee's completed session is asked of its supervisor automatically (<see cref="RequestForTrainee"/>).
/// The reviewer rule "Who reviews" (<see cref="ReviewerRule"/>, D326) also lets the author approve its own test
/// (<see cref="SelfApprove"/>) or keeps reviews to senior reviewers; the sync service applies the same rule (<see cref="ReviewWrites"/>).
/// </summary>
public static class TestReviews
{
    public const string Requested = "Requested";
    public const string Approved = "Approved";
    public const string Returned = "Returned";

    /// <summary>The synced <c>AppSettings</c> key of the practice setting (administrator-only, D306).</summary>
    public const string RuleKey = "PeerReviewRequired";

    public const string SelfReviewMessage = "You can't review your own test. Ask another physicist.";

    /// <summary>Q69: the account started the test, held its draft at some time, or is named on it now.</summary>
    public const string HolderReviewMessage = "This physicist worked on the test, so they can't review it. Ask another physicist.";
    public const string NotReviewerMessage = "This review was asked of another physicist.";
    public const string NothingWaitingMessage = "No review is waiting for this test.";
    public const string ReturnNeedsCommentMessage = "Say what the author should look at.";

    /// <summary>The synced <c>AppSettings</c> key of the reviewer rule "Who reviews" (administrator-only, D326).</summary>
    public const string ReviewerRuleKey = ReviewWrites.ReviewerRuleKey;

    public const string SelfApprovalOffMessage =
        "Who reviews is not Self-approval, so you can't approve your own test. Use Request Review… to ask another physicist.";
    public const string TraineeSelfApprovalMessage = "A trainee's test is never self-approved. Its supervisor reviews it.";
    public const string TraineeOthersTestMessage = "A trainee asks for a review only of a test they started.";
    public const string NotAuthorSelfApprovalMessage = "Only the physicist who started this test can approve it themselves. Use Request Review… to ask for a review.";
    public const string NotSeniorReviewerMessage =
        "Who reviews is Senior reviewers: only an account an administrator marked as a senior reviewer reviews tests.";
    public const string NoOtherSeniorReviewerMessage =
        "Who reviews is Senior reviewers, and no other account is a senior reviewer. Ask an administrator to mark another senior reviewer in User Accounts.";
    public const string ReviewerDeniedMessage = "That account can't approve peer reviews. Choose another reviewer.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestReviews (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SessionID  INTEGER NOT NULL,
                                   ContentHash  TEXT,
                                   State  TEXT NOT NULL,
                                   Comment  TEXT,
                                   RequestedByUserID  INTEGER,
                                   RequestedToUserID  INTEGER,
                                   RequestedDate  TEXT NOT NULL,
                                   DecidedDate  TEXT,
                                   Supervised  INTEGER NOT NULL DEFAULT 0,
                                   RequestID  INTEGER);
                               CREATE INDEX IF NOT EXISTS IX_TestReviews_Session ON TestReviews(SessionID);
                               CREATE INDEX IF NOT EXISTS IX_TestReviews_Reviewer ON TestReviews(RequestedToUserID, State);
                               """);
        Db.EnsureColumns(connection, "TestReviews", ("ContentHash", "TEXT"), ("RequestID", "INTEGER"));
    }

    // ------------------------------------------------------------------ the practice setting

    /// <summary>The stored text of each rule.</summary>
    public static string Text(PeerReviewRule rule) => rule switch
    {
        PeerReviewRule.FailedTests => "Failed",
        PeerReviewRule.AllTests => "All",
        _ => "Off"
    };

    /// <summary>A stored text as a rule; anything unknown (or nothing) is Off.</summary>
    public static PeerReviewRule Parse(string? stored) => stored?.Trim() switch
    {
        "Failed" => PeerReviewRule.FailedTests,
        "All" => PeerReviewRule.AllTests,
        _ => PeerReviewRule.Off
    };

    /// <summary>The practice setting; Off while <c>AppSettings</c> does not exist yet.</summary>
    public static PeerReviewRule ReadRule() => Parse(AppSettings.Get(RuleKey));

    private static PeerReviewRule RuleIn(SqliteTransaction transaction)
    {
        try
        {
            return Parse(AppSettings.Get(transaction, RuleKey));
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return PeerReviewRule.Off;
        }
    }

    /// <summary>Saves the practice setting (administrators only, audited). It syncs to every installation of the practice.</summary>
    public static void SaveRule(PeerReviewRule rule)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change whether tests need a peer review.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = RuleIn(transaction);
        if (before == rule) return;
        AppSettings.Set(transaction, RuleKey, Text(rule));
        AuditTrail.Record(transaction, "Setting", RuleKey, AuditTrail.Changed, RuleKey, Text(before), Text(rule));
        transaction.Commit();
    }

    /// <summary>True when the rule asks for a review of a completed test with this overall result.</summary>
    public static bool IsRequired(PeerReviewRule rule, string? overallResult) => rule switch
    {
        PeerReviewRule.AllTests => true,
        PeerReviewRule.FailedTests => overallResult == TestStatus.Fail,
        _ => false
    };

    // ------------------------------------------------------------------ the reviewer rule (D326)

    /// <summary>The stored text of each reviewer rule (<see cref="ReviewWrites"/> reads the same texts on the sync service).</summary>
    public static string Text(ReviewerRule rule) => rule switch
    {
        ReviewerRule.SelfApproval => ReviewWrites.SelfApproval,
        ReviewerRule.SeniorReviewers => ReviewWrites.SeniorReviewers,
        _ => ReviewWrites.PeerReview
    };

    /// <summary>A stored text as a reviewer rule; anything unknown (or nothing) is Peer review.</summary>
    public static ReviewerRule ParseReviewerRule(string? stored) => ReviewWrites.NormalRule(stored) switch
    {
        ReviewWrites.SelfApproval => ReviewerRule.SelfApproval,
        ReviewWrites.SeniorReviewers => ReviewerRule.SeniorReviewers,
        _ => ReviewerRule.PeerReview
    };

    /// <summary>The on-screen name of a reviewer rule (Admin › Practice › Peer Review › Who reviews, and the tooltips that name it).</summary>
    public static string Label(ReviewerRule rule) => rule switch
    {
        ReviewerRule.SelfApproval => "Self-approval",
        ReviewerRule.SeniorReviewers => "Senior reviewers",
        _ => "Peer review"
    };

    /// <summary>The practice's reviewer rule; Peer review while <c>AppSettings</c> does not exist yet.</summary>
    public static ReviewerRule ReadReviewerRule() => ParseReviewerRule(AppSettings.Get(ReviewerRuleKey));

    private static ReviewerRule ReviewerRuleIn(SqliteTransaction transaction)
    {
        try
        {
            return ParseReviewerRule(AppSettings.Get(transaction, ReviewerRuleKey));
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return ReviewerRule.PeerReview;
        }
    }

    /// <summary>Saves the reviewer rule (administrators only, audited). It syncs to every installation of the practice.</summary>
    public static void SaveReviewerRule(ReviewerRule rule)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change who reviews tests.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = ReviewerRuleIn(transaction);
        if (before == rule) return;
        AppSettings.Set(transaction, ReviewerRuleKey, Text(rule));
        AuditTrail.Record(transaction, "Setting", ReviewerRuleKey, AuditTrail.Changed, ReviewerRuleKey, Label(before), Label(rule));
        transaction.Commit();
    }

    /// <summary>True when the account is marked as a senior reviewer, may sign tests and is active: not suspended, not past its last day (read in the transaction).</summary>
    private static bool IsSeniorReviewer(SqliteTransaction transaction, int? userId) =>
        userId is not null && Db.ScalarLong(transaction,
            "SELECT COUNT(*) FROM Users WHERE ID = $id AND SeniorReviewer = 1 AND AccessLevel IN ($admin, $physicist) AND SuspendedDate IS NULL"
            + " AND (ActiveUntil IS NULL OR ActiveUntil = '' OR ActiveUntil >= $today)",
            ("$id", userId), ("$admin", AccessLevels.Administrator), ("$physicist", AccessLevels.Physicist),
            ("$today", DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))) > 0;

    /// <summary>True when the account is a trainee (read in the transaction).</summary>
    internal static bool IsTraineeAccount(SqliteTransaction transaction, int? userId) =>
        userId is not null && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Users WHERE ID = $id AND AccessLevel = $trainee",
            ("$id", userId), ("$trainee", AccessLevels.Trainee)) > 0;

    /// <summary>True when a trainee started the session or asked for one of its reviews (read in the transaction).</summary>
    private static bool TraineeTouched(SqliteTransaction transaction, int sessionId) =>
        IsTraineeAccount(transaction, TestManager.CreatorOf(transaction, sessionId))
        || Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestReviews r JOIN Users u ON u.ID = r.RequestedByUserID WHERE r.SessionID = $s AND u.AccessLevel = $trainee",
            ("$s", sessionId), ("$trainee", AccessLevels.Trainee)) > 0;

    /// <summary>
    /// The accounts the author may ask for a review under <paramref name="rule"/> (Request Review…): every other account that
    /// may sign tests, only the senior reviewers under Senior reviewers. A trainee asks its supervisor only.
    /// </summary>
    public static List<User> Reviewers(ReviewerRule rule, User author, IEnumerable<User> accounts) =>
        accounts.Where(u => u.CanUsePhysicistApplications && u.UserId is not null && u.UserId != author.UserId
                            && (author.IsTrainee
                                ? u.UserId == author.SupervisorId
                                : (rule != ReviewerRule.SeniorReviewers || u.IsSeniorReviewer) && Permissions.Has(u, Permission.ReviewTests)))
            .ToList();

    /// <summary>The reviewers for a stored test: never an account that started it, held its draft or is named on it (Q69).</summary>
    public static List<User> Reviewers(int sessionId, ReviewerRule rule, User author, IEnumerable<User> accounts)
    {
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        var workedOn = DraftHandover.WorkedOn(transaction, sessionId);
        return Reviewers(rule, author, accounts).Where(u => !workedOn.Contains(u.UserId!.Value)).ToList();
    }

    /// <summary>
    /// True when the signed-in <paramref name="author"/> may approve the stored session itself now (Request Review…'s Approve it
    /// myself): the rule Self-approval, the account that started it, never a trainee's test, no review waiting.
    /// </summary>
    public static bool CanSelfApprove(int sessionId, User author)
    {
        if (author.UserId is not { } me || author.IsTrainee || !author.CanUsePhysicistApplications) return false;
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        var standing = StandingOf(ForSession(transaction, sessionId));
        return CanSelfApprove(ReviewerRuleIn(transaction), author, standing) && !TraineeTouched(transaction, sessionId)
               && TestManager.CreatorOf(transaction, sessionId) == me;
    }

    /// <summary>True when the author may approve its own completed test under <paramref name="rule"/>: Self-approval, never a trainee's test.</summary>
    public static bool CanSelfApprove(ReviewerRule rule, User? author, ReviewStanding standing) =>
        rule == ReviewerRule.SelfApproval && author is { IsTrainee: false, CanUsePhysicistApplications: true } && !standing.Supervised
        && standing.Latest is not { IsRequested: true };

    // ------------------------------------------------------------------ reading

    private const string Select = """
                                  SELECT r.ID, r.SessionID, r.ContentHash, r.State, r.Comment, r.RequestedByUserID, r.RequestedToUserID,
                                         r.RequestedDate, r.DecidedDate, r.Supervised, r.RequestID,
                                         COALESCE(NULLIF(TRIM(COALESCE(b.FirstName, '') || ' ' || COALESCE(b.LastName, '')), ''), b.Username),
                                         COALESCE(NULLIF(TRIM(COALESCE(t.FirstName, '') || ' ' || COALESCE(t.LastName, '')), ''), t.Username)
                                  FROM TestReviews r
                                  LEFT JOIN Users b ON b.ID = r.RequestedByUserID
                                  LEFT JOIN Users t ON t.ID = r.RequestedToUserID
                                  """;

    /// <summary>Newest first: the decision or request time, then the row id.</summary>
    private const string Newest = "ORDER BY COALESCE(r.DecidedDate, r.RequestedDate) DESC, r.ID DESC";

    /// <summary>
    /// Only rows dated no later than <see cref="ReviewWrites.FutureTolerance"/> from now count (the sync service refuses later
    /// ones): a row dated ahead would otherwise stay the newest of its session.
    /// </summary>
    private const string NotAhead = "COALESCE(r.DecidedDate, r.RequestedDate) <= $ahead";

    private static (string, object?) Ahead() => ("$ahead", ReviewWrites.Stamp(DateTime.UtcNow + ReviewWrites.FutureTolerance));

    private static TestReview Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2), r.Str(3) ?? Requested, r.Str(4), r.Int(5), r.Int(6),
            Local(r.Str(7)) ?? DateTime.MinValue, Local(r.Str(8)), r.Bool(9) == true)
        {
            RequestId = r.Int(10),
            RequestedByName = r.Str(11) ?? "(account deleted)",
            RequestedToName = r.Str(12) ?? "(account deleted)"
        };

    /// <summary>A stored review date (UTC) as local time.</summary>
    private static DateTime? Local(string? stored) => ReviewWrites.ParseUtc(stored)?.ToLocalTime();

    /// <summary>Every row of a session's review, newest first.</summary>
    public static List<TestReview> ForSession(int sessionId) =>
        Db.Query($"{Select} WHERE r.SessionID = $s AND {NotAhead} {Newest}", Read, ("$s", sessionId), Ahead());

    private static List<TestReview> ForSession(SqliteTransaction transaction, int sessionId) =>
        Db.Query(transaction, $"{Select} WHERE r.SessionID = $s AND {NotAhead} {Newest}", Read, ("$s", sessionId), Ahead());

    /// <summary>A session's standing from its rows (newest first).</summary>
    public static ReviewStanding StandingOf(IReadOnlyList<TestReview> rows)
    {
        if (rows.Count == 0) return ReviewStanding.None;
        var supervised = rows.FirstOrDefault(r => r.Supervised);
        return new ReviewStanding(rows[0], supervised is not null) { TestedBy = supervised?.RequestedByName };
    }

    /// <summary>The standing of one session, with its content hash now when its newest row is an approval.</summary>
    public static ReviewStanding Standing(int sessionId)
    {
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        return StandingIn(transaction, sessionId);
    }

    /// <summary>A read-only transaction: the review rows and the session they are checked against are read as one.</summary>
    private static SqliteTransaction Reading(SqliteConnection connection) => connection.BeginTransaction(deferred: true);

    private static ReviewStanding StandingIn(SqliteTransaction transaction, int sessionId) => WithFacts(transaction, StandingOf(ForSession(transaction, sessionId)));

    /// <summary>The standing of each session of a unit that has a review row (the Test Results tab).</summary>
    public static Dictionary<int, ReviewStanding> StandingsForUnit(int unitId)
    {
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        return Db.Query(transaction, $"{Select} JOIN TestSessions s ON s.ID = r.SessionID WHERE s.UnitID = $u AND {NotAhead} {Newest}", Read,
                ("$u", unitId), Ahead())
            .GroupBy(r => r.SessionId)
            .ToDictionary(g => g.Key, g => WithFacts(transaction, StandingOf(g.ToList())));
    }

    /// <summary>
    /// The standing with what its newest row needs: the session's content hash now for an approval (the sign check), and for a request
    /// whether the account asked has worked on the test since.
    /// </summary>
    private static ReviewStanding WithFacts(SqliteTransaction transaction, ReviewStanding standing) => standing.Latest switch
    {
        { IsApproved: true } approved => standing with { CurrentHash = ContentHash(transaction, approved.SessionId) },
        { IsRequested: true, RequestedToId: { } to } waiting => standing with { ReviewerWorkedOn = DraftHandover.WorkedOn(transaction, waiting.SessionId).Contains(to) },
        _ => standing
    };

    /// <summary>
    /// The session's content hash (<see cref="ReviewContent.Hash"/>) from its sync payload as this installation would send it, so it
    /// is the hash the sync service and every other installation compute. Null when the session has no row.
    /// </summary>
    internal static string? ContentHash(SqliteTransaction transaction, int sessionId)
    {
        var uid = Db.Query(transaction, $"SELECT {SyncSchema.UidColumn} FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", sessionId)).FirstOrDefault();
        if (uid is null || SyncSchema.Find("TestSessions") is not { } table) return null;
        return new SyncTranslator(transaction, GlobalConfig.assetsRoot).Read(table, uid) is { } payload ? ReviewContent.Hash(payload) : null;
    }

    /// <summary>
    /// The reviews waiting for <paramref name="userId"/>: sessions whose newest row is a request to that account, still Complete
    /// and unsigned, that the account has not worked on since. Oldest request first.
    /// </summary>
    public static List<ReviewRequest> ForReviewer(int userId)
    {
        using var connection = Db.Open();
        using var transaction = Reading(connection);
        return RequestsTo(transaction, userId).Where(r => !DraftHandover.WorkedOn(transaction, r.SessionId).Contains(userId)).ToList();
    }

    private static List<ReviewRequest> RequestsTo(SqliteTransaction transaction, int userId) =>
        Db.Query(transaction, $"""
                  {Select.Replace("FROM TestReviews r", ", s.UnitID, u.SiteID, u.Make, u.Model, u.Modality, si.SiteName, s.TestDate FROM TestReviews r", StringComparison.Ordinal)}
                  JOIN TestSessions s ON s.ID = r.SessionID
                  JOIN Units u ON u.ID = s.UnitID
                  LEFT JOIN Sites si ON si.ID = u.SiteID
                  WHERE r.RequestedToUserID = $me AND r.State = $requested AND s.Status = $complete AND s.SignedDate IS NULL AND {LiveRecords.Unit("u")}
                    AND r.ID = (SELECT x.ID FROM TestReviews x WHERE x.SessionID = r.SessionID AND COALESCE(x.DecidedDate, x.RequestedDate) <= $ahead
                                ORDER BY COALESCE(x.DecidedDate, x.RequestedDate) DESC, x.ID DESC LIMIT 1)
                  ORDER BY r.RequestedDate, r.ID
                  """, r =>
            {
                var review = Read(r);
                return new ReviewRequest(review.SessionId, r.Int(13) ?? 0, r.Int(14),
                    Units.MakeModelLabel(new Units { Make = r.Str(15), Model = r.Str(16), Modality = r.Str(17) }), r.Str(18),
                    r.Date(19) ?? DateTime.Today, review.RequestedByName, review.RequestedDate, review.Supervised);
            }, ("$me", userId), ("$requested", Requested), ("$complete", TestSession.Complete), Ahead());

    // ------------------------------------------------------------------ the sign check

    /// <summary>
    /// Why the session may not be signed yet because of its peer review, or null. A review is needed when a trainee tested it
    /// or the practice rule asks for one; it is then signed only with an approval of the content stored now (the approval's
    /// <see cref="TestReview.ContentHash"/> is the standing's <see cref="ReviewStanding.CurrentHash"/>). The first message names
    /// the reviewer rule <paramref name="reviewers"/> (D326).
    /// </summary>
    public static string? SignBlocker(PeerReviewRule rule, TestSession session, ReviewStanding standing, ReviewerRule reviewers = ReviewerRule.PeerReview)
    {
        if (!standing.Supervised && !IsRequired(rule, session.OverallResult)) return null;
        return standing.Latest switch
        {
            null when !standing.Supervised && reviewers == ReviewerRule.SelfApproval =>
                "This test needs an approval before it is signed. Use Request Review… to approve it yourself (Self-approval) or ask another physicist.",
            null when !standing.Supervised && reviewers == ReviewerRule.SeniorReviewers =>
                "This test needs a review by a senior reviewer before it is signed. Use Request Review… to ask one.",
            null => "This test needs a peer review before it is signed. Use Request Review… to ask another physicist.",
            { IsRequested: true } waiting when standing.ReviewerWorkedOn => $"{ReviewerWorkedOnText(waiting)} Use Request Review… to ask another physicist.",
            { IsRequested: true } waiting => $"This test is waiting for review by {waiting.RequestedToName}.",
            { IsReturned: true } returned => $"{returned.RequestedToName} returned this test with comments. Change it and request the review again.",
            { IsApproved: true } approved when approved.ContentHash is not null && approved.ContentHash == standing.CurrentHash => null,
            _ => "This test changed after it was approved. Request the review again."
        };
    }

    /// <summary>Why a waiting review is asked again: the physicist asked took the test over since (Q69).</summary>
    public static string ReviewerWorkedOnText(TestReview waiting) =>
        $"{waiting.RequestedToName} was asked to review this test and has worked on this test since, so they can't review it.";

    /// <summary>The sign check for a stored session (Sign All, the Test Results tab).</summary>
    public static string? SignBlocker(TestSession session) =>
        session.Id is { } id ? SignBlocker(ReadRule(), session, Standing(id), ReadReviewerRule()) : null;

    /// <summary>The sign check inside a write transaction (<see cref="TestManager.Sign"/>).</summary>
    internal static string? SignBlocker(SqliteTransaction transaction, TestSession session) =>
        session.Id is { } id ? SignBlocker(RuleIn(transaction), session, StandingIn(transaction, id), ReviewerRuleIn(transaction)) : null;

    /// <summary>True when a Request Review… would be offered: the session needs a review, and none is waiting or approved for it.</summary>
    public static bool NeedsRequest(PeerReviewRule rule, TestSession session, ReviewStanding standing) =>
        session is { IsComplete: true, IsSigned: false } && SignBlocker(rule, session, standing) is not null && !standing.IsWaiting;

    // ------------------------------------------------------------------ requests and decisions

    /// <summary>
    /// Asks <paramref name="reviewerId"/> to review a completed, unsigned test (Request Review…). Refused for yourself, for an
    /// account that may not sign, while a review waits for somebody who may still decide it (<see cref="ReviewStanding.IsWaiting"/>), and for a trainee asking anyone but its supervisor.
    /// </summary>
    public static void Request(int sessionId, int reviewerId, DateTime now)
    {
        ClientAccess.EnsureCanTest();
        if (GlobalConfig.currentUser is not { UserId: not null } requester) throw new UnauthorizedAccessException("Sign in to ask for a review.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (StandingIn(transaction, sessionId) is { IsWaiting: true, Latest: { } waiting })
            throw new InvalidOperationException($"This test is already waiting for review by {waiting.RequestedToName}.");
        RequestIn(transaction, sessionId, requester, reviewerId, now);
        transaction.Commit();
    }

    /// <summary>
    /// After a supervised trainee completes a test (<see cref="TestManager.SaveSession"/>, same transaction): asks its supervisor,
    /// unless a review is already waiting.
    /// </summary>
    internal static void RequestForTrainee(SqliteTransaction transaction, int sessionId, User trainee, DateTime now)
    {
        if (trainee.SupervisorId is not { } supervisor) throw new UnauthorizedAccessException(ClientAccess.UnsupervisedTraineeMessage);
        if (StandingOf(ForSession(transaction, sessionId)).Latest is { IsRequested: true }) return;
        RequestIn(transaction, sessionId, trainee, supervisor, now);
    }

    private static void RequestIn(SqliteTransaction transaction, int sessionId, User requester, int reviewerId, DateTime now)
    {
        if (reviewerId == requester.UserId) throw new InvalidOperationException(SelfReviewMessage);
        if (requester.IsTrainee && reviewerId != requester.SupervisorId)
            throw new UnauthorizedAccessException("A trainee's test is reviewed by its supervisor.");
        if (requester.IsTrainee && TestManager.CreatorOf(transaction, sessionId) != requester.UserId)
            throw new UnauthorizedAccessException(TraineeOthersTestMessage);
        var reviewer = Db.Query(transaction, "SELECT AccessLevel, Username, PermissionOverrides FROM Users WHERE ID = $id",
            r => (Level: r.Int(0), Name: r.Str(1), Overrides: r.Str(2)), ("$id", reviewerId)).FirstOrDefault();
        if (reviewer.Name is null || !AccessLevels.CanUsePhysicistApplications(reviewer.Level))
            throw new InvalidOperationException("Choose a physicist to review the test.");
        // ADM.16: a review is asked only of an account that may approve peer reviews (a trainee's supervisor always may).
        if (!requester.IsTrainee && !Permissions.Has(new User { AccessLevel = reviewer.Level, PermissionOverrides = reviewer.Overrides }, Permission.ReviewTests))
            throw new InvalidOperationException(ReviewerDeniedMessage);
        // Senior reviewers (D326): only a senior reviewer is asked; a trainee's test still goes to its supervisor.
        if (!requester.IsTrainee && ReviewerRuleIn(transaction) == ReviewerRule.SeniorReviewers && !IsSeniorReviewer(transaction, reviewerId))
            throw new InvalidOperationException(NotSeniorReviewerMessage + " Choose a senior reviewer.");
        SessionIn(transaction, sessionId);
        if (DraftHandover.WorkedOn(transaction, sessionId).Contains(reviewerId)) throw new InvalidOperationException(HolderReviewMessage);
        // Never older than the session's newest review row (clocks of two installations differ): the newest row is this request.
        if (StandingOf(ForSession(transaction, sessionId)).Latest?.When is { } last && last > now) now = last;
        Db.Insert(transaction, """
                               INSERT INTO TestReviews (SessionID, ContentHash, State, Comment, RequestedByUserID, RequestedToUserID, RequestedDate, DecidedDate, Supervised)
                               VALUES ($s, $v, $state, NULL, $by, $to, $at, NULL, $sup)
                               """, ("$s", sessionId), ("$v", ContentHash(transaction, sessionId)), ("$state", Requested), ("$by", requester.UserId),
            ("$to", reviewerId), ("$at", Stamp(now)), ("$sup", requester.IsTrainee ? 1 : 0));
        AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Review", null,
            $"Review requested from {reviewer.Name}", user: AuditTrail.NameOf(requester));
    }

    /// <summary>Approve (optional comment): the reviewer approves the version stored now; the author may then sign it.</summary>
    public static void Approve(int sessionId, string? comment, DateTime now) => Decide(sessionId, Approved, comment, now);

    /// <summary>Return with comments: back to the author, whose testing dialog shows the comments.</summary>
    public static void Return(int sessionId, string comment, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(comment)) throw new ArgumentException(ReturnNeedsCommentMessage, nameof(comment));
        Decide(sessionId, Returned, comment, now);
    }

    private static void Decide(int sessionId, string state, string? comment, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (GlobalConfig.currentUser is not { UserId: { } me } reviewer) throw new UnauthorizedAccessException("Sign in to review a test.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (StandingOf(ForSession(transaction, sessionId)).Latest is not { IsRequested: true } request)
            throw new InvalidOperationException(NothingWaitingMessage);
        if (request.RequestedById == me) throw new InvalidOperationException(SelfReviewMessage);
        // The account that started the test never decides its review (D326), whoever asked for it; nor one that held its draft (Q69).
        if (TestManager.CreatorOf(transaction, sessionId) == me) throw new InvalidOperationException(SelfReviewMessage);
        if (DraftHandover.WorkedOn(transaction, sessionId).Contains(me)) throw new InvalidOperationException(HolderReviewMessage);
        if (request.RequestedToId != me) throw new UnauthorizedAccessException(NotReviewerMessage);
        if (ReviewerRuleIn(transaction) == ReviewerRule.SeniorReviewers && !IsTraineeAccount(transaction, request.RequestedById) && !IsSeniorReviewer(transaction, me))
            throw new UnauthorizedAccessException(NotSeniorReviewerMessage);
        // ADM.16: Approve Peer Reviews, except a trainee's review, which stays with its supervisor.
        if (!request.Supervised) Permissions.Ensure(Permission.ReviewTests, Permissions.ReviewRefusal);
        SessionIn(transaction, sessionId);
        // The decision is never older than its request (clocks of two installations differ): the newest row is the decision.
        var decided = now < request.RequestedDate ? request.RequestedDate : now;
        Db.Insert(transaction, """
                               INSERT INTO TestReviews (SessionID, ContentHash, State, Comment, RequestedByUserID, RequestedToUserID, RequestedDate, DecidedDate, Supervised, RequestID)
                               VALUES ($s, $v, $state, $c, $by, $to, $req, $at, $sup, $rid)
                               """, ("$s", sessionId), ("$v", ContentHash(transaction, sessionId)), ("$state", state), ("$c", comment.NullIfBlank()),
            ("$by", request.RequestedById), ("$to", me), ("$req", Stamp(request.RequestedDate)), ("$at", Stamp(decided)), ("$sup", request.Supervised ? 1 : 0),
            ("$rid", request.Id));
        AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Review", null,
            string.IsNullOrWhiteSpace(comment) ? $"{state} by {reviewer.DisplayName}" : $"{state} by {reviewer.DisplayName}: {comment.Trim()}");
        transaction.Commit();
    }

    /// <summary>
    /// Self-approval (D326): the author approves its own completed, unsigned test (optional comment), only under the reviewer
    /// rule Self-approval, and only by the account that started it (<c>CreatedByUserID</c>). Refused for a trainee's test (one a trainee
    /// started or asked about) and while a review waits. Stored as an Approved row asked by and of the author
    /// with no request (<see cref="TestReview.IsSelfApproved"/>) and audited as "Self-approved by …".
    /// </summary>
    public static void SelfApprove(int sessionId, string? comment, DateTime now)
    {
        if (GlobalConfig.currentUser is { IsTrainee: true }) throw new UnauthorizedAccessException(TraineeSelfApprovalMessage);
        ClientAccess.EnsureCanEdit();
        if (GlobalConfig.currentUser is not { UserId: { } me } author) throw new UnauthorizedAccessException("Sign in to approve a test.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (ReviewerRuleIn(transaction) != ReviewerRule.SelfApproval) throw new InvalidOperationException(SelfApprovalOffMessage);
        SessionIn(transaction, sessionId);
        var standing = StandingOf(ForSession(transaction, sessionId));
        // A trainee's test: one a trainee started or asked about (the accounts, never the Supervised flag, decide; D326).
        if (standing.Supervised || TraineeTouched(transaction, sessionId)) throw new UnauthorizedAccessException(TraineeSelfApprovalMessage);
        if (TestManager.CreatorOf(transaction, sessionId) != me) throw new UnauthorizedAccessException(NotAuthorSelfApprovalMessage);
        if (standing.Latest is { IsRequested: true } waiting)
            throw new InvalidOperationException($"This test is already waiting for review by {waiting.RequestedToName}.");
        // Never older than the session's newest review row (clocks of two installations differ): the newest row is this approval.
        if (standing.Latest?.When is { } last && last > now) now = last;
        Db.Insert(transaction, """
                               INSERT INTO TestReviews (SessionID, ContentHash, State, Comment, RequestedByUserID, RequestedToUserID, RequestedDate, DecidedDate, Supervised, RequestID)
                               VALUES ($s, $v, $state, $c, $me, $me, $at, $at, 0, NULL)
                               """, ("$s", sessionId), ("$v", ContentHash(transaction, sessionId)), ("$state", Approved), ("$c", comment.NullIfBlank()),
            ("$me", me), ("$at", Stamp(now)));
        AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Review", null,
            string.IsNullOrWhiteSpace(comment) ? $"Self-approved by {author.DisplayName}" : $"Self-approved by {author.DisplayName}: {comment.Trim()}");
        transaction.Commit();
    }

    /// <summary>Refuses a session that is missing, not Complete or signed (read in the transaction).</summary>
    private static void SessionIn(SqliteTransaction transaction, int sessionId)
    {
        var rows = Db.Query(transaction, "SELECT Status, SignedDate FROM TestSessions WHERE ID = $id",
            r => (Status: r.Str(0), Signed: r.Str(1)), ("$id", sessionId));
        if (rows is not [var row, ..]) throw new InvalidOperationException("That test no longer exists.");
        if (row.Status != TestSession.Complete) throw new InvalidOperationException("Only a completed test is reviewed. Complete it first.");
        if (!string.IsNullOrEmpty(row.Signed)) throw new InvalidOperationException("This test is already signed.");
    }

    /// <summary>A review date as stored: UTC (<see cref="ReviewWrites.Stamp"/>), the same on every installation whatever its time zone.</summary>
    private static string Stamp(DateTime at) => ReviewWrites.Stamp(at);

    /// <summary>Deletes a session's review rows with the session (<see cref="TestManager.DeleteSession(SqliteTransaction, int)"/>).</summary>
    internal static void ForgetSession(SqliteTransaction transaction, int sessionId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'TestReviews'") > 0)
            Db.Execute(transaction, "DELETE FROM TestReviews WHERE SessionID = $s", ("$s", sessionId));
    }
}
