using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Which change each answer of one push batch belongs to. A batch can hold an upsert and a delete of one record: a record that was deleted and made
/// again under the same Uid before its delete went out, as in a batch that an earlier build stored. The answers come in the order of the changes.
/// </summary>
internal sealed class BatchAnswers(IReadOnlyList<PushChange> changes)
{
    private readonly Dictionary<string, Queue<string>> _waiting = changes.Where(c => c.Uid is not null).GroupBy(c => c.Uid!, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => new Queue<string>(g.Select(c => c.Op ?? "")), StringComparer.Ordinal);

    /// <summary>What the next answer for this record answers (<see cref="SyncOp"/>); null when every change of it has its answer.</summary>
    public string? Next(string uid) => _waiting.TryGetValue(uid, out var ops) && ops.TryDequeue(out var op) ? op : null;

    // ------------------------------------------------------------------ a delete of a record that is here again

    /// <summary>The record of a delete marker is on this computer: it was made or brought back after the delete, so the delete says nothing any more.</summary>
    public static bool IsHereAgain(SyncTranslator translator, string table, string uid) =>
        SyncSchema.Find(table) is { IsRecord: true } def && translator.Exists(def.Name) && translator.LocalId(def, uid) is not null;

    public static bool Waits(SqliteTransaction transaction, string table, string uid) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid)) != 0;

    public static void RemoveMarker(SqliteTransaction transaction, string table, string uid) =>
        Db.Execute(transaction, "DELETE FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));
}
