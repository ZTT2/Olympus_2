using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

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
/// One row of a test session's peer review (D306): a request (State Requested) or a decision (Approved or Returned, with a
/// comment). The newest row of a session counts. <see cref="SessionVersion"/> is the session's version stamp (its
/// <c>ModifiedDate</c>) when the row was made, so an approval is of that version only. <see cref="Supervised"/> marks a
/// trainee's test.
/// </summary>
public sealed record TestReview(int Id, int SessionId, string? SessionVersion, string State, string? Comment, int? RequestedById,
    int? RequestedToId, DateTime RequestedDate, DateTime? DecidedDate, bool Supervised)
{
    /// <summary>The display name of who asked for the review (the test's author).</summary>
    public string RequestedByName { get; init; } = string.Empty;

    /// <summary>The display name of the reviewer.</summary>
    public string RequestedToName { get; init; } = string.Empty;

    public bool IsRequested => State == TestReviews.Requested;
    public bool IsApproved => State == TestReviews.Approved;
    public bool IsReturned => State == TestReviews.Returned;

    /// <summary>When it was decided, or asked for while still waiting.</summary>
    public DateTime When => DecidedDate ?? RequestedDate;
}

/// <summary>A session's review as the sign check needs it: the newest row (null: never asked) and whether a trainee tested it.</summary>
public sealed record ReviewStanding(TestReview? Latest, bool Supervised)
{
    public static readonly ReviewStanding None = new(null, false);

    /// <summary>The trainee who tested a supervised session (who asked for its review), or null.</summary>
    public string? TestedBy { get; init; }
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
/// </summary>
public static class TestReviews
{
    public const string Requested = "Requested";
    public const string Approved = "Approved";
    public const string Returned = "Returned";

    /// <summary>The synced <c>AppSettings</c> key of the practice setting (administrator-only, D306).</summary>
    public const string RuleKey = "PeerReviewRequired";

    public const string SelfReviewMessage = "You can't review your own test. Ask another physicist.";
    public const string NotReviewerMessage = "This review was asked of another physicist.";
    public const string NothingWaitingMessage = "No review is waiting for this test.";
    public const string ReturnNeedsCommentMessage = "Say what the author should look at.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestReviews (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SessionID  INTEGER NOT NULL,
                                   SessionVersion  TEXT,
                                   State  TEXT NOT NULL,
                                   Comment  TEXT,
                                   RequestedByUserID  INTEGER,
                                   RequestedToUserID  INTEGER,
                                   RequestedDate  TEXT NOT NULL,
                                   DecidedDate  TEXT,
                                   Supervised  INTEGER NOT NULL DEFAULT 0);
                               CREATE INDEX IF NOT EXISTS IX_TestReviews_Session ON TestReviews(SessionID);
                               CREATE INDEX IF NOT EXISTS IX_TestReviews_Reviewer ON TestReviews(RequestedToUserID, State);
                               """);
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

    // ------------------------------------------------------------------ reading

    private const string Select = """
                                  SELECT r.ID, r.SessionID, r.SessionVersion, r.State, r.Comment, r.RequestedByUserID, r.RequestedToUserID,
                                         r.RequestedDate, r.DecidedDate, r.Supervised,
                                         COALESCE(NULLIF(TRIM(COALESCE(b.FirstName, '') || ' ' || COALESCE(b.LastName, '')), ''), b.Username),
                                         COALESCE(NULLIF(TRIM(COALESCE(t.FirstName, '') || ' ' || COALESCE(t.LastName, '')), ''), t.Username)
                                  FROM TestReviews r
                                  LEFT JOIN Users b ON b.ID = r.RequestedByUserID
                                  LEFT JOIN Users t ON t.ID = r.RequestedToUserID
                                  """;

    /// <summary>Newest first: the decision or request time, then the row id.</summary>
    private const string Newest = "ORDER BY COALESCE(r.DecidedDate, r.RequestedDate) DESC, r.ID DESC";

    private static TestReview Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2), r.Str(3) ?? Requested, r.Str(4), r.Int(5), r.Int(6), r.Date(7) ?? DateTime.MinValue,
            r.Date(8), r.Bool(9) == true)
        {
            RequestedByName = r.Str(10) ?? "(account deleted)",
            RequestedToName = r.Str(11) ?? "(account deleted)"
        };

    /// <summary>Every row of a session's review, newest first.</summary>
    public static List<TestReview> ForSession(int sessionId) =>
        Db.Query($"{Select} WHERE r.SessionID = $s {Newest}", Read, ("$s", sessionId));

    private static List<TestReview> ForSession(SqliteTransaction transaction, int sessionId) =>
        Db.Query(transaction, $"{Select} WHERE r.SessionID = $s {Newest}", Read, ("$s", sessionId));

    /// <summary>A session's standing from its rows (newest first).</summary>
    public static ReviewStanding StandingOf(IReadOnlyList<TestReview> rows)
    {
        if (rows.Count == 0) return ReviewStanding.None;
        var supervised = rows.FirstOrDefault(r => r.Supervised);
        return new ReviewStanding(rows[0], supervised is not null) { TestedBy = supervised?.RequestedByName };
    }

    /// <summary>The standing of one session.</summary>
    public static ReviewStanding Standing(int sessionId) => StandingOf(ForSession(sessionId));

    /// <summary>The standing of each session of a unit that has a review row (the Test Results tab).</summary>
    public static Dictionary<int, ReviewStanding> StandingsForUnit(int unitId) =>
        Db.Query($"{Select} JOIN TestSessions s ON s.ID = r.SessionID WHERE s.UnitID = $u {Newest}", Read, ("$u", unitId))
            .GroupBy(r => r.SessionId)
            .ToDictionary(g => g.Key, g => StandingOf(g.ToList()));

    /// <summary>
    /// The reviews waiting for <paramref name="userId"/>: sessions whose newest row is a request to that account, still Complete
    /// and unsigned. Oldest request first.
    /// </summary>
    public static List<ReviewRequest> ForReviewer(int userId) =>
        Db.Query($"""
                  {Select.Replace("FROM TestReviews r", ", s.UnitID, u.SiteID, u.Make, u.Model, u.Modality, si.SiteName, s.TestDate FROM TestReviews r", StringComparison.Ordinal)}
                  JOIN TestSessions s ON s.ID = r.SessionID
                  JOIN Units u ON u.ID = s.UnitID
                  LEFT JOIN Sites si ON si.ID = u.SiteID
                  WHERE r.RequestedToUserID = $me AND r.State = $requested AND s.Status = $complete AND s.SignedDate IS NULL
                    AND r.ID = (SELECT x.ID FROM TestReviews x WHERE x.SessionID = r.SessionID
                                ORDER BY COALESCE(x.DecidedDate, x.RequestedDate) DESC, x.ID DESC LIMIT 1)
                  ORDER BY r.RequestedDate, r.ID
                  """, r =>
            {
                var review = Read(r);
                return new ReviewRequest(review.SessionId, r.Int(12) ?? 0, r.Int(13),
                    Units.MakeModelLabel(new Units { Make = r.Str(14), Model = r.Str(15), Modality = r.Str(16) }), r.Str(17),
                    r.Date(18) ?? DateTime.Today, review.RequestedByName, review.RequestedDate, review.Supervised);
            }, ("$me", userId), ("$requested", Requested), ("$complete", TestSession.Complete));

    // ------------------------------------------------------------------ the sign check

    /// <summary>A session's version stamp: its <c>ModifiedDate</c>, written the same way on every installation.</summary>
    public static string? VersionOf(DateTime? modified) =>
        modified?.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);

    /// <summary>
    /// Why the session may not be signed yet because of its peer review, or null. A review is needed when a trainee tested it
    /// or the practice rule asks for one; it is then signed only with an approval of the version stored now.
    /// </summary>
    public static string? SignBlocker(PeerReviewRule rule, TestSession session, ReviewStanding standing)
    {
        if (!standing.Supervised && !IsRequired(rule, session.OverallResult)) return null;
        return standing.Latest switch
        {
            null => "This test needs a peer review before it is signed. Use Request Review… to ask another physicist.",
            { IsRequested: true } waiting => $"This test is waiting for review by {waiting.RequestedToName}.",
            { IsReturned: true } returned => $"{returned.RequestedToName} returned this test with comments. Change it and request the review again.",
            { IsApproved: true } approved when approved.SessionVersion == VersionOf(session.ModifiedDate) => null,
            _ => "This test changed after it was approved. Request the review again."
        };
    }

    /// <summary>The sign check for a stored session (Sign All, the Test Results tab).</summary>
    public static string? SignBlocker(TestSession session) =>
        session.Id is { } id ? SignBlocker(ReadRule(), session, Standing(id)) : null;

    /// <summary>The sign check inside a write transaction (<see cref="TestManager.Sign"/>).</summary>
    internal static string? SignBlocker(SqliteTransaction transaction, TestSession session) =>
        session.Id is { } id ? SignBlocker(RuleIn(transaction), session, StandingOf(ForSession(transaction, id))) : null;

    /// <summary>True when a Request Review… would be offered: the session needs a review, and none is waiting or approved for it.</summary>
    public static bool NeedsRequest(PeerReviewRule rule, TestSession session, ReviewStanding standing) =>
        session is { IsComplete: true, IsSigned: false } && SignBlocker(rule, session, standing) is not null && standing.Latest is not { IsRequested: true };

    // ------------------------------------------------------------------ requests and decisions

    /// <summary>
    /// Asks <paramref name="reviewerId"/> to review a completed, unsigned test (Request Review…). Refused for yourself, for an
    /// account that may not sign, while a review is already waiting, and for a trainee asking anyone but its supervisor.
    /// </summary>
    public static void Request(int sessionId, int reviewerId, DateTime now)
    {
        ClientAccess.EnsureCanTest();
        if (GlobalConfig.currentUser is not { UserId: not null } requester) throw new UnauthorizedAccessException("Sign in to ask for a review.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (StandingOf(ForSession(transaction, sessionId)).Latest is { IsRequested: true } waiting)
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
        var reviewer = Db.Query(transaction, "SELECT AccessLevel, Username FROM Users WHERE ID = $id", r => (Level: r.Int(0), Name: r.Str(1)),
            ("$id", reviewerId)).FirstOrDefault();
        if (reviewer.Name is null || !AccessLevels.CanUsePhysicistApplications(reviewer.Level))
            throw new InvalidOperationException("Choose a physicist to review the test.");
        var session = SessionIn(transaction, sessionId);
        // Never older than the session's newest review row (clocks of two installations differ): the newest row is this request.
        if (StandingOf(ForSession(transaction, sessionId)).Latest?.When is { } last && last > now) now = last;
        Db.Insert(transaction, """
                               INSERT INTO TestReviews (SessionID, SessionVersion, State, Comment, RequestedByUserID, RequestedToUserID, RequestedDate, DecidedDate, Supervised)
                               VALUES ($s, $v, $state, NULL, $by, $to, $at, NULL, $sup)
                               """, ("$s", sessionId), ("$v", VersionOf(session.Modified)), ("$state", Requested), ("$by", requester.UserId),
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
        if (request.RequestedToId != me) throw new UnauthorizedAccessException(NotReviewerMessage);
        var session = SessionIn(transaction, sessionId);
        // The decision is never older than its request (clocks of two installations differ): the newest row is the decision.
        var decided = now < request.RequestedDate ? request.RequestedDate : now;
        Db.Insert(transaction, """
                               INSERT INTO TestReviews (SessionID, SessionVersion, State, Comment, RequestedByUserID, RequestedToUserID, RequestedDate, DecidedDate, Supervised)
                               VALUES ($s, $v, $state, $c, $by, $to, $req, $at, $sup)
                               """, ("$s", sessionId), ("$v", VersionOf(session.Modified)), ("$state", state), ("$c", comment.NullIfBlank()),
            ("$by", request.RequestedById), ("$to", me), ("$req", Stamp(request.RequestedDate)), ("$at", Stamp(decided)), ("$sup", request.Supervised ? 1 : 0));
        AuditTrail.Record(transaction, "TestSession", sessionId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Review", null,
            string.IsNullOrWhiteSpace(comment) ? $"{state} by {reviewer.DisplayName}" : $"{state} by {reviewer.DisplayName}: {comment.Trim()}");
        transaction.Commit();
    }

    /// <summary>The session's version stamp, read in the transaction; refuses a session that is missing, not Complete or signed.</summary>
    private static (DateTime? Modified, string Status) SessionIn(SqliteTransaction transaction, int sessionId)
    {
        var rows = Db.Query(transaction, "SELECT Status, SignedDate, ModifiedDate FROM TestSessions WHERE ID = $id",
            r => (Status: r.Str(0), Signed: r.Str(1), Modified: r.Date(2)), ("$id", sessionId));
        if (rows is not [var row, ..]) throw new InvalidOperationException("That test no longer exists.");
        if (row.Status != TestSession.Complete) throw new InvalidOperationException("Only a completed test is reviewed. Complete it first.");
        if (!string.IsNullOrEmpty(row.Signed)) throw new InvalidOperationException("This test is already signed.");
        return (row.Modified, row.Status);
    }

    private static string Stamp(DateTime at) => at.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Deletes a session's review rows with the session (<see cref="TestManager.DeleteSession(SqliteTransaction, int)"/>).</summary>
    internal static void ForgetSession(SqliteTransaction transaction, int sessionId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'TestReviews'") > 0)
            Db.Execute(transaction, "DELETE FROM TestReviews WHERE SessionID = $s", ("$s", sessionId));
    }
}
