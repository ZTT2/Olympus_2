using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Olympus.SyncService.Data;

/// <summary><see cref="IRowStore"/> on SQLite (Q-B3).</summary>
public sealed class SqliteRowStore : IRowStore
{
    private readonly SqliteDatabase _db;

    public SqliteRowStore(SqliteDatabase db) => _db = db;

    public long AllocateSeq()
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = "UPDATE ServerState SET Seq = Seq + 1 WHERE Id = 1";
            update.ExecuteNonQuery();
        }

        long seq;
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = "SELECT Seq FROM ServerState WHERE Id = 1";
            seq = Convert.ToInt64(select.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        transaction.Commit();
        return seq;
    }

    public long CurrentSeq()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Seq FROM ServerState WHERE Id = 1";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public bool IsHealthy()
    {
        try
        {
            CurrentSeq();
            return true;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    public void BackupTo(string destinationFile)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $file";
        command.Parameters.AddWithValue("$file", destinationFile);
        command.ExecuteNonQuery();
    }
}
