using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Access-log retention (HIPAA row 13, D228): whole months older than 90 days are exported, checked and, only once the
/// backup sidecar has stamped the copy, removed from the row store.
/// </summary>
public sealed class AccessLogArchiveTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-access-log-tests-" + Guid.NewGuid().ToString("N"));
    private readonly SqliteDatabase _db;
    private readonly DataPaths _paths;
    private readonly ManualTime _time = new();   // 8 November 2026, 12:00 UTC

    public AccessLogArchiveTests()
    {
        Directory.CreateDirectory(_folder);
        _paths = new DataPaths(_folder);
        _db = new SqliteDatabase(_paths.RowStore);
        _db.EnsureCreated();
    }

    public void Dispose()
    {
        ServiceFixture.ClearPool(_paths.RowStore);
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private AccessLogArchiveJob Job(int serverDays = 90, int localDays = 400) => new(_db,
        Options.Create(new SyncOptions { AccessLogServerDays = serverDays, AccessLogLocalDays = localDays }), _time, _paths,
        NullLogger<AccessLogArchiveJob>.Instance);

    private void Log(string at, string path = "/sync/pull", int? refused = null) =>
        new AccessLogStore(_db).Add(new AccessLogEntry(DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture),
            "acct-1", "dev-1", "GET", path, 200, "Units", 3, false, refused));

    private int RowsIn(string from, string to)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM AccessLog WHERE At >= $f AND At < $t";
        command.Parameters.AddWithValue("$f", from);
        command.Parameters.AddWithValue("$t", to);
        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private string Export(string month) => Path.Combine(_paths.AccessLog, $"access-log-{month}.jsonl.gz");

    /// <summary>What the sidecar does after a good copy: a stamp holding the bucket's MD5 of the file (here, of the local file, or <paramref name="hash"/>).</summary>
    private void Stamp(string month, string? hash = null)
    {
        Directory.CreateDirectory(Path.Combine(_paths.AccessLog, "copied"));
        var file = Export(month);
        hash ??= File.Exists(file) ? Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(file))) : "";
        File.WriteAllText(Path.Combine(_paths.AccessLog, "copied", $"access-log-{month}.jsonl.gz"), hash + Environment.NewLine);
    }

    private static List<JsonElement> ReadBack(string file)
    {
        using var input = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
        using var reader = new StreamReader(input);
        var rows = new List<JsonElement>();
        while (reader.ReadLine() is { } line) rows.Add(JsonDocument.Parse(line).RootElement.Clone());
        return rows;
    }

    [Fact]
    public void An_old_month_is_exported_and_its_rows_stay_until_the_copy_is_stamped_then_go()
    {
        Log("2026-07-01T00:00:00Z");
        Log("2026-07-31T23:59:59Z", refused: 2);
        Log("2026-11-01T10:00:00Z");   // recent: stays

        var first = Job().RunOnce();
        Assert.Equal(["2026-07"], first.Exported);
        Assert.Equal(["2026-07"], first.AwaitingCopy);
        Assert.Empty(first.Pruned);
        Assert.True(File.Exists(Export("2026-07")));
        Assert.True(File.Exists(Export("2026-07") + ".sha256"));
        Assert.Equal(2, RowsIn("2026-07", "2026-08"));

        Stamp("2026-07");
        var second = Job().RunOnce();
        Assert.Empty(second.Exported);
        Assert.Equal(["2026-07"], second.Pruned);
        Assert.Equal(0, RowsIn("2026-07", "2026-08"));
        Assert.Equal(1, RowsIn("2026-11", "2026-12"));
        Assert.True(File.Exists(Export("2026-07")));   // the local copy stays 400 days
    }

    [Fact]
    public void A_month_that_is_only_partly_old_is_not_touched()
    {
        // On 8 November, 90 days back is 10 August: August is only partly older than that.
        Log("2026-08-01T00:00:00Z");
        Log("2026-08-30T00:00:00Z");
        Stamp("2026-08");

        var pass = Job().RunOnce();
        Assert.Empty(pass.Exported);
        Assert.Empty(pass.Pruned);
        Assert.False(File.Exists(Export("2026-08")));
        Assert.Equal(2, RowsIn("2026-08", "2026-09"));
    }

    [Theory]
    [InlineData("short")]
    [InlineData("corrupt")]
    [InlineData("checksum")]
    public void A_short_or_corrupt_export_is_never_pruned(string damage)
    {
        Log("2026-06-10T08:00:00Z");
        Log("2026-06-11T08:00:00Z");
        Log("2026-06-12T08:00:00Z");
        Job().RunOnce();
        var file = Export("2026-06");
        var bytes = File.ReadAllBytes(file);
        switch (damage)
        {
            case "short": File.WriteAllBytes(file, bytes[..(bytes.Length / 2)]); break;
            case "corrupt": bytes[^5] ^= 0xFF; File.WriteAllBytes(file, bytes); break;
            default: File.WriteAllText(file + ".sha256", new string('0', 64) + "  access-log-2026-06.jsonl.gz\n"); break;
        }

        Stamp("2026-06");
        var pass = Job().RunOnce();
        Assert.Empty(pass.Pruned);
        Assert.Equal(["2026-06"], pass.Problems);
        Assert.Equal(3, RowsIn("2026-06", "2026-07"));
    }

    [Fact]
    public void An_export_that_does_not_match_before_the_copy_is_written_again()
    {
        Log("2026-05-10T08:00:00Z");
        Job().RunOnce();
        File.WriteAllBytes(Export("2026-05"), [1, 2, 3]);

        var pass = Job().RunOnce();
        Assert.Equal(["2026-05"], pass.Exported);
        Assert.Single(ReadBack(Export("2026-05")));
    }

    [Fact]
    public void A_second_run_is_a_no_op()
    {
        Log("2026-04-02T08:00:00Z");
        Job().RunOnce();
        Stamp("2026-04");
        Job().RunOnce();
        var written = File.GetLastWriteTimeUtc(Export("2026-04"));

        var again = Job().RunOnce();
        Assert.Empty(again.Exported);
        Assert.Empty(again.Pruned);
        Assert.Empty(again.AwaitingCopy);
        Assert.Empty(again.Problems);
        Assert.Equal(written, File.GetLastWriteTimeUtc(Export("2026-04")));
    }

    [Fact]
    public void The_job_survives_an_exception_and_works_again_the_next_time()
    {
        Log("2026-03-02T08:00:00Z");
        File.WriteAllText(_paths.AccessLog, "a file where the folder should be");

        Assert.Null(Job().TryRunOnce());

        File.Delete(_paths.AccessLog);
        Assert.NotNull(Job().TryRunOnce());
        Assert.True(File.Exists(Export("2026-03")));
    }

    [Fact]
    public void Turned_off_it_does_nothing()
    {
        Log("2026-03-02T08:00:00Z");
        var job = new AccessLogArchiveJob(_db, Options.Create(new SyncOptions { AccessLogArchive = false }), _time, _paths,
            NullLogger<AccessLogArchiveJob>.Instance);
        Assert.Null(job.TryRunOnce());
        Assert.False(Directory.Exists(_paths.AccessLog));
    }

    [Fact]
    public void The_export_reads_back_as_the_table_byte_for_byte_with_every_column()
    {
        Log("2026-02-03T04:05:06.789Z", path: "/sync/push", refused: 4);
        Log("2026-02-27T00:00:00Z");
        List<Dictionary<string, string>> table;
        using (var connection = _db.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT * FROM AccessLog ORDER BY Id";
            using var reader = command.ExecuteReader();
            table = [];
            while (reader.Read())
                table.Add(Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName,
                    i => reader.IsDBNull(i) ? "null" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!));
        }

        Job().RunOnce();
        var exported = ReadBack(Export("2026-02"));

        Assert.Equal(table.Count, exported.Count);
        for (var i = 0; i < table.Count; i++)
        {
            Assert.Equal(table[i].Keys.Order(), exported[i].EnumerateObject().Select(p => p.Name).Order());
            foreach (var (column, value) in table[i])
            {
                var cell = exported[i].GetProperty(column);
                var text = cell.ValueKind switch
                {
                    JsonValueKind.Null => "null",
                    JsonValueKind.Number => cell.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _ => cell.GetString()
                };
                Assert.Equal(value, text);
            }
        }

        Assert.Contains("Refused", table[0].Keys);
        Assert.Equal("4", table[0]["Refused"]);
        var line = File.ReadAllText(Export("2026-02") + ".sha256");
        Assert.EndsWith("  access-log-2026-02.jsonl.gz\n", line);
    }

    [Fact]
    public void An_export_leaves_the_server_400_days_after_its_month_only_once_the_bucket_has_it()
    {
        Log("2026-01-05T08:00:00Z");
        Job().RunOnce();
        _time.Advance(TimeSpan.FromDays(400));
        Assert.Empty(Job().RunOnce().LocalFilesRemoved);   // never stamped: the only copy stays
        Assert.True(File.Exists(Export("2026-01")));

        Stamp("2026-01");
        var pass = Job().RunOnce();
        Assert.Equal(["2026-01"], pass.Pruned);
        Assert.Equal(["2026-01"], pass.LocalFilesRemoved);
        Assert.False(File.Exists(Export("2026-01")));
        Assert.False(File.Exists(Export("2026-01") + ".sha256"));
    }

    [Fact]
    public void A_stamp_whose_hash_differs_from_the_export_keeps_the_rows()
    {
        Log("2026-07-02T08:00:00Z");
        Job().RunOnce();
        Stamp("2026-07", hash: new string('a', 32));

        var pass = Job().RunOnce();
        Assert.Empty(pass.Pruned);
        Assert.Equal(["2026-07"], pass.Problems);
        Assert.Equal(1, RowsIn("2026-07", "2026-08"));
    }

    [Fact]
    public void A_stamp_without_a_hash_is_not_a_confirmed_copy()
    {
        Log("2026-07-02T08:00:00Z");
        Job().RunOnce();
        Stamp("2026-07", hash: "");

        var pass = Job().RunOnce();
        Assert.Empty(pass.Pruned);
        Assert.Equal(["2026-07"], pass.AwaitingCopy);
        Assert.Equal(1, RowsIn("2026-07", "2026-08"));
    }

    [Fact]
    public void The_export_holds_exactly_the_listed_columns()
    {
        Log("2026-07-02T08:00:00Z");
        Job().RunOnce();
        var names = ReadBack(Export("2026-07"))[0].EnumerateObject().Select(p => p.Name);
        Assert.Equal(AccessLogArchiveJob.Columns.Split(", "), names);
    }
}
