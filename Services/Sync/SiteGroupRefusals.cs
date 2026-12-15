using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The place of a site group that the sync service refused (a loop, a deleted parent, more than five levels: two computers can each make
/// half of it offline). A group the service knows comes back to the service's version with one message. A new group has no version there:
/// it goes to the top here and is sent again, so it and its sites are never left unsent.
/// </summary>
internal static class SiteGroupRefusals
{
    private const string Table = "HealthSystems";
    private const string Parent = "ParentID";

    private static bool IsAboutPlace(string table, string? reason, JsonObject? sent) =>
        table == Table && reason is ChangeReason.Invalid or ChangeReason.ParentDeleted && sent is not null && SyncPayload.LinkUid(sent, Parent) is not null;

    /// <summary>True when <paramref name="result"/> refuses the place of a group. <paramref name="moved"/>: saved again meanwhile, so the next answer settles it.</summary>
    public static bool TakeBack(SqliteTransaction transaction, string table, ChangeResult result, JsonObject sent, bool moved)
    {
        if (result.Status != ChangeStatus.Rejected || !IsAboutPlace(table, result.Reason, sent)) return false;
        if (!moved && result.Payload is null)
            MergedLinks.Tracked(transaction, () => Db.Execute(transaction, "UPDATE HealthSystems SET ParentID = NULL WHERE Uid = $u", ("$u", result.Uid)));
        return true;
    }

    /// <summary>What the Sync Conflicts list says about it, or null when the conflict is not about the place of a site group.</summary>
    public static string? Explanation(SyncConflictEntry conflict)
    {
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
