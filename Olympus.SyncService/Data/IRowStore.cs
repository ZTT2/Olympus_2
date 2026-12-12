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

/// <summary>
/// What a client account may pull (§10.2): records of its sites in <see cref="SiteTables"/>, every record of
/// <see cref="GlobalTables"/>, and the rows it owns. Null scope: everything (staff).
/// </summary>
public sealed record RowScope(
    IReadOnlyCollection<string> SiteUids,
    IReadOnlyCollection<string> SiteTables,
    IReadOnlyCollection<string> GlobalTables,
    string? OwnerUid);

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

    /// <summary>Rows with <c>Seq</c> after <paramref name="after"/> in <c>Seq</c> order, at most <paramref name="limit"/>, within <paramref name="scope"/>.</summary>
    IReadOnlyList<StoredRow> ReadAfter(long after, int limit, RowScope? scope);

    /// <summary>The live records of <paramref name="table"/> that belong to the site (the email bridge reads a site's contacts, MSG.20).</summary>
    IReadOnlyList<StoredRow> LiveOfSite(string table, string siteUid);

    /// <summary>The live (not deleted) records of one table, in <c>Seq</c> order (the calendar feed reads tasks and sites).</summary>
    IReadOnlyList<StoredRow> LiveRows(string table);

    /// <summary>True when a live record in <paramref name="scope"/> (visible to a client account) names the file.</summary>
    bool IsFileInScope(string sha256, RowScope scope);
}

/// <summary>The serialised write transaction of <see cref="IRowStore.BeginWrite"/>. Disposing without <see cref="Commit"/> rolls back.</summary>
public interface IRowWriter : IDisposable
{
    long AllocateSeq();

    StoredRow? Find(string uid);

    /// <summary>Inserts or replaces the record and the list of files it names.</summary>
    void Put(StoredRow row, IReadOnlyCollection<string>? fileHashes);

    /// <summary>Keeps a version that is replaced or that lost (§8.1, §8.2: every accepted version is kept).</summary>
    void AddHistory(StoredRow version, string reason, DateTimeOffset recordedAt);

    void AddConflict(ConflictEntry conflict);

    /// <summary>The records whose <c>ParentUid</c> is <paramref name="parentUid"/>, live or deleted.</summary>
    IReadOnlyList<StoredRow> Children(string parentUid);

    IReadOnlyList<StoredRow> InDeleteGroup(string deleteGroup);

    /// <summary>The live records that point at <paramref name="uid"/> through one of <paramref name="links"/> (§8.4).</summary>
    IReadOnlyList<StoredRow> LiveReferrers(string uid, IReadOnlyList<RequiredLink> links);

    /// <summary>A live record of <paramref name="table"/> with the natural key, other than <paramref name="exceptUid"/>.</summary>
    StoredRow? LiveWithKey(string table, string naturalKey, string exceptUid);

    /// <summary>
    /// How many records of <paramref name="table"/> the client account <paramref name="changedBy"/> (username) added at or after
    /// <paramref name="since"/> (service time, <see cref="LogClientWrite"/>), and their files' bytes: a client's daily limit (D309).
    /// </summary>
    (int Rows, long Bytes) AddedBy(string table, string changedBy, DateTimeOffset since);

    /// <summary>Notes a client account's accepted insert at the service's time <paramref name="at"/>, for <see cref="AddedBy"/>.</summary>
    void LogClientWrite(string table, string changedBy, long bytes, DateTimeOffset at);

    /// <summary>The records whose client visibility follows <paramref name="uid"/> (§10.2, <c>Col&gt;Table</c> filters).</summary>
    IReadOnlyList<StoredRow> VisibleVia(string uid);

    /// <summary>Sets <c>SiteUid</c> on every descendant (by <c>ParentUid</c>) of the record, after the record moved site (§6.5).</summary>
    void MoveDescendants(string uid, string? siteUid);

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

    void Commit();
}
