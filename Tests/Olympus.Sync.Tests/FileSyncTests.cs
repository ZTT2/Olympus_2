using System.Security.Cryptography;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// File sync (OLY-19 §9, Stage 4; D200–D202) on two installations and the in-process service: a file travels with its record
/// by hash, a record waits until its file is uploaded, a download is checked, carries on after a dropped connection, lands in
/// the receiver's own folder, and a pulled delete removes a file only when nothing else names it.
/// </summary>
public sealed class FileSyncTests
{
    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string FileOf(Installation at, string relative) =>
        Path.Combine(at.Context.AssetsRoot, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>A unit report with a file on A, synced to B. Returns the report's Uid and its path on B.</summary>
    private static async Task<(string Uid, string PathOnB, byte[] Bytes)> ReportAsync(SyncHarness h, Installation a, Installation b, int size = 64)
    {
        var source = Path.Combine(h.Root, "Annual survey.pdf");
        var bytes = new byte[size];
        new Random(size).NextBytes(bytes);
        File.WriteAllBytes(source, bytes);
        var unitOnA = h.UnitId(a, "SN-1");
        h.As(a, () => UnitReportManager.AddReport(new UnitReport { UnitID = unitOnA, Title = "Annual" }, source));
        await h.SyncAsync(a);
        var uid = Scalar(a, "SELECT Uid FROM UnitReports")!;
        await h.SyncAsync(b);
        return (uid, Scalar(b, "SELECT FilePath FROM UnitReports WHERE Uid = $u", ("$u", uid))!, bytes);
    }

    private static async Task<(SyncHarness H, Installation A, Installation B)> TwoAsync()
    {
        var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        await h.SyncAllAsync();
        return (h, a, b);
    }

    [Fact]
    public async Task A_file_travels_with_its_record_and_arrives_whole_in_the_receivers_folder()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        var (uid, pathOnB, bytes) = await ReportAsync(h, a, b);

        Assert.True(h.Service<Olympus.SyncService.Files.BlobStore>().Exists(Sha(bytes)));
        Assert.Equal(bytes, File.ReadAllBytes(FileOf(b, pathOnB)));
        Assert.Equal("Present", Scalar(b, "SELECT State FROM SyncAttachments WHERE OwnerUid = $u", ("$u", uid)));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(b.Context.AssetsRoot, SyncFiles.StagingFolder)));
        // Nothing is sent again: both sides hold the file and the record.
        Assert.Equal((0, 0), ((await h.SyncAsync(a)).Pushed, (await h.SyncAsync(b)).Pushed));
    }

    [Fact]
    public async Task A_record_waits_in_the_outbox_until_its_file_is_on_the_service()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        // The upload fails (the connection drops); the record must not reach the service without its file.
        a.Interceptor.Faults = (request, _) => request.Method == HttpMethod.Put ? Fault.BeforeSend : Fault.None;
        var source = Path.Combine(h.Root, "plan.pdf");
        File.WriteAllBytes(source, "%PDF plan"u8.ToArray());
        h.As(a, () => UnitReportManager.AddReport(new UnitReport { UnitID = h.UnitId(a, "SN-1"), Title = "Plan" }, source));
        var uid = Scalar(a, "SELECT Uid FROM UnitReports")!;

        var stopped = await h.SyncAsync(a, expectSuccess: false);
        Assert.Equal(SyncEngine.OfflineCode, stopped.ErrorCode);
        Assert.Null(h.Service<Olympus.SyncService.Data.IRowStore>().Find(uid));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncOutbox WHERE RowUid = $u", ("$u", uid)));

        a.Interceptor.Faults = null;
        await h.SyncAsync(a);
        Assert.NotNull(h.Service<Olympus.SyncService.Data.IRowStore>().Find(uid));
        await h.SyncAsync(b);
        Assert.Equal("Present", Scalar(b, "SELECT State FROM SyncAttachments WHERE OwnerUid = $u", ("$u", uid)));
    }

    [Fact]
    public async Task A_dropped_download_carries_on_where_it_stopped()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        var ranges = new List<string>();
        b.Interceptor.AfterResponse = (request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.StartsWith("/files/", StringComparison.Ordinal)) ranges.Add(request.Headers.Range?.ToString() ?? "");
            return Task.CompletedTask;
        };

        // A has a file B already holds half of from an earlier, dropped attempt.
        var source = Path.Combine(h.Root, "big.pdf");
        var bytes = new byte[300_000];
        new Random(3).NextBytes(bytes);
        File.WriteAllBytes(source, bytes);
        h.As(a, () => UnitReportManager.AddReport(new UnitReport { UnitID = h.UnitId(a, "SN-1"), Title = "Big" }, source));
        await h.SyncAsync(a);
        var staging = Path.Combine(b.Context.AssetsRoot, SyncFiles.StagingFolder);
        Directory.CreateDirectory(staging);
        File.WriteAllBytes(Path.Combine(staging, Sha(bytes) + ".partial"), bytes[..100_000]);

        await h.SyncAsync(b);

        var uid = Scalar(a, "SELECT Uid FROM UnitReports")!;
        Assert.Equal(bytes, File.ReadAllBytes(FileOf(b, Scalar(b, "SELECT FilePath FROM UnitReports WHERE Uid = $u", ("$u", uid))!)));
        Assert.Contains("bytes=100000-", ranges);
    }

    [Fact]
    public async Task A_download_whose_bytes_are_wrong_is_marked_missing_and_never_placed()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        // The service's copy is damaged after A uploaded it (a disk fault): B must not take it as the file.
        a.Interceptor.AfterResponse = async (request, response) =>
        {
            if (request.Method != HttpMethod.Put) return;
            var sha = request.RequestUri!.AbsolutePath["/files/".Length..];
            var blob = Directory.EnumerateFiles(h.Root, sha, SearchOption.AllDirectories).Single();
            await File.WriteAllBytesAsync(blob, "damaged"u8.ToArray());
        };
        var (uid, pathOnB, _) = await ReportAsync(h, a, b);

        Assert.Equal("Missing", Scalar(b, "SELECT State FROM SyncAttachments WHERE OwnerUid = $u", ("$u", uid)));
        Assert.False(File.Exists(FileOf(b, pathOnB)));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(b.Context.AssetsRoot, SyncFiles.StagingFolder)));
    }

    [Fact]
    public async Task A_pulled_delete_removes_the_file_unless_another_record_names_it()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        var (uid, pathOnB, _) = await ReportAsync(h, a, b);
        Assert.True(File.Exists(FileOf(b, pathOnB)));
        // A second report on B names the same file.
        long second;
        using (var c = b.Open())
            second = SyncRows.Insert(c, SyncSchema.Find("UnitReports")!, new Dictionary<string, object?>
            {
                ["UnitID"] = h.UnitId(b, "SN-1"), ["Title"] = "Copy", ["FilePath"] = pathOnB, ["AddedDate"] = "2026-12-03T10:00:00Z"
            });

        var idOnA = (int)Count(a, "SELECT ID FROM UnitReports WHERE Uid = $u", ("$u", uid));
        h.As(a, () => UnitReportManager.DeleteReport(UnitReportManager.GetReports(h.UnitId(a, "SN-1")).Single(r => r.Id == idOnA)));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        Assert.True(File.Exists(FileOf(b, pathOnB)));

        // Once the second goes too (deleted on A after it synced there), nothing names the file and it goes.
        await h.SyncAllAsync();
        var secondUid = Scalar(b, "SELECT Uid FROM UnitReports WHERE ID = $id", ("$id", second))!;
        var secondOnA = (int)Count(a, "SELECT ID FROM UnitReports WHERE Uid = $u", ("$u", secondUid));
        h.As(a, () => UnitReportManager.DeleteReport(UnitReportManager.GetReports(h.UnitId(a, "SN-1")).Single(r => r.Id == secondOnA)));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        Assert.False(File.Exists(FileOf(b, pathOnB)));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncFileRemovals"));
    }

    /// <summary>An image series of two files on A (written under its own folder), synced to B. Returns its Uid.</summary>
    private static async Task<(string Uid, byte[][] Frames)> SeriesAsync(SyncHarness h, Installation a, Installation b)
    {
        var unit = h.UnitId(a, "SN-1");
        var uid = SyncUid.New();
        var folder = $"Images/{unit}/{uid}";
        var frames = new[] { new byte[5000], new byte[7000] };
        new Random(1).NextBytes(frames[0]);
        new Random(2).NextBytes(frames[1]);
        Directory.CreateDirectory(FileOf(a, folder));
        var files = frames.Select((bytes, i) =>
        {
            var relative = $"{folder}/{i + 1:0000}.dcm";
            File.WriteAllBytes(FileOf(a, relative), bytes);
            return new Olympus_2.Models.Imaging.ImageSeriesFile(0, SyncUid.New(), 0, i, relative, Sha(bytes), bytes.Length, 1);
        }).ToList();
        h.As(a, () => Olympus_2.Models.Imaging.ImageSeriesManager.Register(new Olympus_2.Models.Imaging.ImageSeries
        {
            Uid = uid, UnitId = unit, Kind = Olympus_2.Models.Imaging.SeriesKinds.Test, ScanSetting = "Head 120 kV", Folder = folder,
            ImageCount = 2, SizeBytes = 12000
        }, files, []), new User { UserId = 1, Username = SyncHarness.AdminUsername, AccessLevel = AccessLevels.Administrator });
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        return (uid, frames);
    }

    [Fact]
    public async Task An_image_series_downloads_only_when_it_is_opened()
    {
        var (h, a, b) = await TwoAsync();
        using var _ = h;
        var (uid, frames) = await SeriesAsync(h, a, b);

        // After the pull: the rows are here, the frames wait on the service (D-5).
        Assert.Equal(SyncFiles.NotDownloaded, SyncFiles.SeriesState(b.Context.ConnectionString, uid));
        // The series' file rows keep the Uids they had on A (catalogue 14): they were refused before, as NOT NULL had no value.
        Assert.Equal(Scalar(a, "SELECT group_concat(Uid) FROM (SELECT f.Uid FROM ImageSeriesFiles f ORDER BY FileIndex)"),
            Scalar(b, "SELECT group_concat(Uid) FROM (SELECT f.Uid FROM ImageSeriesFiles f ORDER BY FileIndex)"));
        var paths = Db.Query(b.Open(), "SELECT RelativePath FROM ImageSeriesFiles f JOIN ImageSeries s ON s.ID = f.ImageSeriesID WHERE s.Uid = $u ORDER BY FileIndex",
            r => r.GetString(0), ("$u", uid));
        Assert.Equal(2, paths.Count);
        Assert.All(paths, p => Assert.False(File.Exists(FileOf(b, p))));
        var seen = h.As(b, () => Olympus_2.Models.Imaging.ImageSeriesManager.ForUnit(h.UnitId(b, "SN-1")).Single(s => s.Uid == uid));
        Assert.True(seen.NotDownloaded);
        Assert.False(seen.FilesMissing);

        // Opening it downloads the frames, with progress.
        var progress = new List<double>();
        Assert.Equal(2, await SyncFiles.DownloadSeriesAsync(b.Context, uid, new SyncProgress(progress), TestContext.Current.CancellationToken));
        Assert.Equal(SyncFiles.Present, SyncFiles.SeriesState(b.Context.ConnectionString, uid));
        Assert.Equal(frames[0], File.ReadAllBytes(FileOf(b, paths[0])));
        Assert.Equal(frames[1], File.ReadAllBytes(FileOf(b, paths[1])));
        Assert.Equal(1.0, progress[^1], 3);
        Assert.False(h.As(b, () => Olympus_2.Models.Imaging.ImageSeriesManager.ForUnit(h.UnitId(b, "SN-1")).Single(s => s.Uid == uid)).NotDownloaded);
    }

    /// <summary>Records reports at once (a <see cref="Progress{T}"/> posts them later).</summary>
    private sealed class SyncProgress(List<double> into) : IProgress<double>
    {
        public void Report(double value) => into.Add(value);
    }

    [Fact]
    public async Task A_task_attachment_over_10_MB_waits_and_is_listed_as_too_large()
    {
        var (h, a, _) = await TwoAsync();
        using var _h = h;
        string uid;
        using (var c = a.Open())
        {
            var task = SyncRows.Insert(c, SyncSchema.Find("CalendarTasks")!, new Dictionary<string, object?>
            {
                ["Name"] = "Survey", ["StartAt"] = "2026-12-04T09:00:00", ["EndAt"] = "2026-12-04T10:00:00", ["AssignedUserID"] = 1,
                ["CreatedByUserID"] = 1, ["CreatedAt"] = "2026-12-03T10:00:00"
            });
            Db.Execute(c, "INSERT INTO CalendarTaskAttachments (TaskID, FileName, ContentType, Data, AddedAt) VALUES ($t, 'scan.png', 'image/png', $d, '2026-12-03')",
                ("$t", task), ("$d", new byte[SyncPayload.MaxBlobColumnBytes + 1]));
            uid = Db.Query(c, "SELECT Uid FROM CalendarTasks WHERE ID = $id", r => r.GetString(0), ("$id", task)).Single();
        }

        await h.SyncAsync(a);

        Assert.Null(h.Service<Olympus.SyncService.Data.IRowStore>().Find(uid));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncOutbox WHERE RowUid = $u", ("$u", uid)));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncConflicts WHERE RowUid = $u AND Kind = 'too large'", ("$u", uid)));
        await h.SyncAsync(a);   // listed once, however many runs
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncConflicts WHERE RowUid = $u AND Kind = 'too large'", ("$u", uid)));
    }

    [Fact]
    public async Task Large_attachments_go_in_batches_under_the_push_size_limit_and_all_arrive()
    {
        var (h, a, _) = await TwoAsync();
        using var _h = h;
        var uids = new List<string>();
        using (var c = a.Open())
            for (var i = 0; i < 3; i++)
            {
                var task = SyncRows.Insert(c, SyncSchema.Find("CalendarTasks")!, new Dictionary<string, object?>
                {
                    ["Name"] = "Survey " + i, ["StartAt"] = "2026-12-04T09:00:00", ["EndAt"] = "2026-12-04T10:00:00", ["AssignedUserID"] = 1,
                    ["CreatedByUserID"] = 1, ["CreatedAt"] = "2026-12-03T10:00:00"
                });
                Db.Execute(c, "INSERT INTO CalendarTaskAttachments (TaskID, FileName, ContentType, Data, AddedAt) VALUES ($t, 'scan.png', 'image/png', $d, '2026-12-03')",
                    ("$t", task), ("$d", new byte[8 * 1024 * 1024]));
                uids.Add(Db.Query(c, "SELECT Uid FROM CalendarTasks WHERE ID = $id", r => r.GetString(0), ("$id", task)).Single());
            }

        var pushes = 0;
        a.Interceptor.AfterResponse = (request, response) =>
        {
            if (request.RequestUri?.AbsolutePath == "/sync/push" && response.IsSuccessStatusCode) pushes++;
            return Task.CompletedTask;
        };
        await h.SyncAsync(a);

        Assert.True(pushes >= 3, $"{pushes} pushes");   // ~10.7 MB of JSON each: one per batch under the 20 MB budget (D206)
        Assert.All(uids, uid => Assert.NotNull(h.Service<Olympus.SyncService.Data.IRowStore>().Find(uid)));
    }

    [Fact]
    public async Task A_task_whose_attachments_together_are_over_a_batch_waits_as_too_large_and_nothing_else_is_held_up()
    {
        var (h, a, _) = await TwoAsync();
        using var _h = h;
        string big;
        using (var c = a.Open())
        {
            var task = SyncRows.Insert(c, SyncSchema.Find("CalendarTasks")!, new Dictionary<string, object?>
            {
                ["Name"] = "Big", ["StartAt"] = "2026-12-04T09:00:00", ["EndAt"] = "2026-12-04T10:00:00", ["AssignedUserID"] = 1,
                ["CreatedByUserID"] = 1, ["CreatedAt"] = "2026-12-03T10:00:00"
            });
            for (var i = 0; i < 3; i++)   // each under the 10 MB per-file cap, together ~36 MB of JSON
                Db.Execute(c, "INSERT INTO CalendarTaskAttachments (TaskID, FileName, ContentType, Data, AddedAt) VALUES ($t, $n, 'image/png', $d, '2026-12-03')",
                    ("$t", task), ("$n", $"scan{i}.png"), ("$d", new byte[9 * 1024 * 1024]));
            big = Db.Query(c, "SELECT Uid FROM CalendarTasks WHERE ID = $id", r => r.GetString(0), ("$id", task)).Single();
        }
        h.AddSite(a, "Later site");   // a change made after the big task must still go

        await h.SyncAsync(a);

        Assert.Null(h.Service<Olympus.SyncService.Data.IRowStore>().Find(big));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncConflicts WHERE RowUid = $u AND Kind = 'too large'", ("$u", big)));
        var site = Scalar(a, "SELECT Uid FROM Sites WHERE SiteName = 'Later site'")!;
        Assert.NotNull(h.Service<Olympus.SyncService.Data.IRowStore>().Find(site));
    }

    [Fact]
    public async Task The_service_removes_a_file_only_after_90_days_with_no_live_record_naming_it()
    {
        var (h, a, b) = await TwoAsync();
        using var _h = h;
        var (_, _, bytes) = await ReportAsync(h, a, b);
        var hash = Sha(bytes);
        var blobs = h.Service<Olympus.SyncService.Files.BlobStore>();
        var days90 = TimeSpan.FromDays(90);

        Assert.Equal(0, blobs.RemoveUnreferenced(days90));   // named by a live record: never marked

        h.As(a, () => UnitReportManager.DeleteReport(UnitReportManager.GetReports(h.UnitId(a, "SN-1")).Single()));
        await h.SyncAsync(a);
        Assert.Equal(0, blobs.RemoveUnreferenced(days90));   // marked now, not yet due
        h.Time.Advance(TimeSpan.FromDays(60));
        Assert.Empty(blobs.Missing([hash]));                  // a client checking the file resets its clock
        h.Time.Advance(TimeSpan.FromDays(45));
        Assert.Equal(0, blobs.RemoveUnreferenced(days90));   // marked again at day 105
        Assert.True(blobs.Exists(hash));

        h.Time.Advance(TimeSpan.FromDays(91));
        Assert.Equal(1, blobs.RemoveUnreferenced(days90));
        Assert.False(blobs.Exists(hash));
        Assert.Equal([hash], blobs.Missing([hash]));          // a later upload of the same file is accepted again
    }

    [Fact]
    public void A_blob_in_a_row_is_measured_by_its_decoded_size()
    {
        var children = new System.Text.Json.Nodes.JsonObject
        {
            ["CalendarTaskAttachments"] = new System.Text.Json.Nodes.JsonArray(
                new System.Text.Json.Nodes.JsonObject { ["Data"] = new System.Text.Json.Nodes.JsonObject { ["blob"] = Convert.ToBase64String(new byte[1000]) } },
                new System.Text.Json.Nodes.JsonObject { ["Data"] = new System.Text.Json.Nodes.JsonObject { ["blob"] = Convert.ToBase64String(new byte[7]) } })
        };
        Assert.Equal(1000, SyncPayload.LargestBlobBytes(new System.Text.Json.Nodes.JsonObject(), children));
        Assert.Equal(0, SyncPayload.LargestBlobBytes(new System.Text.Json.Nodes.JsonObject { ["Name"] = "no files" }, null));
    }
}
