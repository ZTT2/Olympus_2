using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>
/// File sync (OLY-19 §9, Stage 4; D197–D199): the bytes of the files that synced records name, by SHA-256, through the service's
/// content-addressed store. <see cref="UploadAsync"/> runs before a push: every hashed file the service lacks is uploaded, and a
/// record waits in the outbox until its files are there (the packer checks <c>UploadedSha256</c>). <see cref="DownloadAsync"/>
/// runs after a pull: each file a pulled record names is fetched into <c>Assets/.sync-staging</c>, checked against its hash and
/// moved into place; a dropped download carries on from where it stopped (a <c>Range</c> request), a wrong one is marked
/// <c>Missing</c>. An image series' files are <c>NotDownloaded</c> until someone opens the series (<see cref="DownloadSeriesAsync"/>,
/// D-5). Reads only its <see cref="SyncContext"/>, never <c>GlobalConfig</c> (D154).
/// </summary>
public static class SyncFiles
{
    public const string Present = "Present";
    public const string Missing = "Missing";
    public const string NotDownloaded = "NotDownloaded";

    /// <summary>The folder under Assets where downloads are written before they are checked and moved into place.</summary>
    public const string StagingFolder = ".sync-staging";

    /// <summary>Hashes asked about in one <c>POST /files/check</c> (the service takes up to 10,000).</summary>
    private const int CheckChunk = 1000;

    /// <summary>An image series' frames: downloaded when the series is opened, not after every pull (D-5, D198).</summary>
    public static bool IsSeriesFile(string ownerTable, string column) =>
        ownerTable is "ImageSeries" or "ImageSeriesFiles" && column == "RelativePath";

    // ------------------------------------------------------------------ upload (§9 item 2)

    /// <summary>
    /// Uploads every hashed file the service does not have yet and marks each one sent (<c>UploadedSha256</c>), so the records
    /// naming them can be pushed. A client account never uploads (the service takes files only from staff accounts); a file
    /// that changed since it was hashed is hashed again by the next pass; one over the service's limit is listed as
    /// <i>too large</i>. Returns how many files went.
    /// </summary>
    public static async Task<int> UploadAsync(SyncContext context, SyncClient client, CancellationToken cancel)
    {
        if (context.LocalAccessLevel == AccessLevels.Client) return 0;
        var waiting = Query(context, """
            SELECT Sha256, LocalPath FROM SyncAttachments
            WHERE State = 'Present' AND Sha256 IS NOT NULL AND (UploadedSha256 IS NULL OR UploadedSha256 <> Sha256)
            ORDER BY Sha256, LocalPath
            """, r => (Sha: r.GetString(0), Path: r.GetString(1)))
            .GroupBy(f => f.Sha, StringComparer.Ordinal).ToList();
        if (waiting.Count == 0) return 0;

        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chunk in waiting.Select(g => g.Key).Chunk(CheckChunk))
            missing.UnionWith(await client.MissingFilesAsync(chunk, cancel).ConfigureAwait(false));

        var uploaded = 0;
        foreach (var file in waiting)
        {
            cancel.ThrowIfCancellationRequested();
            if (missing.Contains(file.Key))
            {
                // Any copy will do: they share the hash. A copy that is gone is left to the hasher, which marks it Missing.
                var path = file.Select(f => Resolve(context.AssetsRoot, f.Path) ?? GlobalConfig.ResolveAssetFileIn(f.Path, context.AssetsRoot))
                    .FirstOrDefault(File.Exists);
                if (path is null) continue;
                try
                {
                    await client.UploadFileAsync(file.Key, () => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true),
                        cancel).ConfigureAwait(false);
                    uploaded++;
                }
                catch (SyncRefusedException e) when (e.Code == "hash_mismatch")
                {
                    // The file changed after it was hashed: hash it again (the next pass), then it goes.
                    Execute(context, "UPDATE SyncAttachments SET Sha256 = NULL WHERE Sha256 = $h", ("$h", file.Key));
                    continue;
                }
                catch (SyncRefusedException e) when (e.Code == "too_large")
                {
                    foreach (var owner in Query(context, "SELECT DISTINCT OwnerTable, OwnerUid FROM SyncAttachments WHERE Sha256 = $h",
                                 r => (Table: r.GetString(0), Uid: r.GetString(1)), ("$h", file.Key)))
                        Write(context, t => SyncPacker.TooLarge(t, owner.Table, owner.Uid,
                            "A file of this record is larger than the sync service takes.", context.Account));
                    continue;
                }
            }

            Execute(context, "UPDATE SyncAttachments SET UploadedSha256 = Sha256 WHERE Sha256 = $h", ("$h", file.Key));
        }

        if (uploaded > 0) context.Log.Info($"Sync: uploaded {uploaded} file(s)");
        return uploaded;
    }

    // ------------------------------------------------------------------ download (§9 items 3 and 4)

    /// <summary>Downloads the files pulled records name (not image series, which wait until opened). Returns how many arrived.</summary>
    public static Task<int> DownloadAsync(SyncContext context, SyncClient client, CancellationToken cancel) =>
        FetchAsync(context, client, "State = 'Missing'", [], null, cancel);

    /// <summary>
    /// Downloads one image series' files (opening a series that is <i>Not downloaded yet</i>, D198). <paramref name="progress"/>
    /// gets the fraction done, 0 to 1. Returns how many files arrived; the caller reads <see cref="SeriesState"/> afterwards.
    /// </summary>
    public static Task<int> DownloadSeriesAsync(SyncContext context, string seriesUid, IProgress<double>? progress, CancellationToken cancel) =>
        FetchAsync(context, new SyncClient(context), "State IN ('Missing', 'NotDownloaded') AND OwnerUid = $o", [("$o", seriesUid)], progress, cancel);

    /// <summary>
    /// What a series' files are here: <see cref="Present"/> when all are, <see cref="NotDownloaded"/> while any waits for the
    /// series to be opened, else <see cref="Missing"/> (a failed download, or a file that is gone). Null for a series this
    /// installation has no file entries for (one made here before sync, or with no files).
    /// </summary>
    public static string? SeriesState(string connectionString, string seriesUid)
    {
        using var connection = Db.Open(connectionString);
        if (!Db.TableExists(connection, "SyncAttachments")) return null;
        var states = Db.Query(connection, "SELECT DISTINCT State FROM SyncAttachments WHERE OwnerUid = $o AND ColumnName = 'RelativePath'",
            r => r.GetString(0), ("$o", seriesUid));
        if (states.Count == 0) return null;
        if (states.All(s => s == Present)) return Present;
        return states.Contains(NotDownloaded) ? NotDownloaded : Missing;
    }

    private static async Task<int> FetchAsync(SyncContext context, SyncClient client, string where, (string, object?)[] parameters,
        IProgress<double>? progress, CancellationToken cancel)
    {
        // Only a file the service has: its sender uploaded it before pushing (D197). One made here and lost stays Missing.
        var wanted = Query(context, $"""
            SELECT Uid, Sha256, LocalPath, COALESCE(SizeBytes, 0) FROM SyncAttachments
            WHERE {where} AND Sha256 IS NOT NULL AND UploadedSha256 = Sha256
            ORDER BY Sha256, LocalPath
            """, r => (Uid: r.GetString(0), Sha: r.GetString(1), Path: r.GetString(2), Size: r.GetInt64(3)), parameters)
            .GroupBy(f => f.Sha, StringComparer.Ordinal).ToList();
        if (wanted.Count == 0) return 0;

        var total = Math.Max(1, wanted.Sum(g => g.First().Size));
        long done = 0;
        var arrived = 0;
        var staging = Path.Combine(context.AssetsRoot, StagingFolder);
        Directory.CreateDirectory(staging);
        foreach (var file in wanted)
        {
            cancel.ThrowIfCancellationRequested();
            var partial = Path.Combine(staging, file.Key + ".partial");
            var before = done;
            var bytes = progress is null ? null : new Progress<long>(n => progress.Report(Math.Min(1, (before + n) / (double)total)));
            if (!await DownloadOneAsync(client, file.Key, partial, bytes, cancel).ConfigureAwait(false))
            {
                // Not on the service any more, not this account's to read, or not what its hash says: shown as missing (§5.5).
                foreach (var entry in file)
                    Execute(context, "UPDATE SyncAttachments SET State = 'Missing' WHERE Uid = $u", ("$u", entry.Uid));
                done += file.First().Size;
                continue;
            }

            foreach (var entry in file)
                if (Place(context, partial, entry.Uid, entry.Path)) arrived++;
            File.Delete(partial);
            done += file.First().Size;
            progress?.Report(Math.Min(1, done / (double)total));
        }

        if (arrived > 0) context.Log.Info($"Sync: downloaded {arrived} file(s)");
        return arrived;
    }

    /// <summary>
    /// One file into <paramref name="partial"/>, carrying on from what an earlier attempt left there, then checked against its
    /// hash. False when the service has no file to give this account or the bytes are wrong; a dropped connection throws and
    /// leaves the partial file for the next run (D199).
    /// </summary>
    private static async Task<bool> DownloadOneAsync(SyncClient client, string sha256, string partial, IProgress<long>? progress,
        CancellationToken cancel)
    {
        var from = File.Exists(partial) ? new FileInfo(partial).Length : 0;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var target = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 81920, true);
                await client.DownloadFileAsync(sha256, target, from, progress, cancel).ConfigureAwait(false);
                break;
            }
            catch (SyncRefusedException e) when (e.Code == "http_416" && attempt == 0)
            {
                // What was left is already the whole file or more (an older, different download): start over.
                File.Delete(partial);
                from = 0;
            }
            catch (SyncRefusedException e) when (e.Code == "not_found")
            {
                File.Delete(partial);
                return false;
            }
        }

        string actual;
        await using (var check = new FileStream(partial, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true))
            actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(check, cancel).ConfigureAwait(false));
        if (string.Equals(actual, sha256, StringComparison.Ordinal)) return true;
        File.Delete(partial);
        return false;
    }

    /// <summary>
    /// Copies a checked download to the record's path (through a temporary name beside it, so a reader never sees half a file)
    /// and marks the entry Present with the size and time the hasher compares. False when the path would leave the Assets folder.
    /// </summary>
    private static bool Place(SyncContext context, string partial, string entryUid, string localPath)
    {
        var target = Resolve(context.AssetsRoot, localPath);
        if (target is null) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + ".sync-tmp";
        File.Copy(partial, temporary, overwrite: true);
        File.Move(temporary, target, overwrite: true);
        var info = new FileInfo(target);
        Execute(context, "UPDATE SyncAttachments SET State = 'Present', SizeBytes = $s, ModifiedTicks = $m WHERE Uid = $u",
            ("$s", info.Length), ("$m", info.LastWriteTimeUtc.Ticks), ("$u", entryUid));
        return true;
    }

    // ------------------------------------------------------------------ local deletes (§9 item 7)

    /// <summary>
    /// Removes the files pulled deletes left behind, each only when no record here names it any more and it lies inside the
    /// Assets folder. Returns how many it removed.
    /// </summary>
    public static int RemoveOrphans(SyncContext context)
    {
        var removed = 0;
        foreach (var path in Query(context, """
                     SELECT r.LocalPath FROM SyncFileRemovals r
                     WHERE NOT EXISTS (SELECT 1 FROM SyncAttachments a WHERE a.LocalPath = r.LocalPath)
                     """, r => r.GetString(0)))
        {
            if (Resolve(context.AssetsRoot, path) is { } file && File.Exists(file))
            {
                try
                {
                    File.Delete(file);
                    removed++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    context.Log.Warn($"Sync: could not remove a file a deleted record left: {path}", e);
                    continue;
                }
            }

            Execute(context, "DELETE FROM SyncFileRemovals WHERE LocalPath = $p", ("$p", path));
        }

        // Entries named again (a record restored or pulled back) are simply forgotten.
        Execute(context, "DELETE FROM SyncFileRemovals WHERE LocalPath IN (SELECT LocalPath FROM SyncAttachments)");
        return removed;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>The full path of a stored relative path, or null when it would leave the Assets folder (a path is untrusted).</summary>
    internal static string? Resolve(string assetsRoot, string localPath)
    {
        if (string.IsNullOrWhiteSpace(localPath) || Path.IsPathRooted(localPath)) return null;
        var root = Path.GetFullPath(assetsRoot);
        var full = Path.GetFullPath(Path.Combine(root, localPath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ? full : null;
    }

    private static List<T> Query<T>(SyncContext context, string sql, Func<SqliteDataReader, T> read, params (string, object?)[] parameters)
    {
        using var connection = Db.Open(context.ConnectionString);
        return Db.Query(connection, sql, read, parameters);
    }

    private static void Execute(SyncContext context, string sql, params (string, object?)[] parameters) =>
        Write(context, t => Db.Execute(t, sql, parameters));

    private static void Write(SyncContext context, Action<SqliteTransaction> work)
    {
        using var connection = Db.Open(context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        work(transaction);
        transaction.Commit();
    }
}
