using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The place of a site group that the sync service refused (a loop, a deleted parent, more than five levels: two computers can each make
/// half of it offline). A group the service knows goes back to the service's place with one message, and the rest of the save (a name, a
/// note, a kind) is sent again. A new group has no version there: it goes to the top here and is sent again, so it and its sites are never
/// left unsent. Also what else this computer does with the place in an answer of the service.
/// </summary>
internal static class SiteGroupRefusals
{
    private const string Table = "HealthSystems";
    private const string Parent = "ParentID";

    private static string? PlaceColumn(string table) => table switch { Table => Parent, "Sites" => "HealthSystemID", _ => null };

    private static bool IsAboutPlace(string table, string? reason, JsonObject? sent) =>
        table == Table && reason is ChangeReason.Invalid or ChangeReason.ParentDeleted && sent is not null && SyncPayload.LinkUid(sent, Parent) is not null;

    /// <summary>
    /// True when <paramref name="result"/> refuses the place of a group: the change stays in the outbox, with the service's place when nobody
    /// saved the group again meanwhile (<paramref name="moved"/>: the next answer settles it). It keeps the version it was made on, so against a
    /// later rename on another computer the last save counts. When that place is not here yet the change waits (<see cref="ReleaseHeld"/>).
    /// </summary>
    public static bool TakeBack(SqliteTransaction transaction, SyncTranslator translator, string table, ChangeResult result, JsonObject sentPayload, bool moved)
    {
        if (result.Status != ChangeStatus.Rejected || !IsAboutPlace(table, result.Reason, SyncPayload.Row(sentPayload))) return false;
        if (moved) return true;
        if (result.Payload is { } held)
        {
            if (!TakePlace(transaction, translator, SyncSchema.Find(table)!, result.Uid, sentPayload, held))
                Db.Execute(transaction, "UPDATE SyncOutbox SET State = 'Blocked', BlockReason = $r WHERE TableName = $t AND RowUid = $u", ("$r", result.Reason), ("$t", table), ("$u", result.Uid));
            return true;
        }

        MergedLinks.Tracked(transaction, () => Db.Execute(transaction, "UPDATE HealthSystems SET ParentID = NULL WHERE Uid = $u", ("$u", result.Uid)));
        return true;
    }

    /// <summary>
    /// At the start of a run: a group whose place was refused while the group to put it in was not here yet takes that place now that a pull
    /// brought it, and its change (a name, a note) is sent. The refusal that the Sync Conflicts list keeps has the place. When a whole pull has run
    /// since and the group is still not here, it is gone: the change goes from the top, and the service keeps the place it has.
    /// </summary>
    public static void ReleaseHeld(SqliteTransaction transaction, SyncTranslator translator)
    {
        var waiting = Db.Query(transaction, """
                                            SELECT o.RowUid, c.LocalPayload, c.ServerPayload,
                                                COALESCE((SELECT CAST(Value AS INTEGER) FROM SyncState WHERE Key = $seq), 0) >= COALESCE(c.ServerSeq, 0)
                                                    AND COALESCE((SELECT Value FROM SyncState WHERE Key = $run), '') > c.CreatedAt
                                            FROM SyncOutbox o JOIN SyncConflicts c ON c.rowid =
                                                (SELECT MAX(x.rowid) FROM SyncConflicts x WHERE x.TableName = o.TableName AND x.RowUid = o.RowUid AND x.Reason = o.BlockReason)
                                            WHERE o.TableName = $t AND o.State = 'Blocked' AND o.BlockReason IN ($i, $d) AND c.LocalPayload IS NOT NULL AND c.ServerPayload IS NOT NULL
                                            """, r => (Uid: r.GetString(0), Sent: r.GetString(1), Held: r.GetString(2), PulledSince: r.GetInt64(3) != 0),
            ("$seq", SyncEngine.LastPulledSeqKey), ("$run", SyncEngine.LastRunKey), ("$t", Table), ("$i", ChangeReason.Invalid), ("$d", ChangeReason.ParentDeleted));
        foreach (var (uid, sent, held, pulledSince) in waiting)
        {
            var (mine, theirs) = (JsonNode.Parse(sent)!.AsObject(), JsonNode.Parse(held)!.AsObject());
            if (!TakePlace(transaction, translator, SyncSchema.Find(Table)!, uid, mine, theirs))
            {
                if (!pulledSince) continue;
                SyncPayload.Row(theirs)[Parent] = null;   // a whole pull did not bring that group, so it is gone: from the top, or it would wait for ever
                TakePlace(transaction, translator, SyncSchema.Find(Table)!, uid, mine, theirs);
            }

            Db.Execute(transaction, "UPDATE SyncOutbox SET State = 'Pending', BlockReason = NULL WHERE TableName = $t AND RowUid = $u", ("$t", Table), ("$u", uid));
        }
    }

    /// <summary>
    /// A pulled version of a group whose change waits here (<see cref="ReleaseHeld"/>): the refusal keeps it as the service's version, so the
    /// group takes the place it has there now, also when the group it was in is deleted meanwhile.
    /// </summary>
    public static void Moved(SqliteTransaction transaction, PulledChange change)
    {
        if (change.Table != Table || change.Row is not { } row) return;
        Db.Execute(transaction, """
                                UPDATE SyncConflicts SET ServerPayload = $p, ServerSeq = $s
                                WHERE rowid = (SELECT MAX(x.rowid) FROM SyncConflicts x JOIN SyncOutbox o ON o.TableName = x.TableName AND o.RowUid = x.RowUid AND o.State = 'Blocked' AND o.BlockReason = x.Reason
                                               WHERE x.TableName = $t AND x.RowUid = $u)
                                  AND ServerPayload IS NOT NULL AND COALESCE(ServerSeq, 0) < $s
                                """, ("$p", SyncPayload.Compose(SyncSchema.Find(Table)!, row, change.Children).ToJsonString()), ("$s", change.Seq), ("$t", Table), ("$u", change.Uid));
    }

    /// <summary>
    /// Gives a site or group here the place the service has, and nothing else of its version. A place that was changed here after the push
    /// was packed stays: it is a move. False when the group to put it in is not here yet, so the record must not count as that version.
    /// </summary>
    private static bool TakePlace(SqliteTransaction transaction, SyncTranslator translator, TableDef table, string uid, JsonObject sent, JsonObject held)
    {
        if (PlaceColumn(table.Name) is not { } column || translator.Read(table, uid) is not { } local) return true;
        var (here, there) = (SyncPayload.LinkUid(SyncPayload.Row(local), column), SyncPayload.LinkUid(SyncPayload.Row(held), column));
        if (here == there || here != SyncPayload.LinkUid(SyncPayload.Row(sent), column)) return true;
        var groupId = there is null ? null : translator.LocalId(SyncSchema.Find(Table)!, there);
        if (there is not null && groupId is null) return false;
        Db.Execute(transaction, $"UPDATE {table.Name} SET {column} = $p WHERE Uid = $u", ("$p", groupId), ("$u", uid));
        return true;
    }

    /// <summary>
    /// The version this computer goes on from after an answer that carries the service's row: the answer's, once the place in it is here too.
    /// Until then the one it had, so its next edit is compared with that and does not undo the move.
    /// </summary>
    public static long Settle(SqliteTransaction transaction, SyncTranslator translator, TableDef table, ChangeResult result, JsonObject sent) =>
        result.Payload is not { } held || TakePlace(transaction, translator, table, result.Uid, sent, held) ? result.Seq!.Value
            : Db.Query(transaction, "SELECT Seq FROM SyncRowState WHERE TableName = $t AND RowUid = $u", r => (long?)r.GetInt64(0), ("$t", table.Name), ("$u", result.Uid)).FirstOrDefault() ?? result.Seq!.Value;

    /// <summary><i>Use This Version</i>: the older version goes back with the place the record has here now, or it would undo a move.</summary>
    public static void KeepPlace(string table, JsonObject current, JsonObject older)
    {
        if (PlaceColumn(table) is { } column) older[column] = current[column]?.DeepClone();
    }

    /// <summary>What <i>Use This Version</i> asks says about the place when the two versions have another one, else null.</summary>
    public static string? PlaceStays(SyncConflictEntry conflict) =>
        PlaceColumn(conflict.TableName) is { } column && SyncConflictList.RowOf(conflict.LocalPayload) is { } mine && SyncConflictList.RowOf(conflict.ServerPayload) is { } theirs
        && SyncPayload.LinkUid(mine, column) != SyncPayload.LinkUid(theirs, column) ? " Its place in the site groups stays as it is now." : null;

    /// <summary>What the Sync Conflicts list says about it, or null when the conflict is not about the place of a site group.</summary>
    public static string? Explanation(SyncConflictEntry conflict)
    {
        if (conflict is { Kind: ChangeStatus.Rejected, TableName: Table, Reason: ChangeReason.StaleDelete, LocalPayload: null })
            return "Not deleted: another computer changed this site group since. Its sites and the groups in it went up to the group above, as you asked: put them back with Assign Sites or Edit.";
        if (conflict.Kind != ChangeStatus.Rejected || !IsAboutPlace(conflict.TableName, conflict.Reason, SyncConflictList.RowOf(conflict.LocalPayload))) return null;
        var now = conflict.ServerPayload is null ? "It is at the top of Site Groups now." : "It is back where the other computers have it.";
        return conflict.Reason == ChangeReason.ParentDeleted
            ? $"This group could not stay in the group you put it in: another computer deleted that one. {now}"
            : $"This group could not stay in the group you put it in: another computer moved groups first, so it would be inside itself or more than {SiteGroupLimits.MaxLevels} levels deep. {now}";
    }

    /// <summary>
    /// Before a site group deleted on another computer goes here: its sites and groups go up to the group it was in, as the service does with
    /// those it knows. A site with an unsent change is then sent with that place, not with none.
    /// </summary>
    public static void MoveUp(SqliteTransaction transaction, string table, object localId)
    {
        if (table != Table) return;
        var parent = Db.Query(transaction, "SELECT p.ID FROM HealthSystems g JOIN HealthSystems p ON p.ID = g.ParentID WHERE g.ID = $id AND p.ID <> g.ID", r => (long?)r.GetInt64(0), ("$id", localId)).FirstOrDefault();
        Db.Execute(transaction, "UPDATE Sites SET HealthSystemID = $p WHERE HealthSystemID = $id", ("$p", parent), ("$id", localId));
        Db.Execute(transaction, "UPDATE HealthSystems SET ParentID = CASE WHEN ID = $p THEN NULL ELSE $p END WHERE ParentID = $id", ("$p", parent), ("$id", localId));
    }
}
