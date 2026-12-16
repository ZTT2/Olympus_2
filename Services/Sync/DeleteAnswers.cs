using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The answers to the deletes of one push batch, on the installation that deleted (§8.4): an accepted delete keeps its marker until the pull passes
/// it; a refused group comes back at once from the answer (its old Seq values can be below the pull cursor) and is listed as a conflict. Made before any
/// answer of the batch is handled: a record that an answer puts back is not one that the user made again.
/// </summary>
internal sealed class DeleteAnswers
{
    private readonly SyncContext _context;
    private readonly SyncApplier _applier;
    private readonly SqliteTransaction _transaction;
    private readonly SyncTranslator _translator;
    private readonly HashSet<string> _upserts;

    /// <summary>The records of the batch's delete markers that were here before its first answer, and those that became a row of the service since
    /// (<see cref="PrivateRowReader.Adopt"/>): made again after the delete, so the one here stays.</summary>
    private readonly HashSet<string> _again;

    public DeleteAnswers(SyncContext context, SyncApplier applier, SqliteTransaction transaction, SyncTranslator translator, PackedBatch batch)
    {
        (_context, _applier, _transaction, _translator) = (context, applier, transaction, translator);
        _upserts = batch.Request.Changes!.Where(c => c.Op == SyncOp.Upsert).Select(c => c.Uid!).ToHashSet(StringComparer.Ordinal);
        _again = (batch.Deletes ?? []).Where(d => BatchAnswers.IsHereAgain(translator, d.Table, d.Uid)).Select(d => d.Uid).ToHashSet(StringComparer.Ordinal);
    }

    public int Accepted { get; private set; }
    public int Lost { get; private set; }

    /// <summary>A copy made here took the Uid of the service's row.</summary>
    public void IsBack(string table, string uid)
    {
        if (BatchAnswers.IsHereAgain(_translator, table, uid)) _again.Add(uid);
    }

    public void Handle(ChangeResult result, PackedDelete marker)
    {
        var here = _again.Contains(marker.Uid) && BatchAnswers.IsHereAgain(_translator, marker.Table, marker.Uid);
        switch (result.Status)
        {
            case ChangeStatus.Accepted:
                Accepted++;
                if (here && result.Seq is { } gone) SendAgain(marker, gone);
                else if (result.Seq is { } seq)
                    Db.Execute(_transaction, "UPDATE SyncDeleteMarkers SET PushedSeq = $s WHERE TableName = $t AND RowUid = $u",
                        ("$s", seq), ("$t", marker.Table), ("$u", marker.Uid));
                else BatchAnswers.RemoveMarker(_transaction, marker.Table, marker.Uid);   // the service never held it: nothing to confirm
                Db.Execute(_transaction, "DELETE FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", marker.Table), ("$u", marker.Uid));
                break;

            case ChangeStatus.Rejected when !here && _upserts.Contains(marker.Uid) && IsDeletedSince(result, marker):
                break;

            case ChangeStatus.Rejected:
                var waits = here && BatchAnswers.Waits(_transaction, marker.Table, marker.Uid);
                BatchAnswers.RemoveMarker(_transaction, marker.Table, marker.Uid);
                if (result.Uid == marker.Top)
                {
                    if (!here)
                    {
                        Lost++;
                        SyncEngine.AddConflict(_transaction, _context, marker.Table, marker.Uid, result.Status, result.Reason, null, result.Payload, result.Seq, null);
                    }

                    foreach (var back in result.Restored ?? [])
                    {
                        if (SyncSchema.Find(back.Table) is not { IsRecord: true } table || !_translator.Exists(table.Name) || back.Op != SyncOp.Upsert) continue;
                        // A record here with a change that has not gone yet stays as it is, also one that was never deleted here (a test moved
                        // to another unit and held back): the service's older version would undo that change, which goes out later.
                        if (BatchAnswers.IsHereAgain(_translator, table.Name, back.Uid) && BatchAnswers.Waits(_transaction, table.Name, back.Uid)) continue;
                        Restore(table, back.Uid, back.Row ?? new JsonObject(), back.Children, back.Seq, back);
                    }
                }

                // Any member the service still holds and the restored group did not bring back (the top deleted there, a
                // member moved under another record, a refusal without a group): its current version, so nothing that is
                // live on the service stays deleted here (review, findings 4 and 7).
                if (result.Payload is { } current && result.Seq is { } currentSeq && SyncSchema.Find(marker.Table) is { IsRecord: true } own
                    && _translator.Exists(own.Name) && (_translator.LocalId(own, marker.Uid) is null || (here && !waits)))
                    Restore(own, marker.Uid, SyncPayload.Row(current), SyncPayload.Children(current), currentSeq,
                        new PulledChange(own.Name, marker.Uid, currentSeq, SyncOp.Upsert, _context.Time.GetUtcNow(), null, SyncPayload.Row(current), SyncPayload.Children(current)));
                break;
        }
    }

    private void Restore(TableDef table, string uid, JsonObject row, JsonObject? children, long seq, PulledChange asPulled)
    {
        BatchAnswers.RemoveMarker(_transaction, table.Name, uid);
        if (_applier.Upsert(_transaction, _translator, table, uid, row, children, seq, asPulled.ChangedAt, asPulled.ChangedBy) == WriteOutcome.MissingParent)
            SyncApplier.ToInbox(_transaction, asPulled, _translator.MissingUid);
        else if (table.Name == "TestSessions") SyncApplier.RecomputeUnitOf(_transaction, uid);   // its delete here took the unit's last test date along
    }

    /// <summary>The service deleted a record that was made again here: the one here goes out as the next version after that delete.</summary>
    private void SendAgain(PackedDelete marker, long deletedAtSeq)
    {
        var (table, uid) = (marker.Table, marker.Uid);
        BatchAnswers.RemoveMarker(_transaction, table, uid);
        if (BatchAnswers.Waits(_transaction, table, uid))
        {
            Db.Execute(_transaction, "UPDATE SyncOutbox SET BaseSeq = $s WHERE TableName = $t AND RowUid = $u", ("$s", deletedAtSeq), ("$t", table), ("$u", uid));
            return;
        }

        SyncApplier.Queue(_transaction, table, uid, deletedAtSeq);
        Db.Execute(_transaction, "UPDATE SyncOutbox SET Account = $a WHERE TableName = $t AND RowUid = $u", ("$a", _context.Account), ("$t", table), ("$u", uid));
    }

    /// <summary>
    /// The record was deleted once more after this batch was packed: the marker stands on the version that the service just took, so a refusal of the
    /// older delete does not bring the record back, and the marker goes out in the next batch.
    /// </summary>
    private bool IsDeletedSince(ChangeResult result, PackedDelete marker) =>
        result is { Reason: ChangeReason.StaleDelete, Seq: { } seq }
        && Db.ScalarLong(_transaction, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u AND PushedSeq IS NULL AND BaseSeq = $s",
            ("$t", marker.Table), ("$u", marker.Uid), ("$s", seq)) != 0;
}
