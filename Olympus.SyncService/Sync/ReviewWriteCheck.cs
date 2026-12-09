using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a peer review row (<c>TestReviews</c>, D306) pushed by a physicist or a trainee: a new row only
/// (sending back the stored row unchanged is no change), under <see cref="ReviewWrites.Problem"/>: a request of its own to
/// another account, or a decision on the session's newest open request (by the service's sequence) that was asked of it and
/// that it did not ask. Dates no later than the service's clock allows. Administrators are checked in
/// <see cref="AccessRules.CanUpsert"/> (anything but a decision on their own request); a trainee is also held to
/// <see cref="TraineeWriteCheck"/>.
/// </summary>
public static class ReviewWriteCheck
{
    private static readonly RequiredLink[] SessionLink = [new(ReviewWrites.Table, null, ReviewWrites.SessionColumn)];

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
        return ReviewWrites.Problem(row, me, sessionRows, now) is null;
    }
}
