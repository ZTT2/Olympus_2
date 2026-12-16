using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;
using System.Text.Json.Nodes;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The state and done columns of the compliance tables (<see cref="ComplianceWrites.StateColumns"/>: a unit's match and action on a safety notice, a notice's closed date, an apron's
/// retirement, a badge result's review, a review item's state, a citation's status). An app sends the whole row, so an edit of a note made on an older version would take back a "Done"
/// that another computer set meanwhile. When the sender's base is not the stored version, <see cref="ComplianceStateRules"/> decides each column: a state only moves forward, a column that
/// was empty takes the sender's value. So a "Done" set on an old copy is kept, and a stale edit reopens nothing. The sender gets the stored values with its next pull, also after
/// Use This Version. The desktop's editors write only the columns the person changed.
/// </summary>
internal static class StateKeptColumns
{
    /// <summary>Puts the stored state values back into <paramref name="row"/> where they win; true when the push would have changed one.</summary>
    public static bool Restore(string table, JsonObject row, StoredRow? stored, JsonObject? storedPayload, long? baseSeq, IRowWriter rows)
    {
        if (stored is not { Deleted: false } || storedPayload is null || baseSeq == stored.Seq) return false;
        var basePayload = baseSeq is { } seq && rows.PayloadAt(stored.Uid, seq) is { } text ? SyncPayload.Row(JsonNode.Parse(text)!.AsObject()) : null;
        return ComplianceStateRules.Merge(table, row, SyncPayload.Row(storedPayload), basePayload);
    }
}
