using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Data;

/// <summary>
/// One record in the row store (design §10.1): the latest version of a record table's row, by Uid, with the columns the
/// service derives on push so a pull is a plain query: the site it belongs to (<see cref="SiteUid"/>), the record it
/// belongs to for delete groups (<see cref="ParentUid"/>), the account that owns it (<see cref="OwnerUid"/>), the record
/// its client visibility follows (<see cref="VisibleVia"/>), its natural key and whether a client account may see it.
/// </summary>
public sealed record StoredRow(
    string Table,
    string Uid,
    long Seq,
    string? SiteUid,
    string? ParentUid,
    string? OwnerUid,
    string? VisibleVia,
    string? NaturalKey,
    bool ClientVisible,
    bool Deleted,
    string? DeleteGroup,
    string PayloadHash,
    string Payload,
    DateTimeOffset ChangedAt,
    DateTimeOffset DeviceChangedAt,
    string ChangedBy,
    string DeviceUid);

/// <summary>One page of rows in <c>Seq</c> order, and whether more follow it.</summary>
public sealed record RowPage(IReadOnlyList<StoredRow> Rows, bool More);

/// <summary>Where a record is, whose it is, its parent and whether it is deleted, without its payload.</summary>
public sealed record RowHead(string Table, string? OwnerUid, bool Deleted, string? ParentUid);

/// <summary>
/// What a client or trainee account may pull (§10.2): records of its sites in <see cref="SiteTables"/>, every record of
/// <see cref="GlobalTables"/>, and the rows it owns. A trainee account (D338) also reads every record of
/// <see cref="ReadTables"/> (the CBT library) and, with <see cref="StaffAnswers"/>, the staff answers on the CBT items it asked about
/// (<see cref="CommentMark"/>). Null scope: everything (staff).
/// </summary>
public sealed record RowScope(
    IReadOnlyCollection<string> SiteUids,
    IReadOnlyCollection<string> SiteTables,
    IReadOnlyCollection<string> GlobalTables,
    string? OwnerUid,
    IReadOnlyCollection<string>? ReadTables = null,
    bool StaffAnswers = false)
{
    /// <summary>Staff-only tables: none of their rows is in any account's scope, a row the account owns included (Q14, Q16).</summary>
    public IReadOnlyCollection<string> StaffOnlyTables { get; init; } = [];

    /// <summary>True when the account reads every record of <paramref name="table"/> (a trainee's CBT library, read-only).</summary>
    public bool ReadsWhole(string table) => ReadTables?.Contains(table, StringComparer.OrdinalIgnoreCase) == true;
}

/// <summary>A sync conflict the server recorded (§8.6): who lost what to which version.</summary>
public sealed record ConflictEntry(
    DateTimeOffset At,
    string Table,
    string Uid,
    string Kind,
    long? WinnerSeq,
    string? WinnerChangedBy,
    string? WinnerDeviceUid,
    string LoserPayload,
    DateTimeOffset LoserChangedAt,
    string LoserChangedBy,
    string LoserDeviceUid);

/// <summary>
/// The master database's storage (design §3 R4, §10.1): sequence counter, backup, health, and the rows with their history,
/// conflicts and pushed batches. Implementations: <see cref="SqliteRowStore"/> first, PostgreSQL later if hosting needs it.
/// The rules live in the push and pull services; a store only reads and writes.
/// </summary>
public interface IRowStore
{
    /// <summary>Takes the next server sequence number (<c>Seq</c>). Numbers are never reused and never skip under concurrency.</summary>
    long AllocateSeq();

    /// <summary>The last number given out; 0 on a new store.</summary>
    long CurrentSeq();

    /// <summary>True when the store answers a simple query.</summary>
    bool IsHealthy();

    /// <summary>Writes a consistent copy of the store to a new file.</summary>
    void BackupTo(string destinationFile);

    /// <summary>
    /// Starts the one write transaction at a time (§6.2: pushes are serialised, so sequence numbers commit in order and a
    /// pull never skips a lower number that commits later). Blocks until the previous writer has finished.
    /// </summary>
    IRowWriter BeginWrite();

    /// <summary>The record, live or deleted, or null.</summary>
    StoredRow? Find(string uid);

    /// <summary>The record's table, owner, parent and deleted state, read without its payload; null when there is none.</summary>
    RowHead? FindHead(string uid);

    /// <summary>Rows with <c>Seq</c> after <paramref name="after"/> in <c>Seq</c> order, at most <paramref name="limit"/>, within <paramref name="scope"/>, of <paramref name="table"/> only when it is given.</summary>
    IReadOnlyList<StoredRow> ReadAfter(long after, int limit, RowScope? scope, string? table = null);

    /// <summary>
    /// The same as a page: at most <paramref name="take"/> rows, and it stops before the row that takes the payloads over
    /// <paramref name="maxBytes"/> (at least one row). <see cref="RowPage.More"/> says that rows are left.
    /// </summary>
    RowPage ReadPage(long after, int take, long maxBytes, RowScope? scope, string? table = null);

    /// <summary>The live records of <paramref name="table"/> that belong to the site (the email bridge reads a site's contacts, MSG.20).</summary>
    IReadOnlyList<StoredRow> LiveOfSite(string table, string siteUid);

    /// <summary>The live (not deleted) records of one table, in <c>Seq</c> order (the calendar feed reads tasks and sites).</summary>
    IReadOnlyList<StoredRow> LiveRows(string table);

    /// <summary>
    /// The live records of one table with only some columns of their rows read in SQL (no payload is loaded), in <c>Seq</c> order: for a pass that
    /// looks at many rows and needs a few of them whole (the send-later pass).
    /// </summary>
    IReadOnlyList<RowStub> LiveStubs(string table, params string[] columns) => LiveRows(table).Select(r => RowStub.From(r, columns)).ToList();

    /// <summary>A comment's mark (<see cref="IRowWriter.MarkComment"/>), or null.</summary>
    CommentMark? FindCommentMark(string uid);

    /// <summary>The expiring link whose secret has this hash (Q87, Q91), working or ended; null for none.</summary>
    Links.ExpiringLinkRow? FindLinkByHash(string tokenHash);

    /// <summary>The expiring links with an end date after <paramref name="at"/>, newest first.</summary>
    IReadOnlyList<Links.ExpiringLinkRow> LinksEndingAfter(DateTimeOffset at);

    /// <summary>True when a live record in <paramref name="scope"/> (visible to a client account) names the file.</summary>
    bool IsFileInScope(string sha256, RowScope scope);

    /// <summary>The live records in <paramref name="scope"/> that name the file: for an account with an area (Q77), which must be judged record by record.</summary>
    IReadOnlyList<StoredRow> WithFileInScope(string sha256, RowScope scope);
}

/// <summary>A record seen through a few columns of its row: its Uid, Seq and owner, and the text of each asked column (null when empty).</summary>
public sealed record RowStub(string Uid, long Seq, string? OwnerUid, IReadOnlyList<string?> Values)
{
    public string? this[int index] => Values[index];

    public static RowStub From(StoredRow row, string[] columns)
    {
        var fields = System.Text.Json.Nodes.JsonNode.Parse(row.Payload)?["row"] as System.Text.Json.Nodes.JsonObject;
        return new RowStub(row.Uid, row.Seq, row.OwnerUid, columns.Select(c => fields?[c] is System.Text.Json.Nodes.JsonValue v ? v.ToString() : null).ToList());
    }
}

/// <summary>The serialised write transaction of <see cref="IRowStore.BeginWrite"/>. Disposing without <see cref="Commit"/> rolls back.</summary>
public interface IRowWriter : IDisposable
{
    long AllocateSeq();

    StoredRow? Find(string uid);

    /// <summary>The record's table, owner and deleted state, read without its payload; null when there is none.</summary>
    RowHead? FindHead(string uid);

    /// <summary>Inserts or replaces the record and the list of files it names.</summary>
    void Put(StoredRow row, IReadOnlyCollection<string>? fileHashes);

    /// <summary>Keeps a version that is replaced or that lost (§8.1, §8.2: every accepted version is kept).</summary>
    void AddHistory(StoredRow version, string reason, DateTimeOffset recordedAt);

    /// <summary>True when an earlier version of the record had the text <paramref name="value"/> in <paramref name="column"/>.</summary>
    bool HadValue(string uid, string column, string value);

    /// <summary>The payload the record had at version <paramref name="seq"/>: the stored one or a kept earlier one; null when it is not known.</summary>
    string? PayloadAt(string uid, long seq);

    /// <summary>The Uids of the records of <paramref name="table"/> whose link <paramref name="column"/> was <paramref name="targetUid"/> in a kept earlier version.</summary>
    IReadOnlyList<string> EverNaming(string table, string column, string targetUid);

    void AddConflict(ConflictEntry conflict);

    /// <summary>The records whose <c>ParentUid</c> is <paramref name="parentUid"/>, live or deleted.</summary>
    IReadOnlyList<StoredRow> Children(string parentUid);

    /// <summary>The live records of <paramref name="table"/> under <paramref name="parentUid"/>, with only some columns of their rows read (see <see cref="IRowStore.LiveStubs"/>).</summary>
    IReadOnlyList<RowStub> ChildStubs(string parentUid, string table, params string[] columns) =>
        Children(parentUid).Where(r => !r.Deleted && string.Equals(r.Table, table, StringComparison.OrdinalIgnoreCase)).Select(r => RowStub.From(r, columns)).ToList();

    IReadOnlyList<StoredRow> InDeleteGroup(string deleteGroup);

    /// <summary>The live records that point at <paramref name="uid"/> through one of <paramref name="links"/> (§8.4).</summary>
    IReadOnlyList<StoredRow> LiveReferrers(string uid, IReadOnlyList<RequiredLink> links);

    /// <summary>A live record of <paramref name="table"/> with the natural key, other than <paramref name="exceptUid"/>.</summary>
    /// <summary>
    /// The Uids of the live rows of <paramref name="table"/> whose <paramref name="column"/> (of the row, or of a row of its aggregate
    /// child <paramref name="childTable"/>) names one of <paramref name="uids"/>, as a link or as plain text. No payload leaves the store.
    /// </summary>
    IReadOnlyList<string> LiveNaming(string table, string? childTable, string column, IReadOnlyCollection<string> uids);

    StoredRow? LiveWithKey(string table, string naturalKey, string exceptUid);

    /// <summary>
    /// The numbers (<c>Number</c>) given out in <paramref name="table"/>, of rows of <paramref name="kind"/> (<c>Kind</c>) when it is given: deleted rows
    /// count too, so a number is never given out twice. Two short values are read in SQL, never a payload.
    /// </summary>
    IReadOnlyList<(string Uid, long Number)> NumbersOf(string table, string? kind);

    /// <summary>
    /// True while the store can still be in the founding upload of <paramref name="deviceUid"/> (Q93): no push came that was not part of one
    /// (<see cref="EndFounding"/>), and no row comes from another device.
    /// </summary>
    bool IsFounding(string deviceUid);

    /// <summary>Notes, once and for good, that the founding upload is over: a push came that was not part of it.</summary>
    void EndFounding();

    /// <summary>
    /// How many records of <paramref name="table"/> the client account <paramref name="changedBy"/> (username) added at or after
    /// <paramref name="since"/> (service time, <see cref="LogClientWrite"/>), and their files' bytes: a client's daily limit (D309).
    /// </summary>
    (int Rows, long Bytes) AddedBy(string table, string changedBy, DateTimeOffset since);

    /// <summary>Notes a client account's accepted insert at the service's time <paramref name="at"/>, for <see cref="AddedBy"/>.</summary>
    void LogClientWrite(string table, string changedBy, long bytes, DateTimeOffset at);


    /// <summary>
    /// Notes a written comment's role (D338, <see cref="CommentMark"/>): the first write sets its Seq and CBT item; a later
    /// write keeps them and only moves the role (<see cref="CommentMarks.Next"/>).
    /// </summary>
    void MarkComment(string uid, long seq, string? itemUid, CommentRole? role);

    CommentMark? FindCommentMark(string uid);

    /// <summary>The records whose client visibility follows <paramref name="uid"/> (§10.2, <c>Col&gt;Table</c> filters).</summary>
    IReadOnlyList<StoredRow> VisibleVia(string uid);

    /// <summary>Sets <c>SiteUid</c> on every descendant (by <c>ParentUid</c>) of the record, after the record moved site (§6.5).</summary>
    void MoveDescendants(string uid, string? siteUid);

    /// <summary>The records under a site, live or deleted (a site was merged or a merge was undone, Q72).</summary>
    IReadOnlyList<string> UidsOfSite(string siteUid);

    /// <summary>The Uids of the live records of <paramref name="table"/>; no payload is read.</summary>
    IReadOnlyList<string> LiveUidsOf(string table);

    /// <summary>One expiring link (Q87, Q91), and those with an end date after a time.</summary>
    Links.ExpiringLinkRow? FindLink(string uid);

    IReadOnlyList<Links.ExpiringLinkRow> LinksEndingAfter(DateTimeOffset at);

    /// <summary>Inserts or replaces an expiring link. The caller numbers a change in the same transaction, so the restore marker sees it.</summary>
    void PutLink(Links.ExpiringLinkRow link);

    /// <summary>The answers through links that nobody decided yet, and the bytes of their files.</summary>
    (int Count, long Bytes) WaitingLinkAnswers();

    /// <summary>True when a live record names the stored file.</summary>
    bool IsFileNamed(string sha256);

    /// <summary>Sets <c>SiteUid</c> on one record.</summary>
    void SetSite(string uid, string siteUid);

    string? BatchResponse(string deviceUid, string batchId);

    void SaveBatch(string deviceUid, string batchId, string accountUid, string response, DateTimeOffset at);

    /// <summary>Marks a point to go back to: one change of a batch is all-or-nothing (a refused restore leaves nothing).</summary>
    void Savepoint(string name);

    void RollbackTo(string name);

    void Release(string name);

    /// <summary>
    /// Keeps the account of a synced <c>Users</c> record in step (design §10.3, D147): matched by its Uid, else (the bootstrap
    /// administrator, before the founding upload) by username; a new account gets an unusable password and must change it.
    /// A deleted or suspended record (<paramref name="disabled"/>, ADM.03) disables its account and revokes its devices; a
    /// lifted suspension enables it again without its old devices. <paramref name="activeUntil"/> is the record's last day
    /// to sign in (ADM.10). Returns false when the access level is not one the service knows.
    /// </summary>
    bool SyncAccount(string userUid, string username, string accessLevel, bool disabled, DateOnly? activeUntil, DateTimeOffset now);

    /// <summary>Flags client accounts to pull their whole scope again (§6.5): one account by its <c>Users</c> Uid, or all.</summary>
    void RequireScopeReset(string? userUid);

    /// <summary>Flags the client accounts with an area (Q77) to pull their whole scope again: a record moved in or out of some area.</summary>
    void RequireAreaReset();

    void Commit();
}

/// <summary>
/// A comment's role, fixed by the account that wrote it at the time it wrote it (D338): a trainee pulls the staff answers on a
/// CBT item where it asked a question, written after that question. Fixing the role at write time means a later change of an account's
/// access level never turns a trainee's old question into an answer, and never stops the deletes of an answer.
/// </summary>
public enum CommentRole
{
    /// <summary>Anything else: a trainee pulls nothing of it.</summary>
    Other = 0,
    /// <summary>A staff account's comment or pinned comment on a CBT item, in its own name.</summary>
    StaffAnswer = 1,
    /// <summary>Was a staff answer, then changed (made private, moved): a trainee that had it gets a delete.</summary>
    WithdrawnAnswer = 2,
    /// <summary>A trainee's question on a CBT item (stays so, even made private): its author pulls the later answers there.</summary>
    Question = 3,
}

/// <summary>A comment's mark: the Seq it was first written at, the CBT item it was first written on, and its role.</summary>
public sealed record CommentMark(long FirstSeq, string? ItemUid, CommentRole Role);

/// <summary>The role rules of <see cref="CommentMark"/>.</summary>
public static class CommentMarks
{
    /// <summary>
    /// The role after a write that found the role <paramref name="written"/> (null: written by another account, which keeps the role) on
    /// <paramref name="itemUid"/>. An answer moved off its first item is withdrawn; a question stays a question.
    /// </summary>
    public static CommentRole Next(CommentMark? before, string? itemUid, CommentRole? written)
    {
        if (before is null) return written ?? CommentRole.Other;
        if (written is not { } role || before.Role == CommentRole.Question) return before.Role;
        if (role == CommentRole.StaffAnswer && !string.Equals(before.ItemUid, itemUid, StringComparison.Ordinal)) role = CommentRole.Other;
        if (role == CommentRole.Question && before.Role != CommentRole.Other) role = CommentRole.Other;
        return role == CommentRole.Other && before.Role is CommentRole.StaffAnswer or CommentRole.WithdrawnAnswer ? CommentRole.WithdrawnAnswer : role;
    }
}
