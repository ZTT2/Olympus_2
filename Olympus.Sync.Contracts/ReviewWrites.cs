using System.Globalization;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// Who may write a peer review row (<c>TestReviews</c>, D306), checked by the sync service on push (<c>ReviewWriteCheck</c>) as the
/// desktop does in <c>TestReviews</c>. Rows are append-only: an account other than an administrator only adds rows, never changes
/// or deletes one (except with its test session). A request (State Requested) is asked by the pushing account of another
/// account. A decision (Approved or Returned) is made by the account the session's newest open request was asked of, never by
/// its author, and names that request (<see cref="RequestColumn"/>). An administrator writes anything except a decision on a
/// request of its own. No row is dated more than <see cref="FutureTolerance"/> after the service's clock.
/// The practice's reviewer rule (<see cref="ReviewerRuleKey"/>, D-NEW-REVIEW) changes who reviews: Self-approval also lets an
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
    /// administrator is checked here only for a self-approval). <paramref name="sessionRows"/> are the session's stored review rows,
    /// oldest first by the service's sequence. <paramref name="reviewerRule"/> is the synced reviewer rule (null: Peer review);
    /// <paramref name="isSeniorReviewer"/> tells whether an account (by Uid) is marked as a senior reviewer.
    /// </summary>
    public static string? Problem(JsonObject written, string me, IReadOnlyList<(string Uid, JsonObject Row)> sessionRows, DateTimeOffset now,
        string? reviewerRule = null, Func<string, bool>? isSeniorReviewer = null)
    {
        if (DateProblem(written, now) is { } date) return date;
        var rule = NormalRule(reviewerRule);
        var senior = isSeniorReviewer ?? (_ => false);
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
                if (rule == SeniorReviewers && !supervised && !senior(to)) return "under Senior reviewers a review is asked of a senior reviewer";
                return null;
            case Approved when IsSelfApproval(written) && by == me:
                if (rule != SelfApproval) return "self-approval is turned off";
                if (written["DecidedDate"] is not JsonValue) return "a decision has a date";
                if (supervised || sessionRows.Any(r => SyncPayload.Integer(r.Row, "Supervised") == 1)) return "a trainee's test is never self-approved";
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
                if (rule == SeniorReviewers && SyncPayload.Integer(request, "Supervised") != 1 && !senior(me))
                    return "under Senior reviewers only a senior reviewer decides a review";
                return null;
            default:
                return "a review row is Requested, Approved or Returned";
        }
    }

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
