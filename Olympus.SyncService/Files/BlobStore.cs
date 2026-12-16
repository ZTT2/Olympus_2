using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Files;

public enum BlobWriteStatus { Stored, AlreadyStored, HashMismatch, TooLarge }

/// <summary>
/// Content-addressed file store (design §9): <c>blobs/ab/cd/&lt;sha256&gt;</c>, never modified once stored. An upload
/// goes to a <c>.partial</c> file first, its hash is checked, then it is renamed.
/// </summary>
public sealed partial class BlobStore
{
    private readonly SqliteDatabase _db;
    private readonly string _root;
    private readonly TimeProvider _time;
    private readonly object _gate = new();

    /// <summary>How many days the PDF of an expiring link stays after the last link to it has ended.</summary>
    public const int LinkFileDays = 7;

    public BlobStore(SqliteDatabase db, string root, TimeProvider time)
    {
        _db = db;
        _root = root;
        _time = time;
        Directory.CreateDirectory(root);
    }

    /// <summary>True for 64 lowercase hex digits. Every hash from a client goes through this before it touches a path.</summary>
    public static bool IsValidHash(string? hash) => hash is not null && HashPattern().IsMatch(hash);

    public bool Exists(string sha256) => File.Exists(PathFor(sha256));

    public Stream? OpenRead(string sha256) =>
        Exists(sha256) ? new FileStream(PathFor(sha256), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true) : null;

    /// <summary>
    /// The hashes not stored. A stored one a client asks about is about to be named by a record, so its clean-up clock is
    /// reset; the clean-up can then never remove a file between the check and the push that names it.
    /// </summary>
    public IReadOnlyList<string> Missing(IEnumerable<string> hashes)
    {
        var distinct = hashes.Distinct(StringComparer.Ordinal).ToList();
        lock (_gate)
        {
            var stored = distinct.Where(Exists).ToList();
            if (stored.Count > 0)
            {
                using var connection = _db.Open();
                using var transaction = connection.BeginTransaction();
                foreach (var hash in stored) Execute(connection, "UPDATE Blobs SET UnreferencedSince = NULL WHERE Sha256 = $a", hash);
                transaction.Commit();
            }

            return distinct.Except(stored, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>
    /// Design §9 item 5 (D203): removes files no live record has named for <paramref name="unreferencedFor"/>. Each pass
    /// marks files that have just become unreferenced, clears the mark on files named again, and deletes the ones marked
    /// long enough ago. Returns how many were deleted. A file that cannot be deleted now (in use) is tried at the next pass.
    /// A working expiring link names its report PDF as a record does (Q87); <see cref="LinkFileDays"/> after the last one has ended, the PDF goes,
    /// unless a record, also a deleted one, has named the same file: that one keeps the longer time.
    /// </summary>
    public int RemoveUnreferenced(TimeSpan unreferencedFor)
    {
        var now = _time.GetUtcNow();
        List<string> due;
        using (var connection = _db.Open())
        {
            using var transaction = connection.BeginTransaction();
            const string named = "(EXISTS (SELECT 1 FROM RowFiles f JOIN Rows r ON r.Uid = f.Uid WHERE f.Sha256 = Blobs.Sha256 AND r.Deleted = 0) " +
                                 "OR EXISTS (SELECT 1 FROM ExpiringLinks l WHERE l.FileSha256 = Blobs.Sha256 AND l.RevokedAt IS NULL AND l.ExpiresAt > $a))";
            Execute(connection, $"UPDATE Blobs SET UnreferencedSince = NULL WHERE UnreferencedSince IS NOT NULL AND {named}", SqliteDatabase.ToText(now));
            Execute(connection, $"UPDATE Blobs SET UnreferencedSince = $a WHERE UnreferencedSince IS NULL AND NOT {named}", SqliteDatabase.ToText(now));
            using var select = connection.CreateCommand();
            select.CommandText = "SELECT Sha256 FROM Blobs WHERE UnreferencedSince IS NOT NULL AND (UnreferencedSince <= $a " +
                                 "OR (UnreferencedSince <= $b AND EXISTS (SELECT 1 FROM ExpiringLinks l WHERE l.FileSha256 = Blobs.Sha256) " +
                                 "AND NOT EXISTS (SELECT 1 FROM RowFiles f WHERE f.Sha256 = Blobs.Sha256)))";
            select.Parameters.AddWithValue("$a", SqliteDatabase.ToText(now - unreferencedFor));
            select.Parameters.AddWithValue("$b", SqliteDatabase.ToText(now.AddDays(-LinkFileDays)));
            due = [];
            using (var reader = select.ExecuteReader())
                while (reader.Read()) due.Add(reader.GetString(0));
            transaction.Commit();
        }

        var removed = 0;
        foreach (var hash in due)
        {
            // Under the same lock as Missing: a check that reset the clock after the select above keeps the file.
            lock (_gate)
            {
                using var connection = _db.Open();
                using var still = connection.CreateCommand();
                still.CommandText = "SELECT COUNT(*) FROM Blobs WHERE Sha256 = $a AND UnreferencedSince IS NOT NULL";
                still.Parameters.AddWithValue("$a", hash);
                if (Convert.ToInt64(still.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 0) continue;
                try
                {
                    if (File.Exists(PathFor(hash))) File.Delete(PathFor(hash));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                Execute(connection, "DELETE FROM Blobs WHERE Sha256 = $a", hash);
                removed++;
            }
        }

        return removed;
    }

    private static void Execute(Microsoft.Data.Sqlite.SqliteConnection connection, string sql, string? a = null)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (a is not null) command.Parameters.AddWithValue("$a", a);
        command.ExecuteNonQuery();
    }

    public async Task<BlobWriteStatus> WriteAsync(string sha256, Stream content, long maxBytes, CancellationToken cancel)
    {
        var path = PathFor(sha256);
        if (File.Exists(path)) return BlobWriteStatus.AlreadyStored;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);

        var partial = path + "." + Guid.NewGuid().ToString("N") + ".partial";
        long size = 0;
        try
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer.AsMemory(), cancel)) > 0)
                {
                    size += read;
                    if (size > maxBytes) return BlobWriteStatus.TooLarge;
                    hasher.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                }
            }

            if (!string.Equals(Convert.ToHexStringLower(hasher.GetHashAndReset()), sha256, StringComparison.Ordinal))
                return BlobWriteStatus.HashMismatch;

            // Two uploads of the same content can race; the loser's rename fails and its copy is dropped.
            try
            {
                File.Move(partial, path, false);
            }
            catch (IOException) when (File.Exists(path))
            {
                return BlobWriteStatus.AlreadyStored;
            }

            Record(sha256, size);
            return BlobWriteStatus.Stored;
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
    }

    private void Record(string sha256, long size)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Blobs (Sha256, Size, CreatedAt)
            SELECT $hash, $size, $now WHERE NOT EXISTS (SELECT 1 FROM Blobs WHERE Sha256 = $hash)
            """;
        command.Parameters.AddWithValue("$hash", sha256);
        command.Parameters.AddWithValue("$size", size);
        command.Parameters.AddWithValue("$now", SqliteDatabase.ToText(_time.GetUtcNow()));
        command.ExecuteNonQuery();
    }

    private string PathFor(string sha256) =>
        System.IO.Path.Combine(_root, sha256.Substring(0, 2), sha256.Substring(2, 2), sha256);

    [GeneratedRegex("^[0-9a-f]{64}\\z")]
    private static partial Regex HashPattern();
}
