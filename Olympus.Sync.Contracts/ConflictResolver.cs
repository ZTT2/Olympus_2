using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>The server's current version of a record, as the resolver sees it.</summary>
public sealed record StoredRecord(long Seq, bool Deleted, DateTimeOffset ChangedAt, JsonObject Payload, string PayloadHash);

/// <summary>An incoming upsert after merging into the stored payload (§6.2 partial rows): the payload the record would get.</summary>
public sealed record IncomingRecord(long? BaseSeq, DateTimeOffset ChangedAt, JsonObject Payload, string PayloadHash, bool InsertOnly = false);

/// <summary>
/// The resolver's answer. <see cref="Status"/> is a <see cref="ChangeStatus"/> value; <c>accepted</c> with
/// <see cref="Unchanged"/> keeps the current <c>Seq</c> (identical payload, §6.2). <see cref="Restores"/>: the record is
/// <c>Deleted</c> and the upsert brings its delete group back (§8.4). <see cref="Overwrites"/>: a conflict the incoming change
/// won; the version it replaces goes to <c>RowHistory</c> and <c>Conflicts</c> (§8.1).
/// </summary>
public sealed record Resolution(string Status, string? Reason = null, bool Unchanged = false, bool Restores = false, bool Overwrites = false)
{
    public static readonly Resolution Accept = new(ChangeStatus.Accepted);
    public static readonly Resolution NoChange = new(ChangeStatus.Accepted, Unchanged: true);
    public static readonly Resolution Lose = new(ChangeStatus.Lost);

    public static Resolution Reject(string reason) => new(ChangeStatus.Rejected, reason);
}

/// <summary>One member of a delete group (§8.4): the marker's <see cref="BaseSeq"/> and the server's version, if any.</summary>
public sealed record DeleteMember(TableDef Table, string Uid, long? BaseSeq, StoredRecord? Stored);

/// <summary>
/// The pure conflict rules of design OLY-19 §8 (rev. 2 U2: whole-record last write wins). The sync service checks access,
/// catalogue versions, parents and natural keys before it asks; the resolver decides only between the incoming change and
/// the stored version. One answer per case; <c>ConflictResolverTests</c> holds the table.
/// </summary>
public static class ConflictResolver
{
    /// <summary>How far ahead of the server's clock a change time may be (§8.1); later times count as the server's time.</summary>
    public static readonly TimeSpan MaxClockLead = TimeSpan.FromMinutes(5);

    /// <summary>The time the server stores and compares (§8.1): clamped to the server's clock plus five minutes, in whole milliseconds, UTC.</summary>
    public static DateTimeOffset ClampChangedAt(DateTimeOffset changedAt, DateTimeOffset serverNow)
    {
        var limit = serverNow + MaxClockLead;
        var t = changedAt > limit ? serverNow : changedAt;
        return Milliseconds(t);
    }

    public static DateTimeOffset Milliseconds(DateTimeOffset t)
    {
        var utc = t.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
    }

    /// <summary>True when the table has a lock predicate and the payload's root meets it (signed, Approved, published).</summary>
    public static bool IsLocked(TableDef table, JsonObject payload) =>
        table.Lock is { } rule && rule.Matches(SyncPayload.Row(payload));

    /// <summary>The record version (§8.2): the version column, 1 when absent.</summary>
    public static long VersionOf(TableDef table, JsonObject payload) =>
        table.VersionColumn is { } column ? SyncPayload.Integer(SyncPayload.Row(payload), column) ?? 1 : 1;

    /// <summary>Decides an upsert (§8.1–§8.3, §8.4 restore, §14.3 insert-only).</summary>
    public static Resolution ResolveUpsert(TableDef table, IncomingRecord incoming, StoredRecord? stored)
    {
        if (stored is null) return Resolution.Accept;                                                  // a new record
        if (incoming.InsertOnly) return new Resolution(ChangeStatus.Skipped, ChangeReason.AlreadyPresent); // never overwrites or restores
        if (stored.Deleted)
        {
            // An edit beats a delete (§8.4): the group comes back, always with a new Seq. The edit itself is then judged
            // against the version that comes back, so a draft edit of a deleted Approved design restores the Approved design
            // and loses to it (a draft never replaces a locked record), and an identical payload is simply restored.
            var judged = ResolveUpsert(table, incoming, stored with { Deleted = false });
            return judged.Unchanged ? Resolution.Accept with { Restores = true } : judged with { Restores = true };
        }
        if (incoming.PayloadHash == stored.PayloadHash) return Resolution.NoChange;

        // An insert the server never accepted counts as BaseSeq 0 (§8.3): a conflict against whatever is stored.
        var fastForward = incoming.BaseSeq is { } baseSeq && baseSeq == stored.Seq;

        // A locked row's lifecycle (retire, archive, back to Draft, D147): a change of only those columns is an ordinary edit.
        if (table.LifecycleColumns is not null && IsLocked(table, stored.Payload) && OnlyLifecycleChanged(table, incoming.Payload, stored.Payload))
            return fastForward ? Resolution.Accept : LastWriteWins(incoming, stored);

        switch (table.Group)
        {
            case SyncGroup.AppendOnly when table.Lock is null || IsLocked(table, stored.Payload):
                // Append-only (or published): never changed. A copy the server never accepted is a seed (first copy wins).
                return Resolution.Reject(incoming.BaseSeq is null ? ChangeReason.SeedConflict : ChangeReason.AppendOnly);

            case SyncGroup.LockedRecords:
                return ResolveLocked(table, incoming, stored, fastForward);
        }

        return fastForward ? Resolution.Accept : LastWriteWins(incoming, stored);
    }

    /// <summary>
    /// Decides a delete group (§8.4). <paramref name="members"/> start with the group's top record. Accepted only when every
    /// live member is unchanged since the deleting installation saw it, the group covers every live descendant the server holds
    /// (<paramref name="liveDescendantsOutsideGroup"/> is empty), no member or descendant is a locked record of a table that
    /// refuses to delete them (D-6; D147: not shielding designs) and the top is not an append-only record. Members the server
    /// doesn't hold or has already deleted change nothing; a group with no live member is accepted unchanged.
    /// </summary>
    public static Resolution ResolveDeleteGroup(IReadOnlyList<DeleteMember> members, IReadOnlyList<DeleteMember> liveDescendantsOutsideGroup)
    {
        var live = members.Where(m => m.Stored is { Deleted: false }).ToList();
        if (live.Count == 0) return Resolution.NoChange;

        // A locked record anywhere under the group refuses it as a signed delete, marked or not (§8.4, D-6).
        if (live.Concat(liveDescendantsOutsideGroup).Any(m => m.Table.RefuseLockedDelete && m.Stored is { Deleted: false } && IsLocked(m.Table, m.Stored.Payload)))
            return Resolution.Reject(ChangeReason.SignedDelete);

        // Append-only rows (§8.3) go only with the record they belong to (a unit's QC records), never on their own; a draft
        // of a draftable group C table (a draft suite version) may be deleted.
        if (members.Count > 0 && members[0] is { Table.Group: SyncGroup.AppendOnly, Stored: { Deleted: false } top }
            && (members[0].Table.Lock is null || IsLocked(members[0].Table, top.Payload)))
            return Resolution.Reject(ChangeReason.AppendOnly);

        if (liveDescendantsOutsideGroup.Count > 0 || live.Any(m => m.BaseSeq != m.Stored!.Seq))
            return Resolution.Reject(ChangeReason.StaleDelete);
        return Resolution.Accept;
    }

    // §8.2. "Signed" is the table's lock predicate; "version" its version column.
    private static Resolution ResolveLocked(TableDef table, IncomingRecord incoming, StoredRecord stored, bool fastForward)
    {
        var incomingLocked = IsLocked(table, incoming.Payload);
        var storedLocked = IsLocked(table, stored.Payload);
        if (!storedLocked)
            return incomingLocked ? Resolution.Accept                                  // signed beats draft
                : fastForward ? Resolution.Accept : LastWriteWins(incoming, stored);   // draft against draft
        if (!incomingLocked) return Resolution.Lose;                                    // a draft never replaces a signed record

        var incomingVersion = VersionOf(table, incoming.Payload);
        var storedVersion = VersionOf(table, stored.Payload);
        if (incomingVersion == storedVersion + 1 && fastForward) return Resolution.Accept;   // an amendment on the latest version
        // Two installations signed the same draft offline. With a current BaseSeq it is an edit of the signed version itself.
        if (incomingVersion == 1 && storedVersion == 1 && !fastForward) return Resolution.Reject(ChangeReason.SignedConflict);
        return Resolution.Reject(ChangeReason.AmendmentConflict);
    }

    private static bool OnlyLifecycleChanged(TableDef table, JsonObject incoming, JsonObject stored)
    {
        if (SyncPayload.Canonical(SyncPayload.Children(incoming)) != SyncPayload.Canonical(SyncPayload.Children(stored))) return false;
        var a = SyncPayload.Row(incoming);
        var b = SyncPayload.Row(stored);
        foreach (var column in a.Select(p => p.Key).Union(b.Select(p => p.Key), StringComparer.Ordinal))
        {
            if (table.IsLifecycleColumn(column)) continue;
            if (SyncPayload.Canonical(a[column]) != SyncPayload.Canonical(b[column])) return false;
        }
        return true;
    }

    // §8.1: the later change wins; a tie goes to the incoming change (pushes are serialised).
    private static Resolution LastWriteWins(IncomingRecord incoming, StoredRecord stored) =>
        Milliseconds(incoming.ChangedAt) >= Milliseconds(stored.ChangedAt) ? Resolution.Accept with { Overwrites = true } : Resolution.Lose;
}
