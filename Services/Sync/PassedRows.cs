using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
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

    /// <summary>
    /// The first staff run after a guest's: everything from the start, before the push. The records that wait here are then completed with
    /// what the pull gave for them (<see cref="Complete"/>), so they are sent whole. Cleared only after that: a run that stops does it again.
    /// </summary>
    public static async Task PullAllAsync(SyncContext context, SyncHello hello, SyncApplier applier, Func<Task> pullFromStart)
    {
        if (!IsStaff(hello) || SyncEngine.GetState(context, StateKey) is not { } guests) return;
        context.Log.Info("A client or trainee account synced on this computer: pulling everything again for the staff account");
        using (var connection = Db.Open(context.ConnectionString))
            Db.Execute(connection, "UPDATE SyncOutbox SET HiddenFrom = $g WHERE HiddenFrom IS NULL", ("$g", guests));
        var waiting = applier.Waiting = [];
        await pullFromStart().ConfigureAwait(false);
        applier.Waiting = null;
        // After the whole pull: what the hidden values link to (a visit's units) is here then.
        applier.Run(transaction =>
        {
            // A record that changed on the service during the pull came twice: its last version counts.
            foreach (var change in waiting.GroupBy(c => (c.Table, c.Uid)).Select(g => g.Last())) CompleteWaiting(context, transaction, change, Guests(guests));
        });
        SyncEngine.SetState(context, StateKey, null);
        context.Log.Info("Pulled everything for the staff account");
    }

    /// <summary>Completes one waiting record here (not as a change of it); what can't be read is left to <see cref="LeaveOutHidden"/>.</summary>
    private static void CompleteWaiting(SyncContext context, SqliteTransaction transaction, PulledChange change, HashSet<string> guests)
    {
        if (SyncSchema.Find(change.Table) is not { } table || change.Row is not { } row) return;
        var noted = Db.Query(transaction, "SELECT HiddenFrom FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", r => r.Str(0), ("$t", table.Name), ("$u", change.Uid));
        if (noted.Count == 0 || noted[0] == "") return;
        Db.Execute(transaction, "SAVEPOINT complete_waiting");
        try
        {
            var translator = new SyncTranslator(transaction, context.AssetsRoot);
            if (translator.Read(table, change.Uid) is { } local)
            {
                var (columns, lists) = Complete(table, local, row, change.Children, guests);
                if (translator.Write(table, change.Uid, columns, lists, out _) == WriteOutcome.Written)   // else it still lacks what was hidden
                    Db.Execute(transaction, "UPDATE SyncOutbox SET HiddenFrom = '' WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", change.Uid));
            }
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or InvalidCastException or SqliteException { SqliteErrorCode: 19 })
        {
            Db.Execute(transaction, "ROLLBACK TO complete_waiting");
            context.Log.Warn($"Could not complete a waiting record: {change.Table} {change.Uid}", e);
        }

        Db.Execute(transaction, "RELEASE complete_waiting");
    }

    /// <summary>
    /// What <paramref name="local"/> lacks of another version of the record: the client-hidden columns that are empty or a stand-in here, and
    /// the hidden child tables with the rows of both. A row taken out here comes back: whether staff removed it or a guest's run never
    /// brought it can not be known.
    /// </summary>
    internal static (JsonObject Columns, JsonObject Lists) Complete(TableDef table, JsonObject local, JsonObject row, JsonObject? children, HashSet<string> guests)
    {
        var columns = new JsonObject();
        var mine = SyncPayload.Row(local);
        foreach (var column in table.Columns.Where(c => c.ClientHidden))
            if (row[column.Name] is { } value && (mine[column.Name] is not { } here || IsStandIn(column, here, SyncPayload.LinkUid(mine, column.Name), guests)))
                columns[column.Name] = value.DeepClone();
        // What a contact limited to some modalities got empty (Q77): the unit that replaced this one, one unit of a visit to several.
        foreach (var (name, _) in ClientAreas.TrimmedColumns(table.Name))
            if (row[name] is { } value && mine[name] is null) columns[name] = value.DeepClone();
        var lists = new JsonObject();
        foreach (var child in SyncSchema.ChildrenOf(table.Name).Where(c => c.HiddenFromClients))
            if (children?[child.Name] is JsonArray { Count: > 0 } theirs)
                lists[child.Name] = Joined(child, SyncPayload.Children(local)?[child.Name] as JsonArray ?? [], theirs);
        return (columns, lists);
    }

    /// <summary>What makes a row of a hidden child table the same row; a table that is not here has no key of its own: all its values.</summary>
    private static readonly Dictionary<string, string> RowKeys = new(StringComparer.Ordinal)
        { ["CalendarTaskUnits"] = "UnitID", ["ResourceCollectionItems"] = "ResourceID", ["SimMedRunReadings"] = "ActionKey" };

    /// <summary>The rows of both lists, each once: a row of both is taken from here. A list with an order keeps the one here, the others follow.</summary>
    private static JsonArray Joined(TableDef child, JsonArray mine, JsonArray theirs)
    {
        const string order = "SortOrder";
        var ordered = child.Column(order) is not null;
        string KeyOf(JsonObject row)
        {
            var names = RowKeys.TryGetValue(child.Name, out var key) ? [key]
                : child.Columns.Where(c => c.Kind != ColumnKind.LocalKey && c.Name != child.ParentColumn && c.Name != order).Select(c => c.Name);
            return SyncPayload.Canonical(new JsonObject(names.Select(n => KeyValuePair.Create(n, row[n]?.DeepClone()))));
        }

        // Counted, not a set: two equal entries (the same person told twice on a day) are two rows.
        var here = mine.OfType<JsonObject>().GroupBy(KeyOf).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var added = new List<JsonObject>();
        foreach (var row in theirs.OfType<JsonObject>())
        {
            var key = KeyOf(row);
            if (here.GetValueOrDefault(key) > 0) here[key]--;
            else added.Add(row);
        }

        var both = ordered ? mine.OfType<JsonObject>().Concat(added) : added.Concat(mine.OfType<JsonObject>());
        var result = new JsonArray();
        foreach (var row in both)
        {
            var copy = row.DeepClone().AsObject();
            if (ordered) copy[order] = result.Count;
            result.Add((JsonNode)copy);
        }
        return result;
    }

    /// <summary>The reason of a conflict that keeps rows which a push had to leave out; only ever made here.</summary>
    public const string LeftOutReason = "rows left out";

    /// <summary>
    /// Takes out of a waiting change what its record may only lack here, when the pull gave nothing to complete it with (the service deleted
    /// the record meanwhile): client-hidden columns that are empty or hold the stand-in, and the hidden child tables. The service keeps its
    /// own values. Rows that staff added to such a table are kept whole in the Sync Conflicts list, whose Use This Version sends them. A
    /// record the service never had is left whole.
    /// </summary>
    /// <param name="hiddenFrom">The outbox row's <c>HiddenFrom</c>: the guests, empty for a record known whole, null when not noted.</param>
    public static void LeaveOutHidden(SqliteTransaction transaction, TableDef table, string uid, JsonObject payload, string? hiddenFrom, int? dataVersion, string? account)
    {
        var unknown = hiddenFrom is null && dataVersion < KnownSince;
        if (hiddenFrom is null or "" && !unknown) return;
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncRowState WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid)) == 0) return;
        var guests = unknown
            ? Db.Query(transaction, $"SELECT Uid FROM Users WHERE AccessLevel IN ({AccessLevels.Client}, {AccessLevels.Trainee}) AND Uid IS NOT NULL", r => r.GetString(0)).ToHashSet(StringComparer.Ordinal)
            : Guests(hiddenFrom);
        var whole = payload.ToJsonString();
        var row = SyncPayload.Row(payload);
        foreach (var column in table.Columns.Where(c => c.ClientHidden && row.ContainsKey(c.Name)).ToList())
            if (row[column.Name] is not { } value || IsStandIn(column, value, SyncPayload.LinkUid(row, column.Name), guests)) row.Remove(column.Name);
        foreach (var (name, _) in ClientAreas.TrimmedColumns(table.Name))
            if (row.ContainsKey(name) && row[name] is null) row.Remove(name);
        if (SyncPayload.Children(payload) is not { } children) return;
        // Before KnownSince most computers had no guest: a list that has rows is then somebody's work, not a gap.
        var hidden = SyncSchema.ChildrenOf(table.Name).Where(c => c.HiddenFromClients).ToList();
        if (!unknown && hidden.Any(HasRows)) KeepLeftOut(transaction, table, uid, whole, account);
        foreach (var child in hidden)
            if (!unknown || !HasRows(child)) children.Remove(child.Name);

        bool HasRows(TableDef child) => children[child.Name] is JsonArray { Count: > 0 };
    }

    private static void KeepLeftOut(SqliteTransaction transaction, TableDef table, string uid, string whole, string? account) =>
        Db.Execute(transaction, """
                                INSERT INTO SyncConflicts (Uid, TableName, RowUid, Kind, Reason, LocalPayload, CreatedAt, Account)
                                SELECT $id, $t, $u, $k, $r, $p, strftime('%Y-%m-%dT%H:%M:%fZ','now'), $a
                                WHERE NOT EXISTS (SELECT 1 FROM SyncConflicts WHERE RowUid = $u AND Reason = $r AND LocalPayload = $p)
                                """,
            ("$id", SyncUid.New()), ("$t", table.Name), ("$u", uid), ("$k", ChangeStatus.Lost), ("$r", LeftOutReason), ("$p", whole), ("$a", account));

    private static bool IsStandIn(ColumnDef column, JsonNode value, string? linkUid, HashSet<string> guests) =>
        column.Placeholder is { } standIn
        && (standIn == SyncSchema.SignedInUserPlaceholder
            ? linkUid is not null && guests.Contains(linkUid)
            : value is JsonValue v && v.TryGetValue<string>(out var text) && text == standIn);

    private static HashSet<string> Guests(string? stored) =>
        (stored ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
}
