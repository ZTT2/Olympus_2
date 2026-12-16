using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;
using System.Text.Json.Nodes;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The state and done columns of the compliance tables (<see cref="ComplianceWrites.StateColumns"/>: a unit's match and action on a safety
/// notice, a badge result's review, a review item's state, a citation's status). An app sends the whole row, so an edit of a note made on an older
/// version would take back a "Done" that another computer set meanwhile. When the sender's base is not the stored version, the stored values of these
/// columns stay in the merged row and the sender gets them with its next pull, also after Use This Version. The desktop's editors write only the columns
/// the person changed.
/// </summary>
internal static class StateKeptColumns
{
    /// <summary>Puts the stored state values back into <paramref name="row"/>; true when the push would have changed one.</summary>
    public static bool Restore(string table, JsonObject row, StoredRow? stored, JsonObject? storedPayload, long? baseSeq)
    {
        if (stored is not { Deleted: false } || storedPayload is null || baseSeq == stored.Seq) return false;
        if (!ComplianceWrites.StateColumns.TryGetValue(table, out var columns)) return false;
        var before = SyncPayload.Row(storedPayload);
        var kept = false;
        foreach (var column in columns)
        {
            if (JsonNode.DeepEquals(row[column], before[column])) continue;
            row[column] = before[column]?.DeepClone();
            kept = true;
        }
        return kept;
    }
}
