using System;
using System.IO;
using System.Text;
using Olympus_2.Data;

namespace Olympus_2.Services;

// The checks and temporary files that keep a backup from damaging a file it should not touch.
public static partial class BackupService
{
    /// <summary>Test hook, null in production: called with the <c>.partial</c> path after the database copy is written and before it is moved into place.</summary>
    internal static Action<string>? AfterPartialWrittenForTests;

    /// <summary>How long a <c>.partial</c> file may sit in the Backups folder before <see cref="Prune"/> removes it.</summary>
    private static readonly TimeSpan StalePartialAge = TimeSpan.FromHours(1);

    private static readonly byte[] SqliteHeader = Encoding.ASCII.GetBytes("SQLite format 3\0");

    /// <summary>
    /// True when <paramref name="path"/> is the database Olympus uses (the current database) or one of its
    /// <c>-wal</c>, <c>-shm</c> or <c>-journal</c> files. Compared after resolving <c>..</c>, symbolic links and Unicode
    /// normalisation, ignoring letter case. Other files in the data folder, including the Backups folder, are not refused.
    /// </summary>
    internal static bool IsLiveDatabaseFile(string path)
    {
        var target = CanonicalPath(path);
        foreach (var live in new[] { GlobalConfig.currentDBPath })
        {
            if (string.IsNullOrEmpty(live)) continue;
            var canonical = CanonicalPath(live);
            foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
                if (string.Equals(target, canonical + suffix, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    /// <summary>The full path with <c>..</c> resolved, each existing symbolic link followed, and Unicode form C.</summary>
    private static string CanonicalPath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? "";
        var current = root;
        var parts = full[root.Length..].Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            try
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.Exists && info.LinkTarget != null && info.ResolveLinkTarget(returnFinalTarget: true) is { } resolved)
                    current = resolved.FullName;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A segment that can't be inspected is used as written.
            }
        }

        return current.Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Refuses a backup target that would damage something: the database in use, a database that is open under another name
    /// (a <c>-wal</c> or <c>-shm</c> file beside it), or an existing file that is not a SQLite database. An empty file or an
    /// earlier backup may be replaced.
    /// </summary>
    /// <exception cref="InvalidOperationException">With a sentence for the user.</exception>
    internal static void EnsureTargetCanBeReplaced(string path)
    {
        if (IsLiveDatabaseFile(path))
            throw new InvalidOperationException("That is the database Olympus is using now. Choose another file name or folder.");

        var full = Path.GetFullPath(path);
        if (File.Exists(full + "-wal") || File.Exists(full + "-shm"))
            throw new InvalidOperationException("That file looks like a database that is open now. Choose another file name or folder.");

        if (File.Exists(full) && !IsEmptyOrSqliteFile(full))
            throw new InvalidOperationException("That file is not a database backup, so it was left as it is. Choose another file name or folder.");
    }

    // An empty file, a plain SQLite file, or a database this computer's device key opens (an earlier encrypted backup, D148).
    private static bool IsEmptyOrSqliteFile(string path)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (stream.Length == 0) return true;
            var header = new byte[SqliteHeader.Length];
            if (stream.Read(header, 0, header.Length) == header.Length && header.AsSpan().SequenceEqual(SqliteHeader)) return true;
        }

        return GlobalConfig.databaseKey is { } key && DatabaseEncryption.CanOpen(path, key);
    }

    /// <summary>A unique temporary name beside <paramref name="path"/>; the file is moved over it when complete.</summary>
    private static string PartialPathFor(string path) => $"{path}.{Guid.NewGuid().ToString("N")[..8]}.partial";

    /// <summary>Deletes a partial database file and the <c>-wal</c>, <c>-shm</c> and <c>-journal</c> files SQLite may have left with it (best effort).</summary>
    private static void DeletePartial(string partial)
    {
        DeleteQuietly(partial);
        DeleteQuietly(partial + "-wal");
        DeleteQuietly(partial + "-shm");
        DeleteQuietly(partial + "-journal");
    }

    /// <summary>
    /// Moves a finished partial file over its target. A virus scanner or indexer may hold a file it has just seen closed,
    /// so a sharing failure is tried again twice, a moment apart, before it is reported.
    /// </summary>
    private static void MoveIntoPlace(string partial, string target)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(partial, target, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 3)
            {
                System.Threading.Thread.Sleep(150);
            }
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not delete {Path.GetFileName(path)}: {e.Message}");
        }
    }

    /// <summary>Removes leftover <c>.partial</c> files (a backup that was cut short) in the Backups folder that are over an hour old.</summary>
    private static void DeleteStalePartials()
    {
        if (!Directory.Exists(Folder)) return;
        var limit = DateTime.UtcNow - StalePartialAge;
        try
        {
            foreach (var file in Directory.GetFiles(Folder, "*.partial*"))
            {
                var name = file.EndsWith(".partial", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".partial-wal", StringComparison.OrdinalIgnoreCase)
                           || file.EndsWith(".partial-shm", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".partial-journal", StringComparison.OrdinalIgnoreCase);
                if (name && File.GetLastWriteTimeUtc(file) < limit) DeleteQuietly(file);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not clean up partial backup files: {e.Message}");
        }
    }
}
