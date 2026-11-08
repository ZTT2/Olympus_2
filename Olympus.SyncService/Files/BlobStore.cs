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

    public IReadOnlyList<string> Missing(IEnumerable<string> hashes) =>
        hashes.Distinct(StringComparer.Ordinal).Where(h => !Exists(h)).ToList();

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
