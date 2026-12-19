using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to <c>RecordComments</c> (comments, pinned comments and private notes on any record, D313,
/// D321), staff, administrators included, and trainees on CBT items (D338). A new comment is in the pushing account's own name; its
/// author (<c>UserID</c>) never changes. Only the author changes its words or anything else of it; another staff account may only pin
/// or unpin it (Kind <c>Comment</c> or <c>Pinned</c>, never a private note), and never a trainee's comment: staff read a trainee's
/// questions but do not write them. A trainee account writes only its own questions (Kind <c>Comment</c>) and private notes on a live
/// CBT item (<see cref="TraineeEntity"/>), never a pinned comment, and deletes only its own. A deleted comment comes back only from its
/// author or an administrator (a trainee's restore is refused by the push). Sending back the stored row unchanged is no change. A
/// comment is deleted by its author, an administrator, or by staff with its record (<see cref="MayDelete"/>).
/// </summary>
public static class RecordCommentWriteCheck
{
    public const string Table = "RecordComments";

    /// <summary>The comment's author.</summary>
    public const string UserColumn = "UserID";

    /// <summary>The Uid of the record the comment is on.</summary>
    public const string EntityColumn = "EntityUid";

    public const string KindColumn = "Kind";

    public const string BodyColumn = "Body";

    /// <summary>The longest comment the desktop keeps (<c>RecordComments.MaxLength</c>); a trainee's longer one is refused.</summary>
    public const int MaxBodyLength = 4000;

    /// <summary>The record name (<c>Entity</c>) a trainee comments on: a CBT item (<c>CbtLibrary.Entity</c>).</summary>
    public const string TraineeEntity = "CbtNode";

    /// <summary>The catalogue table of <see cref="TraineeEntity"/>.</summary>
    private const string TraineeEntityTable = "CbtNodes";

    /// <summary>The name of the record kind the comment is on (the audit trail's entity name).</summary>
    public const string EntityNameColumn = "Entity";

    /// <summary>The kinds another staff account may switch a comment between (pin and unpin).</summary>
    private static readonly string?[] PinKinds = ["Comment", "Pinned"];

    /// <summary>The kinds a trainee writes: a question in the item's thread and its own private note.</summary>
    private static readonly string?[] TraineeKinds = ["Comment", "Private"];

    public static bool Covers(string table) => string.Equals(table, Table, StringComparison.OrdinalIgnoreCase);

    /// <param name="rows">The push's writer: a trainee's comment names a live CBT item, and staff never pin a trainee's comment.</param>
    /// <param name="now">The push's time, for a senior reviewer's ActiveUntil (B4.20); the current time when not given.</param>
    public static bool Allows(Account account, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows = null,
        DateTimeOffset? now = null)
    {
        if (account.UserUid is not { } me) return false;
        if (account.AccessLevel == AccessLevel.Trainee) return TraineeAllows(me, merged, stored, storedPayload, rows);
        if (!AccessLevel.IsStaff(account.AccessLevel)) return false;
        var row = SyncPayload.Row(merged);
        // B4.20: a comment on a test in progress is written only by those who worked on it and those who may review it.
        if (rows is not null && !(stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload))
            && !ReviewWriteCheck.MayCommentOnDraft(account, row, rows, now ?? DateTimeOffset.UtcNow)) return false;
        if (stored is null || storedPayload is null) return SyncPayload.LinkUid(row, UserColumn) == me;

        var before = SyncPayload.Row(storedPayload);
        if (!stored.Deleted && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)) return true;
        if (SyncPayload.Canonical(row[UserColumn]) != SyncPayload.Canonical(before[UserColumn])) return false;   // the author never changes
        var author = SyncPayload.LinkUid(before, UserColumn);
        var isAuthor = author is not null && author == me;
        // A deleted comment comes back changed only from its author; an administrator brings back another's only as it was, and
        // never a trainee's (staff never write a trainee's rows, D338).
        if (stored.Deleted)
            return isAuthor || (account.AccessLevel == AccessLevel.Administrator && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)
                                && (author is null || (rows is not null && IsStaffAccount(rows, author))));
        if (isAuthor) return true;

        // Staff read a trainee's questions but never change them, a pin included (D338): only a live staff author's comment is pinned.
        if (author is not null && (rows is null || !IsStaffAccount(rows, author))) return false;
        // Another staff account pins or unpins: only Kind changes, between Comment and Pinned.
        if (!PinKinds.Contains(Text(before, KindColumn)) || !PinKinds.Contains(Text(row, KindColumn))) return false;
        var columns = row.Select(p => p.Key).Union(before.Select(p => p.Key)).Where(c => c != KindColumn).ToList();
        return columns.All(c => SyncPayload.Canonical(row[c]) == SyncPayload.Canonical(before[c]))
               && SyncPayload.Canonical(SyncPayload.Children(merged)) == SyncPayload.Canonical(SyncPayload.Children(storedPayload));
    }

    /// <summary>
    /// A trainee's comment (D338): in its own name, a question or a private note on a live CBT item, without children; an edit only
    /// of its own live comment, which stays such a comment. Sending back the stored row unchanged is no change.
    /// </summary>
    private static bool TraineeAllows(string me, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        if (rows is null) return false;
        if (stored is not null && storedPayload is not null)
        {
            // Only its own question or note on a CBT item: never a comment it wrote elsewhere as staff before (a changed access level).
            if (stored.Deleted || stored.OwnerUid != me || !IsTraineeComment(SyncPayload.Row(storedPayload), me)) return false;
            if (SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)) return true;
        }
        var row = SyncPayload.Row(merged);
        if (!IsTraineeComment(row, me)) return false;
        if (SyncPayload.Children(merged) is { Count: > 0 }) return false;
        if (Text(row, BodyColumn) is { Length: > MaxBodyLength }) return false;
        return Text(row, EntityColumn) is { Length: > 0 } entity && rows.Find(entity) is { Deleted: false } item
               && string.Equals(item.Table, TraineeEntityTable, StringComparison.Ordinal);
    }

    /// <summary>True when <paramref name="row"/> is <paramref name="me"/>'s question or private note on a CBT item.</summary>
    private static bool IsTraineeComment(JsonObject row, string me) =>
        SyncPayload.LinkUid(row, UserColumn) == me && string.Equals(Text(row, EntityNameColumn), TraineeEntity, StringComparison.Ordinal)
        && TraineeKinds.Contains(Text(row, KindColumn));

    /// <summary>True when the live synced <c>Users</c> record <paramref name="uid"/> is an administrator's or a physicist's.</summary>
    public static bool IsStaffAccount(IRowWriter rows, string uid) =>
        rows.Find(uid) is { Deleted: false } user && string.Equals(user.Table, "Users", StringComparison.OrdinalIgnoreCase)
        && AccessLevel.IsStaff(AccessLevel.FromPayload(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject())["AccessLevel"]));

    /// <summary>
    /// The role of a comment just written by <paramref name="account"/> (D338, <see cref="CommentRole"/>): in its own name, a
    /// staff account's comment or pinned comment on a CBT item is an answer and a trainee's comment there a question; anything else it
    /// writes in its own name is <see cref="CommentRole.Other"/>. Null (the role stays) when another account wrote it (a pin, a restore).
    /// </summary>
    public static CommentRole? RoleOnWrite(Account account, JsonObject row)
    {
        if (account.UserUid is not { } me || SyncPayload.LinkUid(row, UserColumn) != me) return null;
        if (!string.Equals(Text(row, EntityNameColumn), TraineeEntity, StringComparison.Ordinal)) return CommentRole.Other;
        if (AccessLevel.IsStaff(account.AccessLevel)) return PinKinds.Contains(Text(row, KindColumn)) ? CommentRole.StaffAnswer : CommentRole.Other;
        return account.AccessLevel == AccessLevel.Trainee && Text(row, KindColumn) == "Comment" ? CommentRole.Question : CommentRole.Other;
    }

    /// <summary>The CBT item a comment is on, or null for a comment on anything else.</summary>
    public static string? ItemOf(JsonObject row) =>
        string.Equals(Text(row, EntityNameColumn), TraineeEntity, StringComparison.Ordinal) ? Text(row, EntityColumn) : null;

    /// <summary>
    /// True when <paramref name="account"/> may delete the stored comment: a trainee only its own (D338); a staff account its own, an
    /// administrator any, or any staff account when
    /// the comment's record is really deleted on the service (already, or by a member of the same delete group, which is accepted
    /// or refused whole). A refused delete of the record, or a delete marker for a record the service does not hold, does not count.
    /// </summary>
    public static bool MayDelete(Account account, StoredRow stored, IRowWriter? rows, IReadOnlySet<string>? deletedWith)
    {
        if (account.AccessLevel == AccessLevel.Trainee)
            return account.UserUid is { } own && stored.OwnerUid == own && IsTraineeComment(SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject()), own);
        if (!AccessLevel.IsStaff(account.AccessLevel)) return false;
        if (account.AccessLevel == AccessLevel.Administrator) return true;
        if (account.UserUid is { } me && stored.OwnerUid == me) return true;
        if (rows is null || EntityOf(stored) is not { } entity || entity == stored.Uid) return false;
        return rows.Find(entity) switch
        {
            { Deleted: true } => true,
            { Deleted: false } live => deletedWith?.Contains(live.Uid) == true,
            null => false
        };
    }

    /// <summary>The Uid of the record a stored comment is on, or null.</summary>
    public static string? EntityOf(StoredRow stored) =>
        Text(SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject()), EntityColumn) is { Length: > 0 } uid ? uid : null;

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
