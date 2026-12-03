using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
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
            (int)Db.ScalarLong(connection, "SELECT COUNT(*) FROM SyncConflicts WHERE Dismissed = 0" + Filter(isAdministrator),
                ("$a", username)));
    }

    /// <summary>The undismissed conflicts <paramref name="username"/> may see here, newest first.</summary>
    public static IReadOnlyList<SyncConflictEntry> For(string connectionString, string? username, bool isAdministrator)
    {
        if (!isAdministrator && string.IsNullOrEmpty(username)) return [];
        return Read<IReadOnlyList<SyncConflictEntry>>(connectionString, [], connection =>
            Db.Query(connection,
                "SELECT Uid, TableName, RowUid, Kind, Reason, CreatedAt, Account FROM SyncConflicts WHERE Dismissed = 0" +
                Filter(isAdministrator) + " ORDER BY CreatedAt DESC, Uid",
                r => new SyncConflictEntry(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.Str(4),
                    DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal), r.Str(6)),
                ("$a", username)));
    }

    private static string Filter(bool isAdministrator) => isAdministrator ? string.Empty : " AND Account = $a";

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
    string? Account);
