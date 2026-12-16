using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// Columns that an ordinary edit must not undo by accident. An app sends the whole row, with nulls, so an offline correction of a phone number
/// would take away a limit that another computer set meanwhile. The stored value stays in the merged row, and the sender gets it back with its
/// next pull.
/// <list type="bullet">
/// <item><c>Users.ClientModalities</c> (Q77): a limit goes only with <see cref="ClientArea.NoLimit"/>, never with a null; and an edit on an old
/// base changes no limit that is set.</item>
/// <item><c>Units.ServiceStatus</c> (Q76): the status that staff gave with an answer to the site's down mark stays, when the sender had not seen
/// that answer. A retirement still wins.</item>
/// </list>
/// </summary>
internal static class KeptColumns
{
    /// <summary>Puts the kept values back into <paramref name="row"/>; true when the push would have changed one.</summary>
    public static bool Restore(string table, JsonObject row, StoredRow? stored, JsonObject? storedPayload, long? baseSeq, IRowWriter rows)
    {
        if (stored is null || storedPayload is null) return false;
        var before = SyncPayload.Row(storedPayload);
        return table switch
        {
            "Users" => KeepArea(row, before, stored.Uid, baseSeq != stored.Seq, rows),
            "Units" => baseSeq != stored.Seq && KeepServiceStatus(row, before, stored.Uid, baseSeq ?? 0, rows),
            _ => false
        };
    }

    private static bool KeepArea(JsonObject row, JsonObject before, string uid, bool oldBase, IRowWriter rows)
    {
        if (before[ClientAreas.Column] is null) return false;   // never set: the push may set one
        if (row[ClientAreas.Column] is { } sent)
        {
            if (!oldBase) return false;
            // An administrator took the limit away meanwhile: the limit that an old edit carries stays away, one that was never here is a new one.
            if (ClientArea.Of(before) is null && !(sent is JsonValue v && v.TryGetValue<string>(out var limit) && rows.HadValue(uid, ClientAreas.Column, limit))) return false;
        }
        return Keep(row, before, ClientAreas.Column);
    }

    private static bool KeepServiceStatus(JsonObject row, JsonObject before, string unitUid, long baseSeq, IRowWriter rows)
    {
        const string column = "ServiceStatus";
        if (Same(row, before, column) || Text(row, column) == "Retired" || Text(before, column) == "Retired") return false;
        return rows.Children(unitUid).Any(m => m is { Table: "UnitDownMarks", Deleted: false } && m.Seq > baseSeq
                                              && Text(SyncPayload.Row(JsonNode.Parse(m.Payload)!.AsObject()), "Kind") is SiteReportWrites.Confirmed or SiteReportWrites.Returned or SiteReportWrites.NotDown)
               && Keep(row, before, column);
    }

    private static bool Keep(JsonObject row, JsonObject before, string column)
    {
        if (Same(row, before, column)) return false;
        row[column] = before[column]?.DeepClone();
        return true;
    }

    private static bool Same(JsonObject row, JsonObject before, string column) => JsonNode.DeepEquals(row[column], before[column]);

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
}
