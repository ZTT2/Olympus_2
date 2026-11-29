using System.Security.Cryptography;
using FellowOakDicom;
using FellowOakDicom.Imaging.Codec;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;

namespace Olympus_2.Tests.Imaging;

/// <summary>Saving image series: staging, anonymisation, black-out, registration, rollback (plan B, Task B4).</summary>
public class SeriesSaverTests
{
    internal static async Task<ImportedSeries> Scan(string folder)
    {
        var result = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, TestContext.Current.CancellationToken);
        return Assert.Single(result.Series);
    }

    internal static SaveSeriesRequest Request(ImportedSeries series, int unitId, BlackoutPlan? blackout = null, string kind = SeriesKinds.Test,
        bool baseline = false, int? session = null, IReadOnlyList<string>? tests = null, int? issue = null, int? qc = null, string? description = null) =>
        new(series, unitId, kind, ImageSeriesManagerTests.Acr, baseline, session, tests ?? Array.Empty<string>(), issue, qc, description, null, blackout, null);

    private static string StagingRoot => Path.Combine(GlobalConfig.assetPath_Images, ".staging");

    private static void AssertNoStaging() =>
        Assert.True(!Directory.Exists(StagingRoot) || Directory.GetFileSystemEntries(StagingRoot).Length == 0, "a staging folder was left behind");

    /// <summary>Unit ids restart at 1 in every test database, but the asset folder is shared: start each rollback test clean.</summary>
    internal static string FreshUnitFolder(int unitId)
    {
        var folder = Path.Combine(GlobalConfig.assetPath_Images, unitId.ToString());
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        return folder;
    }

    private static int SeriesRows(TestDatabase db)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT (SELECT COUNT(*) FROM ImageSeries) + (SELECT COUNT(*) FROM ImageSeriesFiles)";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    internal static void WriteSeries(string folder, int slices, Func<DicomDataset, DicomDataset>? change = null)
    {
        Directory.CreateDirectory(folder);
        var series = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var study = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        for (var i = 0; i < slices; i++)
        {
            var ds = SyntheticDicom.CtSlice(size: 16, z: i * 5, seriesUid: series, studyUid: study, instance: i + 1);
            new DicomFile(change is null ? ds : change(ds)).Save(Path.Combine(folder, $"s{i}.dcm"));
        }
    }

    private static DicomDataset Rle(DicomDataset ds) =>
        new DicomTranscoder(ds.InternalTransferSyntax, DicomTransferSyntax.RLELossless).Transcode(ds);

    [Fact]
    public async Task Saved_files_are_anonymised_and_registered()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        WriteSeries(t.Path, 3);
        var series = await Scan(t.Path);
        var done = new List<int>();

        var result = await SeriesSaver.SaveAsync(Request(series, unit.id!.Value), new Progress<int>(done.Add), TestContext.Current.CancellationToken);

        var saved = ImageSeriesManager.Get(result.SeriesId)!;
        Assert.Equal(3, saved.ImageCount);
        Assert.True(saved.Anonymised);
        Assert.False(saved.FilesMissing);
        Assert.Equal("120", saved.Technique["kVp"]);
        Assert.Equal("SYN-DEVICE", saved.DeviceSerial);
        Assert.Equal(DicomAnonymiser.SourceUidHash(series.SeriesUid), saved.SourceUidHash);
        var files = ImageSeriesManager.Files(result.SeriesId);
        Assert.Equal(3, files.Count);
        Assert.Equal(files.Sum(f => f.SizeBytes), saved.SizeBytes);
        foreach (var f in files)
        {
            var path = Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(f.RelativePath.Split('/')).ToArray());
            var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(f.SizeBytes, bytes.Length);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), f.Sha256);
            var ds = DicomFile.Open(path).Dataset;
            Assert.Equal("PHANTOM", ds.GetString(DicomTag.PatientName));
            var text = string.Join("|", ds.Where(i => i is DicomElement e && e.ValueRepresentation.IsString)
                .Select(i => ds.TryGetString(i.Tag, out var v) ? v : ""));
            Assert.DoesNotContain("TEST^PHANTOM", text);
            Assert.DoesNotContain(SyntheticDicom.PatientId, text);
            Assert.DoesNotContain(SyntheticDicom.Institution, text);
            Assert.NotEqual(series.SeriesUid, ds.GetString(DicomTag.SeriesInstanceUID));
        }
        AssertNoStaging();
    }

    [Fact]
    public async Task Kept_compression_without_blackout()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        WriteSeries(t.Path, 2, Rle);
        var result = await SeriesSaver.SaveAsync(Request(await Scan(t.Path), unit.id!.Value), null, TestContext.Current.CancellationToken);
        var saved = ImageSeriesManager.Get(result.SeriesId)!;
        Assert.False(saved.BlackedOut);
        foreach (var file in Directory.GetFiles(ImageSeriesManager.FullFolder(saved)))
            Assert.Equal(DicomTransferSyntax.RLELossless, DicomFile.Open(file).Dataset.InternalTransferSyntax);
    }

    [Fact]
    public async Task Blackout_series_is_saved_uncompressed_with_flag_NO()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        WriteSeries(t.Path, 2, Rle);
        var plan = new BlackoutPlan(new[] { new BlackoutRect(0, 0, 4, 4) }, new Dictionary<int, IReadOnlyList<BlackoutRect>>());
        var result = await SeriesSaver.SaveAsync(Request(await Scan(t.Path), unit.id!.Value, plan), null, TestContext.Current.CancellationToken);
        var saved = ImageSeriesManager.Get(result.SeriesId)!;
        Assert.True(saved.BlackedOut);
        foreach (var file in Directory.GetFiles(ImageSeriesManager.FullFolder(saved)))
        {
            var ds = DicomFile.Open(file).Dataset;
            Assert.Equal(DicomTransferSyntax.ExplicitVRLittleEndian, ds.InternalTransferSyntax);
            Assert.Equal("NO", ds.GetString(DicomTag.BurnedInAnnotation));
        }
    }

    [Fact]
    public async Task Blackout_required_but_missing_is_refused()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        new DicomFile(SyntheticDicom.UltrasoundSlice(burnedIn: "YES", withRegions: false)).Save(t.File("us.dcm"));
        var us = await Scan(t.Path);
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SeriesSaver.SaveAsync(Request(us, unit.id!.Value, kind: SeriesKinds.Artifact, description: "Banding"), null, TestContext.Current.CancellationToken));
        Assert.Equal("Black out burned-in text before saving.", e.Message);
        Assert.Equal(0, SeriesRows(db));
    }

    [Fact]
    public async Task Duplicate_is_refused_with_where_it_is()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        WriteSeries(t.Path, 2);
        var series = await Scan(t.Path);
        await SeriesSaver.SaveAsync(Request(series, unit.id!.Value), null, TestContext.Current.CancellationToken);
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SeriesSaver.SaveAsync(Request(series, unit.id!.Value), null, TestContext.Current.CancellationToken));
        Assert.StartsWith("Already saved to Siemens Ysio (SN-1) on ", e.Message);
        Assert.Single(ImageSeriesManager.ForUnit(unit.id!.Value));
    }

    private sealed class CancelAfterFirst(CancellationTokenSource cts) : IProgress<int>
    {
        public void Report(int value) => cts.Cancel();
    }

    [Fact]
    public async Task Cancel_leaves_nothing_behind()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        WriteSeries(t.Path, 4);
        var series = await Scan(t.Path);
        var unitFolder = FreshUnitFolder(unit.id!.Value);
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SeriesSaver.SaveAsync(Request(series, unit.id!.Value), new CancelAfterFirst(cts), cts.Token));
        Assert.Equal(0, SeriesRows(db));
        AssertNoStaging();
        Assert.False(Directory.Exists(unitFolder));
    }

    [Fact]
    public async Task Failed_save_leaves_nothing_behind()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        WriteSeries(t.Path, 2);
        var series = await Scan(t.Path);
        // A file where the unit's folder should be: the final move fails after the rows have been written.
        var blocker = FreshUnitFolder(unit.id!.Value);
        await File.WriteAllTextAsync(blocker, "not a folder", TestContext.Current.CancellationToken);
        try
        {
            await Assert.ThrowsAnyAsync<IOException>(() => SeriesSaver.SaveAsync(Request(series, unit.id!.Value), null, TestContext.Current.CancellationToken));
            Assert.Equal(0, SeriesRows(db));
            AssertNoStaging();
        }
        finally
        {
            File.Delete(blocker);
        }
    }

    [Fact]
    public async Task Baseline_and_links_are_applied()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        using var t = new TempFolder();
        WriteSeries(t.Path, 2);
        var result = await SeriesSaver.SaveAsync(
            Request(await Scan(t.Path), unit.id!.Value, baseline: true, session: session.Id, tests: new[] { "t1" }, issue: 5, qc: 7, description: "Annual"),
            null, TestContext.Current.CancellationToken, now: new DateTime(2026, 11, 7, 12, 0, 0));
        var saved = ImageSeriesManager.Get(result.SeriesId)!;
        Assert.True(saved.IsBaseline);
        Assert.Equal(session.Id, saved.TestSessionId);
        Assert.Equal(new[] { "t1" }, ImageSeriesManager.LinkedTests(result.SeriesId));
        Assert.Equal(5, saved.TestIssueId);
        Assert.Equal(7, saved.QcRecordId);
        Assert.Equal("Annual", saved.Description);
        Assert.Equal(2, result.Files);
        Assert.Equal(saved.SizeBytes, result.Bytes);
    }

    /// <summary>A folder with one file in it, and where it should be moved to.</summary>
    private static (string From, string To, string File) FolderToMove(TempFolder t)
    {
        var from = Path.Combine(t.Path, "staging");
        Directory.CreateDirectory(from);
        var file = Path.Combine(from, "0001.dcm");
        File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
        return (from, Path.Combine(t.Path, "final"), file);
    }

    /// <summary>Only Windows refuses to rename a folder while a file in it is open; macOS and Linux allow it.</summary>
    private const string WindowsOnlyLock = "Folder locks from open files are Windows-only.";

    /// <summary>The file open the way a virus scanner has it: reading, and letting everyone else do anything.</summary>
    private static FileStream OpenLikeAScanner(string file) =>
        new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    [Fact]
    public async Task A_folder_whose_file_is_briefly_open_elsewhere_is_moved_once_it_is_released()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnlyLock);
        using var t = new TempFolder();
        var (from, to, file) = FolderToMove(t);

        // The reason the move is retried: Windows will not rename a folder while a file in it is open.
        using (OpenLikeAScanner(file))
            Assert.ThrowsAny<IOException>(() => Directory.Move(from, to));

        var scanner = OpenLikeAScanner(file);
        var release = Task.Run(async () => { await Task.Delay(150); scanner.Dispose(); }, TestContext.Current.CancellationToken);
        await SeriesSaver.MoveFolderAsync(from, to);
        await release;

        Assert.False(Directory.Exists(from));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(to, "0001.dcm")));
    }

    [Fact]
    public async Task A_folder_that_stays_locked_is_reported_after_the_last_attempt()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnlyLock);
        using var t = new TempFolder();
        var (from, to, file) = FolderToMove(t);
        using (OpenLikeAScanner(file))
            await Assert.ThrowsAnyAsync<IOException>(() => SeriesSaver.MoveFolderAsync(from, to, attempts: 3, firstDelayMs: 5));
        Assert.True(Directory.Exists(from));
        Assert.False(Directory.Exists(to));

        await SeriesSaver.MoveFolderAsync(from, to, attempts: 1);                       // free again: moved at once
        Assert.True(Directory.Exists(to));
    }

    [Fact]
    public async Task A_folder_that_is_not_there_fails_straight_away()
    {
        using var t = new TempFolder();
        await Assert.ThrowsAnyAsync<IOException>(() => SeriesSaver.MoveFolderAsync(Path.Combine(t.Path, "missing"), Path.Combine(t.Path, "x")));
    }

    [Fact]
    public async Task A_siemens_series_keeps_its_reconstruction_in_the_record_and_its_two_elements_in_the_files()
    {
        // Plan steps 5.9h and 5.9j (D102): TechniqueJson gets "Reconstruction"; each saved file keeps Siemens' creator, method and
        // strength, and no other private element.
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        WriteSeries(t.Path, 2, ds => SiemensReconstructionFixture.With(ds));
        var result = await SeriesSaver.SaveAsync(Request(await Scan(t.Path), unit.id!.Value), null, TestContext.Current.CancellationToken);

        var saved = ImageSeriesManager.Get(result.SeriesId)!;
        Assert.Equal(SiemensReconstructionFixture.Expected, saved.Technique[PrivateReconstruction.TechniqueName]);
        Assert.Equal(SiemensReconstructionFixture.Kernel, saved.Technique["Kernel"]);
        foreach (var f in ImageSeriesManager.Files(result.SeriesId))
        {
            var path = Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(f.RelativePath.Split('/')).ToArray());
            var ds = DicomFile.Open(path).Dataset;
            Assert.Equal(new[] { "(0029,0010)", "(0029,1011)", "(0029,1043)" },
                ds.Where(i => i.Tag.IsPrivate).Select(i => $"({i.Tag.Group:X4},{i.Tag.Element:X4})").Order(StringComparer.Ordinal).ToArray());
            Assert.Equal(SiemensReconstructionFixture.Expected, DicomFileReader.Read(path).Header!.Image!.Technique[PrivateReconstruction.TechniqueName]);
        }
    }
}
