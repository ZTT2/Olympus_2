using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a trainee account's write to a table of <see cref="TraineeWrites"/> (D306): allowed only when the
/// account's synced <c>Users</c> record names a live supervisor and <see cref="TraineeWrites.Problem"/> finds nothing (no
/// signature set or changed, Draft or Complete only, a review request of its own to its supervisor). A trainee never brings a
/// deleted record back (<c>PushService</c>) and never deletes these records (<see cref="AccessRules.CanDelete"/>). On accept, a test
/// session's <c>Physicist</c> is set to the trainee's display name (it is never another's name).
/// </summary>
public static class TraineeWriteCheck
{
    public static bool Allows(Account account, TableDef table, JsonObject merged, JsonObject? storedPayload, IRowWriter rows)
    {
        if (account.UserUid is not { } me || rows.Find(me) is not { Deleted: false } user) return false;
        var userRow = SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject());
        var supervisor = SyncPayload.LinkUid(userRow, TraineeWrites.SupervisorColumn);
        if (supervisor is null || rows.Find(supervisor) is not { Deleted: false } boss
                               || !string.Equals(boss.Table, "Users", StringComparison.OrdinalIgnoreCase)) return false;
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        var row = SyncPayload.Row(merged);
        if (TraineeWrites.Problem(table.Name, row, before, me, supervisor) is not null) return false;
        if (string.Equals(table.Name, "TestSessions", StringComparison.OrdinalIgnoreCase)) row[TraineeWrites.PhysicistColumn] = ClientWrites.DisplayName(userRow);
        return true;
    }
}
