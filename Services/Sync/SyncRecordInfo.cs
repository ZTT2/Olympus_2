using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// What an open editor needs to know about its record's sync state (OLY-19 §8.6; 3b W6): the record's Uid, which the engine's
/// "records changed" names, and who last changed it on another computer (<c>SyncRowState.UpdatedBy</c>, the account's
/// username, shown as the person's name when that account is here). Null when unknown or unreadable now.
/// </summary>
public static class SyncRecordInfo
{
    /// <summary>The Uid of the catalogue record table <paramref name="table"/>'s row with local ID <paramref name="localId"/>.</summary>
    public static string? UidOf(string connectionString, string table, long localId)
    {
        if (SyncSchema.Find(table) is not { IsRecord: true } def) return null;
        return Read(connectionString, connection => Db.Query(connection, $"SELECT {SyncSchema.UidColumn} FROM {def.Name} WHERE ID = $id",
            r => r.Str(0), ("$id", localId)).FirstOrDefault());
    }

    /// <summary>"Dana Smith" (or "dana" when that account isn't here): who changed the record in the version last pulled.</summary>
    public static string? ChangedBy(string connectionString, string table, string uid) =>
        Read(connectionString, connection =>
        {
            var username = Db.Query(connection, "SELECT UpdatedBy FROM SyncRowState WHERE TableName = $t AND RowUid = $u",
                r => r.Str(0), ("$t", table), ("$u", uid)).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(username)) return null;
            var name = Db.Query(connection, "SELECT trim(coalesce(FirstName, '') || ' ' || coalesce(LastName, '')) FROM Users WHERE Username = $n",
                r => r.Str(0), ("$n", username)).FirstOrDefault();
            return string.IsNullOrWhiteSpace(name) ? username : name;
        });

    private static string? Read(string connectionString, System.Func<SqliteConnection, string?> read)
    {
        try
        {
            using var connection = Db.Open(connectionString);
            return Db.TableExists(connection, "SyncRowState") ? read(connection) : null;
        }
        catch (SqliteException e)
        {
            LogService.Warn("Sync: could not read a record's sync state", e);
            return null;
        }
    }
}
