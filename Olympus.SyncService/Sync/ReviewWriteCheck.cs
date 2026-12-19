using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a peer review row (<c>TestReviews</c>, D306) pushed by a physicist or a trainee, and of an
/// administrator's decision: a new row only (sending back the stored row unchanged is no change), under
/// <see cref="ReviewWrites.Problem"/>: a request of its own to another account, or a decision on the session's newest open request
/// (by the service's sequence) that was asked of it and that it did not ask. Dates no later than the service's clock allows. The
/// facts come from the service's own records, never from the row (D326): the synced reviewer rule
/// (<see cref="ReviewWrites.ReviewerRuleKey"/>), each account's synced level, supervisor and <see cref="ReviewWrites.SeniorReviewerColumn"/>
/// (counted only for an active physicist or administrator), and the test session's creator, state and signature. A trainee is
/// also held to <see cref="TraineeWriteCheck"/>.
/// </summary>
public static class ReviewWriteCheck
{
    private static readonly RequiredLink[] SessionLink = [new(ReviewWrites.Table, null, ReviewWrites.SessionColumn)];

    private static readonly string RuleUid = SyncUid.Deterministic("AppSettings", ReviewWrites.ReviewerRuleKey);

    public static bool Allows(Account account, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter rows, DateTimeOffset now)
    {
        if (account.UserUid is not { } me) return false;
        if (stored is not null)
            return !stored.Deleted && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload);
        var row = SyncPayload.Row(merged);
        if (SyncPayload.LinkUid(row, ReviewWrites.SessionColumn) is not { } session) return false;
        var sessionRows = rows.LiveReferrers(session, SessionLink)
            .Where(r => string.Equals(r.Table, ReviewWrites.Table, StringComparison.OrdinalIgnoreCase))
            .Select(r => (r.Uid, SyncPayload.Row(JsonNode.Parse(r.Payload)!.AsObject())))
            .ToList();
        var facts = new ReviewFacts
        {
            ReviewerRule = ReviewerRule(rows),
            IsSeniorReviewer = uid => IsSeniorReviewer(rows, uid, now),
            IsTrainee = uid => uid is not null && UserRow(rows, uid) is { } user && AccessLevel.FromPayload(user["AccessLevel"]) == AccessLevel.Trainee,
            SupervisorOf = uid => UserRow(rows, uid) is { } user ? SyncPayload.LinkUid(user, TraineeWrites.SupervisorColumn) : null,
            MayReview = uid => !PermissionCheck.Denies(rows, uid, PermissionOverrides.ReviewTests),
            Session = SessionOf(rows, session),
            NameOf = uid => UserRow(rows, uid) is { } user ? ClientWrites.DisplayName(user) : null
        };
        return ReviewWrites.Problem(row, me, sessionRows, now, facts) is null;
    }

    /// <summary>The record name of a test comment (<c>TestComments.Entity</c>, the audit trail's name for a test session).</summary>
    public const string SessionEntity = "TestSession";

    /// <summary>
    /// B4.20: true when <paramref name="account"/> may write a comment on the test session a comment row names. Only a test in
    /// progress (Status Draft) is held to this; any other record, or a session the service does not know, passes. On a draft only
    /// the people who worked on it (the account that started it, the name on it, everyone who held it) and the accounts that may
    /// review it write: not a trainee, not an account whose permissions take Approve Peer Reviews away, and under the reviewer rule
    /// Senior reviewers only a senior reviewer. The same people may watch it live in the app (<c>LiveWatch</c>).
    /// </summary>
    public static bool MayCommentOnDraft(Account account, JsonObject commentRow, IRowWriter rows, DateTimeOffset now)
    {
        if (!string.Equals(Text(commentRow, "Entity"), SessionEntity, StringComparison.Ordinal)) return true;
        if (Text(commentRow, "EntityUid") is not { Length: > 0 } sessionUid || SessionOf(rows, sessionUid) is not { Status: "Draft" } session) return true;
        if (account.UserUid is not { } me) return false;
        var facts = new ReviewFacts { Session = session, NameOf = uid => UserRow(rows, uid) is { } user ? ClientWrites.DisplayName(user) : null };
        if (facts.WorkedOn(me)) return true;
        if (account.AccessLevel is not (AccessLevel.Administrator or AccessLevel.Physicist)) return false;
        if (PermissionCheck.Denies(rows, me, PermissionOverrides.ReviewTests)) return false;
        return ReviewerRule(rows) != ReviewWrites.SeniorReviewers || IsSeniorReviewer(rows, me, now);
    }

    /// <summary>The synced reviewer rule (Peer review when the practice never set it).</summary>
    private static string ReviewerRule(IRowWriter rows) =>
        rows.Find(RuleUid) is { Deleted: false } setting && Text(PayloadRow(setting), "Value") is { } value ? ReviewWrites.NormalRule(value) : ReviewWrites.PeerReview;

    /// <summary>The live synced <c>Users</c> record of an account, or null.</summary>
    private static JsonObject? UserRow(IRowWriter rows, string uid) =>
        rows.Find(uid) is { Deleted: false } user && string.Equals(user.Table, "Users", StringComparison.OrdinalIgnoreCase) ? PayloadRow(user) : null;

    /// <summary>
    /// True when the account's live synced <c>Users</c> record is marked as a senior reviewer, is a physicist or administrator,
    /// is not suspended and is not past its <c>ActiveUntil</c> (one day of margin for time zones, as at sign-in).
    /// </summary>
    private static bool IsSeniorReviewer(IRowWriter rows, string uid, DateTimeOffset now)
    {
        if (UserRow(rows, uid) is not { } user || SyncPayload.Integer(user, ReviewWrites.SeniorReviewerColumn) != 1) return false;
        if (AccessLevel.FromPayload(user["AccessLevel"]) is not (AccessLevel.Administrator or AccessLevel.Physicist)) return false;
        if (!string.IsNullOrWhiteSpace(Text(user, "SuspendedDate"))) return false;
        return Account.ParseDay(Text(user, "ActiveUntil")) is not { } last || DateOnly.FromDateTime(now.UtcDateTime) <= last.AddDays(1);
    }

    /// <summary>The review's test session as the service holds it: its creator, state, signature and whether a trainee started it.</summary>
    private static ReviewSession? SessionOf(IRowWriter rows, string sessionUid)
    {
        if (rows.Find(sessionUid) is not { Deleted: false } stored || !string.Equals(stored.Table, "TestSessions", StringComparison.OrdinalIgnoreCase)) return null;
        var session = PayloadRow(stored);
        var creator = SyncPayload.LinkUid(session, TraineeWrites.CreatorColumn);
        var byTrainee = creator is not null && UserRow(rows, creator) is { } user && AccessLevel.FromPayload(user["AccessLevel"]) == AccessLevel.Trainee;
        return new ReviewSession(creator, Text(session, "Status"), !string.IsNullOrWhiteSpace(Text(session, "SignedDate")), byTrainee)
        {
            Physicist = Text(session, TraineeWrites.PhysicistColumn),
            Holders = DraftHolders.Of(session)
        };
    }

    /// <summary>True when a trainee account started the stored test session or asked for one of its live reviews.</summary>
    public static bool TraineeTouched(IRowWriter rows, StoredRow session)
    {
        if (SyncPayload.LinkUid(PayloadRow(session), TraineeWrites.CreatorColumn) is { } creator && IsTrainee(rows, creator)) return true;
        return rows.LiveReferrers(session.Uid, SessionLink)
            .Where(r => string.Equals(r.Table, ReviewWrites.Table, StringComparison.OrdinalIgnoreCase))
            .Any(r => SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(r.Payload)!.AsObject()), "RequestedByUserID") is { } asker && IsTrainee(rows, asker));
    }

    /// <summary>
    /// Q69: true when the write puts the account's name on a colleague's test session, or takes it off, without naming the account
    /// among the holders: it would review its own work later.
    /// </summary>
    public static bool TakesOverUnnamed(Account account, JsonObject merged, JsonObject storedPayload, IRowWriter rows) =>
        account.UserUid is { } me && UserRow(rows, me) is { } user
        && DraftHolders.TakesOverUnnamed(SyncPayload.Row(merged), SyncPayload.Row(storedPayload), me, ClientWrites.DisplayName(user));

    private static bool IsTrainee(IRowWriter rows, string uid) =>
        UserRow(rows, uid) is { } user && AccessLevel.FromPayload(user["AccessLevel"]) == AccessLevel.Trainee;

    private static JsonObject PayloadRow(StoredRow stored) => SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject());

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
