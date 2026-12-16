using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Values that putting back an older version of a record (<i>Use This Version</i>) does not change: the modality limit of a client account
/// (Q77) and the status that staff gave a unit when they answered its site's down mark (Q76). The service keeps them only over an edit on an
/// old row, and a version that is put back is sent on the current one.
/// </summary>
internal static class KeptStates
{
    public static void Keep(SqliteTransaction transaction, string table, string uid, JsonObject current, JsonObject version)
    {
        if (table == "Users" && current[ClientAreas.Column] is not null) version[ClientAreas.Column] = current[ClientAreas.Column]!.DeepClone();
        if (table == "Units" && AnswerHolds(transaction, uid)) version["ServiceStatus"] = current["ServiceStatus"]?.DeepClone();
    }

    /// <summary>True when the newest down mark of the unit is a staff answer and the unit still has the status that the answer gave it.</summary>
    private static bool AnswerHolds(SqliteTransaction transaction, string unitUid)
    {
        if (Db.Query(transaction, "SELECT ID, ServiceStatus FROM Units WHERE Uid = $u", r => (Id: r.GetInt32(0), Status: r.Str(1)), ("$u", unitUid)) is not [var unit]) return false;
        return UnitDownMarks.AnsweredStatus(transaction, unit.Id) is { } given && given == (UnitServiceStatus.ToStored(unit.Status) ?? UnitServiceStatus.InService);
    }
}
