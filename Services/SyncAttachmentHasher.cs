using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Keeps the file registry <c>SyncAttachments</c> (design OLY-19 §4.3, §9; architecture D146) current off the UI thread:
/// registers the files named inside JSON columns (<see cref="ColumnKind.JsonPaths"/>, which the triggers can't read),
/// removes entries whose record no longer names the file, and hashes new or changed files (SHA-256, size, modified
/// time). Paths resolve only inside the Assets folder (<see cref="GlobalConfig.ResolveAssetFileIn"/>, WP-67): a missing
/// file is marked <c>Missing</c>, never searched for elsewhere.
/// </summary>
public static class SyncAttachmentHasher
{
    /// <summary>Entries hashed per pass, so one pass stays short; the next pass takes the rest.</summary>
    public const int BatchSize = 200;

    private static CancellationTokenSource? running;

    /// <summary>Starts the background passes (desktop lifetime only): one now, then every <paramref name="every"/>.</summary>
    public static void Start(TimeSpan every)
    {
        Stop();
        var cts = running = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    using var connection = Db.Open();
                    RunPass(connection, GlobalConfig.assetsRoot, cts.Token);
                }
                catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
                {
                    LogService.Error("Sync file registry pass failed; it is retried later", e);
                }

                try { await Task.Delay(every, cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }, cts.Token);
    }

    /// <summary>Stops the background passes (exit).</summary>
    public static void Stop()
    {
        running?.Cancel();
        running = null;
    }

    /// <summary>One pass: register JSON paths, prune, hash up to <see cref="BatchSize"/> entries. Returns how many it hashed.</summary>
    public static int RunPass(SqliteConnection connection, string assetsRoot, CancellationToken cancel = default)
    {
        if (!Db.TableExists(connection, "SyncAttachments")) return 0;
        RegisterJsonPaths(connection);
        Prune(connection);
        return Hash(connection, assetsRoot, cancel);
    }

    /// <summary>Registers the files named inside the JSON columns of records waiting in the outbox.</summary>
    public static int RegisterJsonPaths(SqliteConnection connection)
    {
        var added = 0;
        foreach (var (table, column) in JsonColumns(connection))
        {
            var rows = Db.Query(connection, $"""
                SELECT t.{SyncSchema.UidColumn}, t.{column.Name} FROM {table.Name} t
                JOIN SyncOutbox o ON o.TableName = '{table.Name}' AND o.RowUid = t.{SyncSchema.UidColumn}
                WHERE t.{column.Name} IS NOT NULL
                """, r => (Uid: r.GetString(0), Json: r.GetString(1)));
            if (rows.Count == 0) continue;
            using var transaction = Db.BeginWrite(connection);
            foreach (var (uid, json) in rows)
            foreach (var path in Paths(json, column))
                added += Db.Execute(transaction, """
                    INSERT INTO SyncAttachments (Uid, OwnerTable, OwnerUid, ColumnName, LocalPath, State)
                    VALUES (lower(hex(randomblob(16))), $t, $o, $c, $p, 'Present')
                    ON CONFLICT (OwnerTable, OwnerUid, ColumnName, LocalPath) DO NOTHING
                    """, ("$t", table.Name), ("$o", uid), ("$c", column.Name), ("$p", path));
            transaction.Commit();
        }

        return added;
    }

    /// <summary>Removes entries whose record is gone or no longer names the file. Returns how many it removed.</summary>
    public static int Prune(SqliteConnection connection)
    {
        var removed = 0;
        using var transaction = Db.BeginWrite(connection);
        foreach (var table in SyncSchema.Tables.Where(t => Db.TableExists(connection, t.Name)))
        foreach (var column in table.Columns.Where(c => c.Kind == ColumnKind.Path))
        {
            if (!Db.HasColumn(connection, table.Name, column.Name)) continue;
            string still;
            if (table.IsRecord)
                still = $"SELECT 1 FROM {table.Name} x WHERE x.{SyncSchema.UidColumn} = a.OwnerUid AND x.{column.Name} = a.LocalPath";
            else if (SyncSchema.Find(table.Parent!) is { } root && table.ParentColumn is { } fk && Db.TableExists(connection, root.Name))
                still = $"SELECT 1 FROM {table.Name} x JOIN {root.Name} r ON r.{root.LocalKeyColumn ?? "rowid"} = x.{fk} " +
                        $"WHERE r.{SyncSchema.UidColumn} = a.OwnerUid AND x.{column.Name} = a.LocalPath";
            else continue;
            removed += Db.Execute(transaction, $"DELETE FROM SyncAttachments AS a WHERE a.OwnerTable = $t AND a.ColumnName = $c AND NOT EXISTS ({still})",
                ("$t", table.Name), ("$c", column.Name));
        }

        foreach (var (table, column) in JsonColumns(connection))
        {
            var named = Db.Query(transaction, $"SELECT {SyncSchema.UidColumn}, {column.Name} FROM {table.Name} WHERE {SyncSchema.UidColumn} IS NOT NULL",
                    r => (Uid: r.GetString(0), Json: r.IsDBNull(1) ? null : r.GetString(1)))
                .SelectMany(r => Paths(r.Json, column).Select(p => (r.Uid, p))).ToHashSet();
            var entries = Db.Query(transaction, "SELECT Uid, OwnerUid, LocalPath FROM SyncAttachments WHERE OwnerTable = $t AND ColumnName = $c",
                r => (Id: r.GetString(0), Owner: r.GetString(1), Path: r.GetString(2)), ("$t", table.Name), ("$c", column.Name));
            foreach (var entry in entries.Where(e => !named.Contains((e.Owner, e.Path))))
                removed += Db.Execute(transaction, "DELETE FROM SyncAttachments WHERE Uid = $u", ("$u", entry.Id));
        }

        transaction.Commit();
        return removed;
    }

    /// <summary>Hashes entries with no hash yet or whose file changed size or time since; marks missing files.</summary>
    public static int Hash(SqliteConnection connection, string assetsRoot, CancellationToken cancel = default)
    {
        var entries = Db.Query(connection, "SELECT Uid, LocalPath, Sha256, SizeBytes, ModifiedTicks, State FROM SyncAttachments ORDER BY Sha256 IS NOT NULL, Uid",
            r => (Id: r.GetString(0), Path: r.GetString(1), Sha: r.IsDBNull(2) ? null : r.GetString(2),
                Size: r.IsDBNull(3) ? (long?)null : r.GetInt64(3), Ticks: r.IsDBNull(4) ? (long?)null : r.GetInt64(4), State: r.GetString(5)));
        var hashed = 0;
        foreach (var entry in entries)
        {
            if (cancel.IsCancellationRequested || hashed >= BatchSize) break;
            // A relative path resolves against the given Assets folder (the engine's, D154), never the app's current one; only
            // a legacy absolute path goes through the app's resolver, which finds its copy inside Assets.
            var file = Sync.SyncFiles.Resolve(assetsRoot, entry.Path) is { } relative
                ? File.Exists(relative) ? relative : null
                : GlobalConfig.ResolveAssetFileIn(entry.Path, assetsRoot);
            if (file is null)
            {
                // A series file not downloaded yet (D201) keeps saying so; it is not lost.
                if (entry.State is not ("Missing" or "NotDownloaded"))
                    Db.Execute(connection, "UPDATE SyncAttachments SET State = 'Missing' WHERE Uid = $u", ("$u", entry.Id));
                continue;
            }

            var info = new FileInfo(file);
            var ticks = info.LastWriteTimeUtc.Ticks;
            if (entry.Sha is not null && entry.Size == info.Length && entry.Ticks == ticks && entry.State == "Present") continue;
            string sha;
            using (var stream = info.OpenRead()) sha = Convert.ToHexStringLower(SHA256.HashData(stream));
            Db.Execute(connection, "UPDATE SyncAttachments SET Sha256 = $h, SizeBytes = $s, ModifiedTicks = $m, State = 'Present' WHERE Uid = $u",
                ("$h", sha), ("$s", info.Length), ("$m", ticks), ("$u", entry.Id));
            hashed++;
        }

        return hashed;
    }

    private static IEnumerable<(TableDef Table, ColumnDef Column)> JsonColumns(SqliteConnection connection) =>
        SyncSchema.Tables.Where(t => t.IsRecord && Db.TableExists(connection, t.Name))
            .SelectMany(t => t.Columns.Where(c => c.Kind == ColumnKind.JsonPaths && Db.HasColumn(connection, t.Name, c.Name)).Select(c => (t, c)));

    private static IEnumerable<string> Paths(string? json, ColumnDef column) =>
        column.JsonPaths!.SelectMany(p => SyncJsonPath.Values(json, p)).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct();
}
