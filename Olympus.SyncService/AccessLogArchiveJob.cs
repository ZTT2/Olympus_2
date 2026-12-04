using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Olympus.SyncService.Data;

namespace Olympus.SyncService;

/// <summary>What one pass of <see cref="AccessLogArchiveJob"/> did, by month ("2026-08").</summary>
public sealed record AccessLogArchivePass(
    IReadOnlyList<string> Exported,
    IReadOnlyList<string> Pruned,
    IReadOnlyList<string> AwaitingCopy,
    IReadOnlyList<string> Problems,
    IReadOnlyList<string> LocalFilesRemoved);

/// <summary>
/// Access-log retention (HIPAA checklist row 13, D226). Once a day, for each whole calendar month (UTC) whose every row is
/// older than <see cref="SyncOptions.AccessLogServerDays"/>:
/// <list type="number">
/// <item>exports the month's <c>AccessLog</c> rows, every column, to <c>access-log/access-log-YYYY-MM.jsonl.gz</c> through a
/// temp file and a rename, with a <c>.sha256</c> beside it;</item>
/// <item>reads the file back and compares it with the table, byte for byte;</item>
/// <item>deletes the month's rows in one transaction, only once the backup sidecar has confirmed the copy in the bucket
/// (<c>access-log/copied/&lt;file&gt;</c> exists) and the file still matches the table. Otherwise it waits for the next day.</item>
/// </list>
/// The service has no internet (D212): the sidecar copies the files to the bucket, where they are kept six years. Exported
/// files stay on the server <see cref="SyncOptions.AccessLogLocalDays"/> days after their month, then only the bucket's copy
/// remains. Never throws out of <see cref="BackgroundService.ExecuteAsync"/>.
/// </summary>
public sealed class AccessLogArchiveJob : BackgroundService
{
    public const string FilePrefix = "access-log-";
    public const string FileSuffix = ".jsonl.gz";
    public const string CopiedFolderName = "copied";

    /// <summary>Every column of <c>AccessLog</c>, in the export's order.</summary>
    public const string Columns = "Id, At, AccountUid, DeviceUid, Method, Path, Status, Tables, RowCount, PatientFieldsSent, Refused";

    private readonly SqliteDatabase _db;
    private readonly SyncOptions _options;
    private readonly TimeProvider _time;
    private readonly string _folder;
    private readonly string _copied;
    private readonly ILogger<AccessLogArchiveJob> _log;

    public AccessLogArchiveJob(SqliteDatabase db, IOptions<SyncOptions> options, TimeProvider time, DataPaths paths,
        ILogger<AccessLogArchiveJob> log)
    {
        _db = db;
        _options = options.Value;
        _time = time;
        _folder = paths.AccessLog;
        _copied = Path.Combine(paths.AccessLog, CopiedFolderName);
        _log = log;
    }

    /// <summary>The export's file name for a month.</summary>
    public static string FileName(DateTime monthStart) =>
        FilePrefix + monthStart.ToString("yyyy-MM", CultureInfo.InvariantCulture) + FileSuffix;

    /// <summary>One pass now (see the class summary).</summary>
    public AccessLogArchivePass RunOnce()
    {
        var exported = new List<string>();
        var pruned = new List<string>();
        var waiting = new List<string>();
        var problems = new List<string>();
        var removed = new List<string>();
        Directory.CreateDirectory(_folder);
        Directory.CreateDirectory(_copied);
        foreach (var leftover in Directory.GetFiles(_folder, "*.tmp")) TryDelete(leftover);

        var now = _time.GetUtcNow().UtcDateTime;
        var cutoff = now - TimeSpan.FromDays(Math.Max(0, _options.AccessLogServerDays));
        if (OldestRow() is { } oldest)
        {
            for (var month = MonthStart(oldest); month.AddMonths(1) <= cutoff; month = month.AddMonths(1))
            {
                var label = month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                var rows = Serialize(month);
                if (rows.Count == 0) continue;   // nothing left of that month on the server

                var file = Path.Combine(_folder, FileName(month));
                var stamped = File.Exists(Path.Combine(_copied, FileName(month)));
                if (!Matches(file, rows.Bytes))
                {
                    if (stamped)
                    {
                        // The bucket holds a copy that must never be replaced: a local file that no longer matches is left
                        // for the operator, and the rows stay.
                        _log.LogError("The access-log export {File} no longer matches the table; its rows are kept. Check it by hand.", file);
                        problems.Add(label);
                        continue;
                    }

                    Export(file, rows.Bytes);
                    if (!Matches(file, rows.Bytes))
                    {
                        _log.LogError("The access-log export {File} did not read back as written; its rows are kept.", file);
                        problems.Add(label);
                        continue;
                    }

                    _log.LogInformation("Exported {Count} access-log rows of {Month} to {File}.", rows.Count, label, file);
                    exported.Add(label);
                }

                if (!stamped || BucketHash(month) is not { Length: > 0 } bucketHash)
                {
                    waiting.Add(label);
                    continue;
                }

                if (!string.Equals(bucketHash, Md5(File.ReadAllBytes(file)), StringComparison.OrdinalIgnoreCase))
                {
                    // The bucket holds another file under this name: the rows stay until someone has looked.
                    _log.LogError("The bucket's copy of {File} differs from the export (MD5 {Bucket}); its rows are kept. Check it by hand.", file, bucketHash);
                    problems.Add(label);
                    continue;
                }

                if (Prune(month, rows.Bytes, rows.Count))
                {
                    _log.LogInformation("Removed {Count} access-log rows of {Month} from the server; the bucket keeps them.", rows.Count, label);
                    pruned.Add(label);
                }
                else
                {
                    problems.Add(label);
                }
            }
        }

        removed.AddRange(RemoveOldLocalFiles(now));
        return new AccessLogArchivePass(exported, pruned, waiting, problems, removed);
    }

    /// <summary>
    /// <see cref="RunOnce"/> for the timer: a file, permission, database or format error is logged and the job tries again
    /// the next day (an exception that left <c>ExecuteAsync</c> would stop the whole service). Null when off or failed.
    /// </summary>
    public AccessLogArchivePass? TryRunOnce()
    {
        if (!_options.AccessLogArchive) return null;
        try
        {
            return RunOnce();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Any failure, not only file and database ones: an exception that escaped would stop the host, and the job runs
            // at start-up, so the service would never come up again.
            _log.LogError(ex, "The access-log archive failed; trying again tomorrow.");
            return null;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.AccessLogArchive) return;
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), _time);
        try
        {
            TryRunOnce();
            while (await timer.WaitForNextTickAsync(stoppingToken)) TryRunOnce();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static DateTime MonthStart(DateTime time) => new(time.Year, time.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    private DateTime? OldestRow()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MIN(At) FROM AccessLog";
        return command.ExecuteScalar() is string text ? SqliteDatabase.FromText(text).UtcDateTime : null;
    }

    private sealed record MonthRows(int Count, byte[] Bytes);

    private MonthRows Serialize(DateTime month)
    {
        using var connection = _db.Open();
        return Serialize(connection, null, month);
    }

    /// <summary>
    /// The month's rows as JSON lines, one object per row with every column by name (<see cref="Columns"/>), in <c>Id</c>
    /// order. The same rows give the same bytes, so an export is checked by writing the table again and comparing. The column
    /// list is fixed, not <c>SELECT *</c>: a column added later must not change the bytes of a month already in the bucket (a
    /// new column goes in a new format, with its own file name).
    /// </summary>
    private static MonthRows Serialize(SqliteConnection connection, SqliteTransaction? transaction, DateTime month)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {Columns} FROM AccessLog WHERE At >= $from AND At < $to ORDER BY Id";
        command.Parameters.AddWithValue("$from", SqliteDatabase.ToText(month));
        command.Parameters.AddWithValue("$to", SqliteDatabase.ToText(month.AddMonths(1)));
        using var reader = command.ExecuteReader();
        using var buffer = new MemoryStream();
        var count = 0;
        while (reader.Read())
        {
            using (var json = new Utf8JsonWriter(buffer))
            {
                json.WriteStartObject();
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    var name = reader.GetName(i);
                    if (reader.IsDBNull(i)) json.WriteNull(name);
                    else
                        switch (reader.GetValue(i))
                        {
                            case long n: json.WriteNumber(name, n); break;
                            case double d: json.WriteNumber(name, d); break;
                            case byte[] b: json.WriteBase64String(name, b); break;
                            case var other: json.WriteString(name, Convert.ToString(other, CultureInfo.InvariantCulture)); break;
                        }
                }

                json.WriteEndObject();
            }

            buffer.WriteByte((byte)'\n');
            count++;
        }

        return new MonthRows(count, buffer.ToArray());
    }

    private void Export(string file, byte[] content)
    {
        var temp = file + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize))
            {
                gzip.Write(content);
            }

            File.Move(temp, file, overwrite: true);
            // sha256sum's format, so "sha256sum -c" checks a copy fetched from the bucket; through a temp file too, so the
            // sidecar never copies half of it.
            var sum = file + ".sha256";
            File.WriteAllText(sum + ".tmp", $"{Hash(File.ReadAllBytes(file))}  {Path.GetFileName(file)}\n");
            File.Move(sum + ".tmp", sum, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            TryDelete(file + ".sha256.tmp");
            throw;
        }
    }

    /// <summary>The MD5 the sidecar wrote into the month's stamp (the bucket's own hash of its copy), or null without a stamp.</summary>
    private string? BucketHash(DateTime month)
    {
        var stamp = Path.Combine(_copied, FileName(month));
        return File.Exists(stamp) ? File.ReadAllText(stamp).Trim() : null;
    }

    private static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));

    /// <summary>The file exists, its checksum file agrees with it, and it holds exactly these rows.</summary>
    private static bool Matches(string file, byte[] content)
    {
        if (!File.Exists(file) || !File.Exists(file + ".sha256")) return false;
        try
        {
            var bytes = File.ReadAllBytes(file);
            var recorded = File.ReadAllText(file + ".sha256").Split(' ', 2)[0].Trim();
            if (!string.Equals(recorded, Hash(bytes), StringComparison.OrdinalIgnoreCase)) return false;
            using var input = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
            using var read = new MemoryStream();
            input.CopyTo(read);
            return read.ToArray().AsSpan().SequenceEqual(content);
        }
        catch (InvalidDataException)
        {
            return false;   // not a gzip file, or cut short
        }
    }

    /// <summary>Deletes the month's rows in one transaction, only when they are still exactly the exported ones.</summary>
    private bool Prune(DateTime month, byte[] exported, int count)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        var now = Serialize(connection, transaction, month);
        if (now.Count != count || !now.Bytes.AsSpan().SequenceEqual(exported))
        {
            _log.LogError("The access-log rows of {Month:yyyy-MM} changed after the export; they are kept.", month);
            return false;
        }

        using var delete = connection.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = "DELETE FROM AccessLog WHERE At >= $from AND At < $to";
        delete.Parameters.AddWithValue("$from", SqliteDatabase.ToText(month));
        delete.Parameters.AddWithValue("$to", SqliteDatabase.ToText(month.AddMonths(1)));
        if (delete.ExecuteNonQuery() != count)
        {
            transaction.Rollback();
            return false;
        }

        transaction.Commit();
        return true;
    }

    /// <summary>Exports kept on the server longer than <see cref="SyncOptions.AccessLogLocalDays"/> after their month, and confirmed in the bucket, are removed here.</summary>
    private IEnumerable<string> RemoveOldLocalFiles(DateTime now)
    {
        var removed = new List<string>();
        foreach (var file in Directory.GetFiles(_folder, FilePrefix + "*" + FileSuffix))
        {
            var name = Path.GetFileName(file);
            var label = name[FilePrefix.Length..^FileSuffix.Length];
            if (!DateTime.TryParseExact(label, "yyyy-MM", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var month)) continue;
            if (MonthStart(month).AddMonths(1).AddDays(Math.Max(0, _options.AccessLogLocalDays)) > now) continue;
            // Never the only copy: the stamp must hold the bucket's hash of exactly this file.
            if (BucketHash(MonthStart(month)) is not { Length: > 0 } bucketHash || !string.Equals(bucketHash, Md5(File.ReadAllBytes(file)), StringComparison.OrdinalIgnoreCase)) continue;
            TryDelete(file);
            TryDelete(file + ".sha256");
            if (!File.Exists(file)) removed.Add(label);
        }

        return removed;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Could not delete {File}.", path);
        }
    }
}
