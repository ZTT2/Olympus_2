using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>
/// A computer that staff share with a client or trainee account (a guest) has one pull cursor. A guest's run takes it past changes the
/// service does not send that account (other sites, staff-only tables and settings), a client's scope reset removes such rows here, and a
/// record first received by a client lacks the client-hidden columns or holds a stand-in for them ("Planned visit"). So the first staff
/// run after it pulls everything from the start, once and before it sends anything, and a change that waited does not send what is missing
/// here over the service's values. Apart from <see cref="PrivateRowReader"/>, which follows the account, not the level.
/// </summary>
internal static class PassedRows
{
    /// <summary>The Users Uids of the guests that synced here since the last whole pull of a staff account, split by '|'; null: none.</summary>
    private const string StateKey = "StaffRowsPassed";

    /// <summary>The first catalogue whose app keeps <see cref="StateKey"/>: for data pulled before it, nobody knows whether a guest ran.</summary>
    private const int KnownSince = 67;

    private static bool IsStaff(SyncHello hello) => hello.AccessLevel is "Administrator" or "Physicist";

    /// <summary>
    /// Before anything of a run is sent or pulled. Notes a guest before its pull moves the cursor, so a run that stops half-way counts too.
    /// The changes that wait at the first guest's run were made on whole records, and later pulls leave them alone: they are sent whole.
    /// </summary>
    public static void Begin(SyncContext context, SyncHello hello)
    {
        if (IsStaff(hello)) return;
        var guests = Guests(SyncEngine.GetState(context, StateKey));
        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        if (guests.Count == 0 && OlderData.PulledWith(context) >= KnownSince)
            Db.Execute(transaction, "UPDATE SyncOutbox SET HiddenFrom = '' WHERE HiddenFrom IS NULL AND DataVersion IS NULL");
        if (hello.UserUid is { Length: > 0 } uid) guests.Add(uid);
        SyncStore.SetState(transaction, StateKey, guests.Count == 0 ? "|" : string.Join('|', guests));
        transaction.Commit();
    }

    /// <summary>The first staff run after a guest's: everything from the start, before the push. Cleared only after the whole pull.</summary>
    public static async Task PullAllAsync(SyncContext context, SyncHello hello, Func<Task> pullFromStart)
    {
        if (!IsStaff(hello) || SyncEngine.GetState(context, StateKey) is not { } guests) return;
        context.Log.Info("A client or trainee account synced on this computer: pulling everything again for the staff account");
        using (var connection = Db.Open(context.ConnectionString))
            Db.Execute(connection, "UPDATE SyncOutbox SET HiddenFrom = $g WHERE HiddenFrom IS NULL", ("$g", guests));
        await pullFromStart().ConfigureAwait(false);
        SyncEngine.SetState(context, StateKey, null);
        context.Log.Info("Pulled everything for the staff account");
    }

    /// <summary>
    /// Takes out of a waiting change what its record may only lack here: client-hidden columns that are empty or hold the stand-in, and the
    /// hidden child tables. The service keeps its own values. A record the service never had is left whole.
    /// </summary>
    /// <param name="hiddenFrom">The outbox row's <c>HiddenFrom</c>: the guests, empty for a record known whole, null when not noted.</param>
    public static void LeaveOutHidden(SqliteTransaction transaction, TableDef table, string uid, JsonObject payload, string? hiddenFrom, int? dataVersion)
    {
        var unknown = hiddenFrom is null && dataVersion < KnownSince;
        if (hiddenFrom is null or "" && !unknown) return;
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid)) == 0) return;
        var guests = unknown
            ? Db.Query(transaction, $"SELECT Uid FROM Users WHERE AccessLevel IN ({AccessLevels.Client}, {AccessLevels.Trainee}) AND Uid IS NOT NULL", r => r.GetString(0)).ToHashSet(StringComparer.Ordinal)
            : Guests(hiddenFrom);
        var row = SyncPayload.Row(payload);
        foreach (var column in table.Columns.Where(c => c.ClientHidden && row.ContainsKey(c.Name)).ToList())
            if (row[column.Name] is not { } value || IsStandIn(column, value, SyncPayload.LinkUid(row, column.Name), guests)) row.Remove(column.Name);
        if (SyncPayload.Children(payload) is not { } children) return;
        // Before KnownSince most computers had no guest: a list that has rows is then somebody's work, not a gap.
        foreach (var child in SyncSchema.ChildrenOf(table.Name).Where(c => c.HiddenFromClients))
            if (!unknown || children[child.Name] is not JsonArray { Count: > 0 }) children.Remove(child.Name);
    }

    private static bool IsStandIn(ColumnDef column, JsonNode value, string? linkUid, HashSet<string> guests) =>
        column.Placeholder is { } standIn
        && (standIn == SyncSchema.SignedInUserPlaceholder
            ? linkUid is not null && guests.Contains(linkUid)
            : value is JsonValue v && v.TryGetValue<string>(out var text) && text == standIn);

    private static HashSet<string> Guests(string? stored) =>
        (stored ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
}
