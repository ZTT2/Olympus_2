using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// What the sync service kept when a push was made on an older version, and gives back with its answer: the marks of an issued quote or invoice
/// and the renewal of an agreement (Q30, Q92, Q93), a contact's modality limit (Q77) and the status that staff gave a unit (Q76). This
/// computer takes them with the answer, so a second edit before the next pull does not take them off on the version it goes on from.
/// </summary>
internal static class KeptValues
{
    private static IEnumerable<string> ColumnsOf(string table, string status) => table switch
    {
        _ when MoneyDocuments.Covers(table) => MoneyDocuments.MarksOf(table).SelectMany(g => g).Append("State").Append("Number"),
        _ when ComplianceWrites.StateColumns.TryGetValue(table, out var state) => state,   // a state or done mark the service kept (QoL D4)
        MoneyTables.Agreements => ["EndDate"],
        "Users" when status == ChangeStatus.Accepted => [ClientAreas.Column],
        "Units" when status == ChangeStatus.Accepted => ["ServiceStatus"],
        _ => []
    };

    /// <summary>
    /// The version this computer goes on from after an answer that carries the service's row: the answer's, once the kept values in it are here
    /// too. A value that was saved here again after the push was packed stays; then it is the version from before, so the next push is
    /// compared with that and the service keeps its value again.
    /// </summary>
    public static long Settle(SqliteTransaction transaction, SyncTranslator translator, TableDef table, ChangeResult result, JsonObject sent)
    {
        if (result.Payload is { } held && !Take(transaction, translator, table, result, SyncPayload.Row(sent), SyncPayload.Row(held)))
            return Db.Query(transaction, "SELECT Seq FROM SyncRowState WHERE TableName = $t AND RowUid = $u", r => r.GetInt64(0), ("$t", table.Name), ("$u", result.Uid)).FirstOrDefault();
        return SiteGroupRefusals.Settle(transaction, translator, table, result, sent);
    }

    private static bool Take(SqliteTransaction transaction, SyncTranslator translator, TableDef table, ChangeResult result, JsonObject sent, JsonObject held)
    {
        var columns = ColumnsOf(table.Name, result.Status).ToList();
        if (columns.Count == 0 || translator.Read(table, result.Uid) is not { } payload) return true;
        var local = SyncPayload.Row(payload);
        // Taken back to a draft meanwhile: it has no marks, and the service judges that change.
        if (MoneyDocuments.Covers(table.Name) && MoneyDocuments.StateOf(local) == MoneyDocuments.Draft) return true;
        var all = true;
        foreach (var column in columns.Where(c => !Same(held, sent, c) && !Same(local, held, c)))
            if (Same(local, sent, column)) Db.Execute(transaction, $"UPDATE {table.Name} SET {column} = $v WHERE Uid = $u", ("$v", Value(held[column])), ("$u", result.Uid));
            else all = false;
        return all;
    }

    private static bool Same(JsonObject one, JsonObject other, string column) => SyncPayload.Canonical(one[column]) == SyncPayload.Canonical(other[column]);

    private static object? Value(JsonNode? node) => node is null ? null : node.GetValueKind() == JsonValueKind.Number ? node.GetValue<long>() : node.GetValue<string>();
}
