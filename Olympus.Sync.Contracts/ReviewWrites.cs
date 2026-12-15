using System.Globalization;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// Who may write a peer review row (<c>TestReviews</c>, D306), checked by the sync service on push (<c>ReviewWriteCheck</c>) as the
/// desktop does in <c>TestReviews</c>. Rows are append-only: an account other than an administrator only adds rows, never changes
/// or deletes one (except with its test session). A request (State Requested) is asked by the pushing account of another
/// account. A decision (Approved or Returned) is made by the account the session's newest open request was asked of, never by
/// its author, and names that request (<see cref="RequestColumn"/>). An administrator writes any request; its decisions are
/// checked like anyone's (D326): only a request asked of it, never its own. No row is dated more than <see cref="FutureTolerance"/> after the service's clock.
/// The practice's reviewer rule (<see cref="ReviewerRuleKey"/>, D326) changes who reviews: Self-approval also lets an
/// author approve its own test (an Approved row asked by and of the author, naming no request; never a trainee's test), and
/// Senior reviewers asks and decides reviews only with accounts marked <see cref="SeniorReviewerColumn"/> (a trainee's review
/// still goes to its supervisor).
/// </summary>
public static class ReviewWrites
{
    public const string Table = "TestReviews";
    public const string Requested = "Requested";
    public const string Approved = "Approved";
    public const string Returned = "Returned";

    /// <summary>The decision row's link to the request it decides.</summary>
    public const string RequestColumn = "RequestID";

    /// <summary>The link from a review row to its test session.</summary>
    public const string SessionColumn = "SessionID";

    /// <summary>The synced <c>AppSettings</c> key of the reviewer rule (administrator-only): who may approve a test.</summary>
    public const string ReviewerRuleKey = "PeerReviewReviewers";

    /// <summary>The stored reviewer rule: the author may approve its own test (a solo practice).</summary>
    public const string SelfApproval = "Self";

    /// <summary>The stored reviewer rule: any other physicist reviews (the default; anything unknown reads as this).</summary>
    public const string PeerReview = "Peer";

    /// <summary>The stored reviewer rule: only accounts marked as senior reviewers review.</summary>
    public const string SeniorReviewers = "Senior";

    /// <summary>The <c>Users</c> column (1 or 0, administrator-only) that marks a senior reviewer.</summary>
    public const string SeniorReviewerColumn = "SeniorReviewer";

    /// <summary>A stored reviewer rule as <see cref="SelfApproval"/>, <see cref="PeerReview"/> or <see cref="SeniorReviewers"/>.</summary>
    public static string NormalRule(string? stored) => stored?.Trim() switch
    {
        SelfApproval => SelfApproval,
        SeniorReviewers => SeniorReviewers,
        _ => PeerReview
    };

    /// <summary>
    /// True for a self-approval: an Approved row asked by and of the same account, naming no request (allowed only under the
    /// reviewer rule Self-approval).
    /// </summary>
    public static bool IsSelfApproval(JsonObject row)
    {
        if (Text(row, "State") != Approved || SyncPayload.LinkUid(row, RequestColumn) is not null) return false;
        var by = SyncPayload.LinkUid(row, "RequestedByUserID");
        return by is not null && by == SyncPayload.LinkUid(row, "RequestedToUserID");
    }

    /// <summary>How far after the service's clock a review row may be dated (clock skew between computers).</summary>
    public static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(10);

    /// <summary>The dates of a review row, written in UTC (<c>yyyy-MM-ddTHH:mm:ssZ</c>).</summary>
    public static IReadOnlyList<string> DateColumns { get; } = ["RequestedDate", "DecidedDate"];

    /// <summary>The stored text of a review date: UTC, sortable as text.</summary>
    public static string Stamp(DateTime at) => at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>A stored review date as UTC; a date without a zone is read as UTC. Null when it is not a date.</summary>
    public static DateTime? ParseUtc(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)
            || !DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)) return null;
        return date.Kind switch
        {
            DateTimeKind.Utc => date,
            DateTimeKind.Local => date.ToUniversalTime(),
            _ => DateTime.SpecifyKind(date, DateTimeKind.Utc)
        };
    }

    /// <summary>True for a review row that is a decision (Approved or Returned).</summary>
    public static bool IsDecisionRow(JsonObject row) => IsDecision(Text(row, "State"));

    /// <summary>True for a decision (Approved or Returned).</summary>
    public static bool IsDecision(string? state) => state is Approved or Returned;

    /// <summary>
    /// True when the row is a decision on the account's own request, or on a request asked of its author (an administrator may
    /// write any other review row).
    /// </summary>
    public static bool IsSelfDecision(JsonObject row, string? accountUid)
    {
        if (!IsDecision(Text(row, "State"))) return false;
        var by = SyncPayload.LinkUid(row, "RequestedByUserID");
        return by is null || by == SyncPayload.LinkUid(row, "RequestedToUserID") || by == accountUid;
    }

    /// <summary>Null when every date of the row is a date no later than <paramref name="now"/> plus <see cref="FutureTolerance"/>.</summary>
    public static string? DateProblem(JsonObject row, DateTimeOffset now)
    {
        var latest = now.UtcDateTime + FutureTolerance;
        if (ParseUtc(Text(row, "RequestedDate")) is not { } requested) return "RequestedDate is not a date";
        if (requested > latest) return "RequestedDate is in the future";
        if (row["DecidedDate"] is JsonValue)
        {
            if (ParseUtc(Text(row, "DecidedDate")) is not { } decided) return "DecidedDate is not a date";
            if (decided > latest) return "DecidedDate is in the future";
        }
        return null;
    }

    /// <summary>
    /// Null when the account <paramref name="me"/> may add the review row <paramref name="written"/>, else the reason (an
    /// administrator is checked here for all its review rows). <paramref name="sessionRows"/> are the
    /// session's stored review rows, oldest first by the service's sequence. <paramref name="facts"/> are what the service knows
    /// beyond the row: the synced reviewer rule, the accounts' levels, supervisors and senior marks, and the session itself
    /// (null: Peer review and nothing known, so only a request or a decision on a non-trainee's request passes).
    /// A request is marked Supervised only when a trainee asks its supervisor, and a trainee asks only about a session it started;
    /// the account that started a session, the one named on it now and everyone who held its draft are neither asked for its
    /// review nor decide it (<see cref="ReviewFacts.WorkedOn"/>); a decision skips the senior rule only when its
    /// asker is a trainee account (never because of the flag). A self-approval needs the rule Self-approval, the pushing
    /// account as the session's creator, a Complete and unsigned session that no trainee started or asked about, and no
    /// waiting review.
    /// </summary>
    public static string? Problem(JsonObject written, string me, IReadOnlyList<(string Uid, JsonObject Row)> sessionRows, DateTimeOffset now,
        ReviewFacts? facts = null)
    {
        if (DateProblem(written, now) is { } date) return date;
        facts ??= new ReviewFacts();
        if (facts.Session?.Status == "Imported") return "an imported test is never reviewed";   // Q37: it was not done in Olympus
        var rule = NormalRule(facts.ReviewerRule);
        var by = SyncPayload.LinkUid(written, "RequestedByUserID");
        var to = SyncPayload.LinkUid(written, "RequestedToUserID");
        var supervised = SyncPayload.Integer(written, "Supervised") == 1;
        switch (Text(written, "State"))
        {
            case Requested:
                if (by != me) return "a request is asked by the pushing account";
                if (to is null || to == me) return "a request is asked of another account";
                if (written["DecidedDate"] is JsonValue) return "a request is not decided";
                if (SyncPayload.LinkUid(written, RequestColumn) is not null) return "a request names no request";
                if (supervised && !(facts.IsTrainee(me) && facts.SupervisorOf(me) == to)) return "only a trainee's request of its supervisor is Supervised";
                if (facts.IsTrainee(me) && facts.Session?.CreatedBy != me) return "a trainee asks for a review only of a test session it started";
                if (rule == SeniorReviewers && !supervised && !facts.IsSeniorReviewer(to)) return "under Senior reviewers a review is asked of a senior reviewer";
                if (!supervised && !facts.MayReview(to)) return "a review is asked of an account that may approve peer reviews";
                if (facts.WorkedOn(to)) return "a review is never asked of an account that started or held the test session";
                return null;
            case Approved when IsSelfApproval(written) && by == me:
                if (rule != SelfApproval) return "self-approval is turned off";
                if (written["DecidedDate"] is not JsonValue) return "a decision has a date";
                if (facts.IsTrainee(me)) return "a trainee never self-approves";
                if (facts.Session is not { } session || session.CreatedBy != me) return "only the author of the test session self-approves it";
                if (session.Status != "Complete" || session.Signed) return "only a Complete, unsigned test session is self-approved";
                if (supervised || session.StartedByTrainee
                    || sessionRows.Any(r => SyncPayload.LinkUid(r.Row, "RequestedByUserID") is { } asker && facts.IsTrainee(asker)))
                    return "a trainee's test is never self-approved";
                if (sessionRows.Count > 0 && Text(sessionRows[^1].Row, "State") == Requested) return "a review is waiting for this test";
                return null;
            case Approved or Returned:
                if (written["DecidedDate"] is not JsonValue) return "a decision has a date";
                if (SyncPayload.LinkUid(written, RequestColumn) is not { } requestUid) return "a decision names the request it decides";
                if (sessionRows.Count == 0 || sessionRows[^1].Uid != requestUid || Text(sessionRows[^1].Row, "State") != Requested)
                    return "a decision is of the session's newest open request";
                var request = sessionRows[^1].Row;
                var asker = SyncPayload.LinkUid(request, "RequestedByUserID");
                if (SyncPayload.LinkUid(request, "RequestedToUserID") != me || to != me) return "only the account asked decides a review";
                if (asker is null || asker == me || by != asker) return "an author never decides its own review";
                if (facts.WorkedOn(me)) return "an account that started or held a test session never decides its review";
                if (rule == SeniorReviewers && !facts.IsTrainee(asker) && !facts.IsSeniorReviewer(me))
                    return "under Senior reviewers only a senior reviewer decides a review";
                if (SyncPayload.Integer(request, "Supervised") != 1 && !facts.MayReview(me)) return "only an account that may approve peer reviews decides a review";
                return null;
            default:
                return "a review row is Requested, Approved or Returned";
        }
    }

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}

/// <summary>
/// What the review session's test session is on the sync service (D326): its creator, state and signature, the name on the test
/// now and the accounts that held its draft (<see cref="DraftHolders"/>).
/// </summary>
public sealed record ReviewSession(string? CreatedBy, string? Status, bool Signed, bool StartedByTrainee)
{
    public string? Physicist { get; init; }
    public IReadOnlyList<string> Holders { get; init; } = [];
}

/// <summary>
/// What the sync service knows beyond a pushed review row (<see cref="ReviewWrites.Problem"/>, D326): the synced reviewer
/// rule, which accounts are trainees, each trainee's supervisor, which accounts count as senior reviewers, and the test session.
/// </summary>
public sealed record ReviewFacts
{
    /// <summary>The synced reviewer rule (null: Peer review).</summary>
    public string? ReviewerRule { get; init; }

    public Func<string, bool> IsSeniorReviewer { get; init; } = _ => false;

    public Func<string?, bool> IsTrainee { get; init; } = _ => false;

    public Func<string, string?> SupervisorOf { get; init; } = _ => null;

    /// <summary>
    /// ADM.16: false when an account's permission overrides take Approve Peer Reviews away (<see cref="PermissionOverrides.ReviewTests"/>);
    /// a trainee's review by its supervisor is not covered.
    /// </summary>
    public Func<string?, bool> MayReview { get; init; } = _ => true;

    public ReviewSession? Session { get; init; }

    /// <summary>An account's display name, compared with the name on the test.</summary>
    public Func<string, string?> NameOf { get; init; } = _ => null;

    /// <summary>
    /// True when the account is not independent of the test session (D306, Q69): it started it, its name is on the test now, or it
    /// held the draft at any time.
    /// </summary>
    public bool WorkedOn(string account) =>
        Session is { } session && (session.CreatedBy == account || session.Holders.Contains(account, StringComparer.Ordinal)
                                   || DraftHolders.SameName(session.Physicist, NameOf(account)));
}
