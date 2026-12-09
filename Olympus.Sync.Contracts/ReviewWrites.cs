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
    /// Null when the account <paramref name="me"/> (not an administrator) may add the review row <paramref name="written"/>, else
    /// the reason. <paramref name="sessionRows"/> are the session's stored review rows, oldest first by the service's sequence.
    /// </summary>
    public static string? Problem(JsonObject written, string me, IReadOnlyList<(string Uid, JsonObject Row)> sessionRows, DateTimeOffset now)
    {
        if (DateProblem(written, now) is { } date) return date;
        var by = SyncPayload.LinkUid(written, "RequestedByUserID");
        var to = SyncPayload.LinkUid(written, "RequestedToUserID");
        switch (Text(written, "State"))
        {
            case Requested:
                if (by != me) return "a request is asked by the pushing account";
                if (to is null || to == me) return "a request is asked of another account";
                if (written["DecidedDate"] is JsonValue) return "a request is not decided";
                if (SyncPayload.LinkUid(written, RequestColumn) is not null) return "a request names no request";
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
                return null;
            default:
                return "a review row is Requested, Approved or Returned";
        }
    }

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
