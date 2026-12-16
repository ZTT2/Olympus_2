using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Reads this installation's sync conflicts (<c>SyncConflicts</c>, OLY-19 §8.6) for the sidebar's status indicator and the
/// conflicts list (3b). An administrator sees every conflict on this computer; any other account sees only those recorded by a
/// run that synced as it (<c>SyncConflicts.Account</c>, the run's signed-in account). Conflicts from before 3b, and pulled
/// changes that could not be read (<c>invalid</c>), have no account: administrators only. Dismissed ones are never listed.
/// </summary>
public static class SyncConflictList
{
    /// <summary>The undismissed conflicts <paramref name="username"/> may see here; 0 when none or they can't be read now.</summary>
    public static int CountFor(string connectionString, string? username, bool isAdministrator)
    {
        if (!isAdministrator && string.IsNullOrEmpty(username)) return 0;
        return Read(connectionString, 0, connection =>
            (int)Db.ScalarLong(connection, "SELECT COUNT(*) FROM SyncConflicts WHERE Dismissed = 0" + Filter(isAdministrator) + Prices(),
                ("$a", username)));
    }

    /// <summary>The undismissed conflicts <paramref name="username"/> may see here, newest first.</summary>
    public static IReadOnlyList<SyncConflictEntry> For(string connectionString, string? username, bool isAdministrator)
    {
        if (!isAdministrator && string.IsNullOrEmpty(username)) return [];
        return Read<IReadOnlyList<SyncConflictEntry>>(connectionString, [], connection =>
            Db.Query(connection,
                "SELECT Uid, TableName, RowUid, Kind, Reason, CreatedAt, Account, LocalPayload, ServerPayload, OtherUid FROM SyncConflicts " +
                "WHERE Dismissed = 0" + Filter(isAdministrator) + Prices() + " ORDER BY CreatedAt DESC, Uid",
                r => new SyncConflictEntry(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.Str(4),
                    DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal), r.Str(6))
                {
                    LocalPayload = r.Str(7), ServerPayload = r.Str(8), OtherUid = r.Str(9)
                },
                ("$a", username)));
    }

    /// <summary>
    /// <i>Keep</i>: the conflict leaves the list; the record stays as it is here. False when it can't be written now. Who may
    /// dismiss which is the list's rule (the caller only offers what <see cref="For"/> returned).
    /// </summary>
    public static bool Dismiss(string connectionString, string conflictUid)
    {
        try
        {
            using var connection = Db.Open(connectionString);
            using var transaction = Db.BeginWrite(connection);
            Db.Execute(transaction, "UPDATE SyncConflicts SET Dismissed = 1 WHERE Uid = $u", ("$u", conflictUid));
            transaction.Commit();
            return true;
        }
        catch (SqliteException e)
        {
            LogService.Warn("Sync: could not keep a sync conflict", e);
            return false;
        }
    }

    /// <summary>Columns that change with every save and say nothing about what differs.</summary>
    private static readonly HashSet<string> Bookkeeping = new(StringComparer.OrdinalIgnoreCase)
        { "Uid", "ID", "ModifiedDate", "ModifiedAt", "Version", "CreatedDate", "CreatedAt" };

    /// <summary>Columns that name a record, in the order the list tries them.</summary>
    private static readonly string[] NameColumns = ["SiteName", "SerialNumber", "Name", "Username", "ProtocolName", "Key", "Citation", "Modality", "Title", "FileName"];

    /// <summary>
    /// What the list shows of a conflict's payloads: the record's name (from either version) and the columns where this
    /// installation's version differs from the service's (only when both came back). Unreadable payloads give neither.
    /// </summary>
    public static (string? Name, IReadOnlyList<string> Changed) Summary(SyncConflictEntry conflict)
    {
        var local = RowOf(conflict.LocalPayload);
        var server = RowOf(conflict.ServerPayload);
        var name = NameColumns.Select(c => (local?[c] ?? server?[c]) is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null)
            .FirstOrDefault(s => s is not null);
        if (local is null || server is null) return (name, []);
        var changed = local.Select(p => p.Key).Union(server.Select(p => p.Key), StringComparer.Ordinal)
            .Where(k => !Bookkeeping.Contains(k) && !JsonNode.DeepEquals(local[k], server[k]))
            .Order(StringComparer.Ordinal).ToList();
        return (name, changed);
    }

    internal static JsonObject? RowOf(string? payload)
    {
        if (payload is null) return null;
        try
        {
            return JsonNode.Parse(payload) is JsonObject root ? SyncPayload.Row(root) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Filter(bool isAdministrator) => isAdministrator ? string.Empty : " AND Account = $a";

    /// <summary>A conflict on a price list, a quote or an invoice holds the whole document: not for an account that may not see prices (D3).</summary>
    private static string Prices() =>
        Models.Money.PriceAccess.CanSee() ? string.Empty : $" AND TableName NOT IN ({string.Join(", ", MoneyTables.WithPrices.Select(t => $"'{t}'"))})";

    private static T Read<T>(string connectionString, T none, Func<SqliteConnection, T> read)
    {
        try
        {
            using var connection = Db.Open(connectionString);
            return Db.TableExists(connection, "SyncConflicts") && Db.HasColumn(connection, "SyncConflicts", "Account") ? read(connection) : none;
        }
        catch (SqliteException e)
        {
            LogService.Warn("Sync: could not read the sync conflicts", e);
            return none;
        }
    }
}

/// <summary>One row of <c>SyncConflicts</c> as the conflicts list reads it.</summary>
/// <param name="Kind">lost, rejected, invalid, kept, "kept, restored", "kept, then deleted", too large (glossary: Sync conflict).</param>
/// <param name="Account">The username of the run that recorded it; null before 3b and for <c>invalid</c>.</param>
public sealed record SyncConflictEntry(string Uid, string TableName, string RowUid, string Kind, string? Reason, DateTimeOffset CreatedAt,
    string? Account)
{
    /// <summary>This installation's version that lost or was refused (wire payload), when the conflict kept it.</summary>
    public string? LocalPayload { get; init; }

    /// <summary>The service's version that won (wire payload), when it came back.</summary>
    public string? ServerPayload { get; init; }

    /// <summary>The existing record of a duplicate, or the record a kept one was kept for.</summary>
    public string? OtherUid { get; init; }
}
