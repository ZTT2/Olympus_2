using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The sync check of this installation (pilot evidence, D235): every record that syncs here, with the hash of the payload it
/// would send (<see cref="SyncTranslator.Read"/>, the same payload the no-op filter compares with the service's), written as a
/// <see cref="SyncCheck"/> file. Two computers in step write the same lines; the service's own check
/// (<c>Olympus.SyncService evidence</c>) lists the same records with the hashes it stores. Reads only.
/// </summary>
public static class SyncCheckWriter
{
    /// <summary>Every synced record of the database at <paramref name="connectionString"/>, in push order.</summary>
    public static IReadOnlyList<SyncCheckEntry> Collect(string connectionString, string assetsRoot)
    {
        var entries = new List<SyncCheckEntry>();
        using var connection = Db.Open(connectionString);
        // A read-only snapshot: the whole list is of one moment, and nothing waits for a write lock meanwhile.
        using var transaction = connection.BeginTransaction(deferred: true);
        var translator = new SyncTranslator(transaction, assetsRoot);
        foreach (var table in SyncPacker.PushOrder)
        {
            if (SyncEngine.SyncedRows(transaction, table) is not { } synced) continue;
            var uids = Db.Query(transaction, $"SELECT {SyncSchema.UidColumn} FROM {table.Name} WHERE {synced.Where}", r => r.GetString(0),
                synced.Parameters);
            foreach (var uid in uids)
                if (translator.Read(table, uid) is { } payload)
                    entries.Add(new SyncCheckEntry(table.Name, uid, SyncPayload.Hash(payload)));
        }

        return entries;
    }

    /// <summary>Writes this installation's sync check to <paramref name="path"/>; returns the number of records.</summary>
    public static int Save(string path, string connectionString, string assetsRoot, string source, DateTimeOffset now)
    {
        var entries = Collect(connectionString, assetsRoot);
        var temp = path + ".partial";
        using (var writer = new StreamWriter(temp, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            SyncCheck.Write(writer, source, now, entries);
        File.Move(temp, path, overwrite: true);
        return entries.Count;
    }
}
