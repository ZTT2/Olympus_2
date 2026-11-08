namespace Olympus.SyncService.Data;

/// <summary>
/// The master database's storage (design §3 R4, §10.1). Stage 2a holds the server sequence counter, backup and a health
/// check; Stage 2b adds the row, history, conflict and batch operations. Implementations: <see cref="SqliteRowStore"/>
/// first, PostgreSQL later if hosting needs it.
/// </summary>
public interface IRowStore
{
    /// <summary>Takes the next server sequence number (<c>Seq</c>). Numbers are never reused and never skip under concurrency.</summary>
    long AllocateSeq();

    /// <summary>The last number given out; 0 on a new store.</summary>
    long CurrentSeq();

    /// <summary>True when the store answers a simple query.</summary>
    bool IsHealthy();

    /// <summary>Writes a consistent copy of the store to a new file.</summary>
    void BackupTo(string destinationFile);
}
