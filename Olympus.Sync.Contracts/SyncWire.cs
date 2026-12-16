using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>Change operations on the wire (§6.2, §6.3).</summary>
public static class SyncOp
{
    public const string Upsert = "upsert";
    public const string Delete = "delete";
}

/// <summary>
/// <c>POST /sync/push</c> body (§6.2). <see cref="BatchId"/> is <c>&lt;device uid&gt;:&lt;n&gt;</c>; a repeated batch gets the stored
/// answer. Up to <see cref="MaxUpserts"/> upserts, parents before children; a delete group is never split, so its markers
/// may take the batch past that, up to <see cref="MaxDeleteMarkers"/> markers.
/// </summary>
/// <param name="Founding">True only in the founding upload: the computer worked alone until now, so its quotes and invoices keep the numbers it gave them, however high (Q93). The service believes it only while no other device has written anything and no push came without it.</param>
public sealed record PushRequest(string? BatchId, int CatalogueVersion, IReadOnlyList<PushChange>? Changes, bool Founding = false)
{
    public const int MaxUpserts = 200;
    public const int MaxDeleteMarkers = 2000;

    /// <summary>
    /// The size of the upsert payloads (as JSON text) a batch is packed under, so a few large attachments never make a batch
    /// the service refuses (its <c>Sync:MaxPushBytes</c> defaults to 32 MB). A batch holds at least one record; a single
    /// record over this size (several large attachments on one task) is held back and listed as too large (Stage 5, D211).
    /// </summary>
    public const int MaxBatchBytes = 20 * 1024 * 1024;
}

/// <summary>
/// One change. An upsert sends the root's columns in <see cref="Row"/> (a partial row is merged into the stored one) and,
/// for an aggregate, all its children in <see cref="Children"/>. A delete sends only the marker: Uid, <see cref="BaseSeq"/>
/// and <see cref="ParentUid"/> (the delete group's chain). <see cref="BaseSeq"/> null: never accepted by the server.
/// <see cref="ChangedAt"/> is already corrected by the clock offset from <c>hello</c> (§8.1).
/// <see cref="DataVersion"/> is set when the record was changed before the app, updated since, pulled everything again: the catalogue
/// version its data was pulled with, so the service can tell a value the earlier version dropped from one the user took away.
/// <see cref="Ended"/> names the merges and archives of a site or unit that were undone (D361).
/// </summary>
public sealed record PushChange(
    string? Table,
    string? Uid,
    string? Op,
    long? BaseSeq,
    DateTimeOffset ChangedAt,
    JsonObject? Row = null,
    JsonObject? Children = null,
    string? ParentUid = null,
    bool InsertOnly = false,
    int? DataVersion = null,
    IReadOnlyList<EndedState>? Ended = null);

/// <summary>Per-change answers (§6.2).</summary>
public static class ChangeStatus
{
    public const string Accepted = "accepted";
    public const string Lost = "lost";
    public const string Rejected = "rejected";
    public const string Skipped = "skipped";
    public const string Retry = "retry";
}

/// <summary>Why a change was rejected, skipped or retried (§6.2, §8).</summary>
public static class ChangeReason
{
    public const string SignedConflict = "signed conflict";
    public const string AmendmentConflict = "amendment conflict";
    public const string SeedConflict = "seed conflict";
    public const string AppendOnly = "append only";
    public const string SignedDelete = "signed delete";
    public const string StaleDelete = "stale delete";
    /// <summary>A delete refused because a live record outside the group still points at a member through a required link (§8.4).</summary>
    public const string StillLinked = "still linked";
    /// <summary>An undo of imported past results refused because something uses one of the import's tests (Q37).</summary>
    public const string ImportUsed = "import used";
    public const string Duplicate = "duplicate";
    /// <summary>The number an issued quote or invoice came with is too far above the last one of its series (Q93).</summary>
    public const string NumberTooHigh = "number too high";
    public const string UpgradeRequired = "upgrade required";
    public const string Forbidden = "forbidden";
    public const string Invalid = "invalid";
    public const string AlreadyPresent = "already present";
    public const string ParentDeleted = "parent deleted";
    public const string MissingParent = "missing parent";
    /// <summary>A file inside the row (a BLOB column) is over <see cref="SyncPayload.MaxBlobColumnBytes"/> (§9 item 5, D203).</summary>
    public const string TooLarge = "too large";
}

/// <summary>
/// The answer to one change. <see cref="Payload"/> is the server's current payload for <c>lost</c>, for a rejection that
/// carries one and for an accepted change of which the service kept a value; <see cref="Restored"/> is the whole restored group for a rejected delete (§8.4); <see cref="OtherUid"/> is the
/// existing record (duplicate) or the missing parent (retry).
/// </summary>
public sealed record ChangeResult(
    string Uid,
    string Status,
    long? Seq = null,
    string? Reason = null,
    JsonObject? Payload = null,
    IReadOnlyList<PulledChange>? Restored = null,
    string? OtherUid = null);

public sealed record PushResponse(string BatchId, IReadOnlyList<ChangeResult> Results);

/// <summary>
/// One change in a pull page (§6.3): the latest version of a record. A delete carries no payload. A client account also
/// gets a delete for a record that left its scope or its row filter (§6.5, §10.2).
/// </summary>
public sealed record PulledChange(
    string Table,
    string Uid,
    long Seq,
    string Op,
    DateTimeOffset ChangedAt,
    string? ChangedBy = null,
    JsonObject? Row = null,
    JsonObject? Children = null);

/// <summary><c>GET /sync/pull?after=&amp;limit=</c> answer: changes in <c>Seq</c> order; <see cref="More"/> when the page is full.</summary>
public sealed record PullResponse(IReadOnlyList<PulledChange> Changes, bool More, long LastSeq);
