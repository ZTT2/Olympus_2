using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a peer review row (<c>TestReviews</c>, D306) pushed by a physicist or a trainee: a new row only
/// (sending back the stored row unchanged is no change), under <see cref="ReviewWrites.Problem"/>: a request of its own to
/// another account, or a decision on the session's newest open request (by the service's sequence) that was asked of it and
/// that it did not ask. Dates no later than the service's clock allows. The synced reviewer rule (<see cref="ReviewWrites.ReviewerRuleKey"/>,
/// D-NEW-REVIEW) and the accounts' synced <see cref="ReviewWrites.SeniorReviewerColumn"/> are read here: a self-approval only under
/// Self-approval, requests and decisions only with senior reviewers under Senior reviewers. Administrators are checked in
/// <see cref="AccessRules.CanUpsert"/> (anything but a decision on their own request, except a self-approval checked here); a
/// trainee is also held to <see cref="TraineeWriteCheck"/>.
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
        // A trainee's test is never self-approved, even before its supervised request arrives (D-NEW-REVIEW).
        if (ReviewWrites.IsSelfApproval(row) && IsTraineeSession(rows, session)) return false;
        return ReviewWrites.Problem(row, me, sessionRows, now, ReviewerRule(rows), uid => IsSeniorReviewer(rows, uid)) is null;
    }

    /// <summary>True when the session's synced creator (<c>CreatedByUserID</c>) is a trainee account.</summary>
    private static bool IsTraineeSession(IRowWriter rows, string sessionUid)
    {
        if (rows.Find(sessionUid) is not { } session
            || SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(session.Payload)!.AsObject()), TraineeWrites.CreatorColumn) is not { } creator
            || rows.Find(creator) is not { } user || !string.Equals(user.Table, "Users", StringComparison.OrdinalIgnoreCase)) return false;
        return AccessLevel.FromPayload(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject())["AccessLevel"]) == AccessLevel.Trainee;
    }

    /// <summary>The synced reviewer rule (Peer review when the practice never set it).</summary>
    internal static string ReviewerRule(IRowWriter rows) =>
        rows.Find(RuleUid) is { Deleted: false } setting && Value(setting) is { } value ? ReviewWrites.NormalRule(value) : ReviewWrites.PeerReview;

    private static string? Value(StoredRow setting) =>
        SyncPayload.Row(JsonNode.Parse(setting.Payload)!.AsObject())["Value"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>True when the account's live synced <c>Users</c> record is marked as a senior reviewer.</summary>
    private static bool IsSeniorReviewer(IRowWriter rows, string uid) =>
        rows.Find(uid) is { Deleted: false } user && string.Equals(user.Table, "Users", StringComparison.OrdinalIgnoreCase)
        && SyncPayload.Integer(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject()), ReviewWrites.SeniorReviewerColumn) == 1;
}
