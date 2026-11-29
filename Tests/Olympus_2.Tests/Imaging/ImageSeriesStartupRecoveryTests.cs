using System.Security.Cryptography;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// A15-22 (WP-74): the rows of an image series are written before its folder leaves <c>Images/.staging</c>, so a save the
/// app stopped in between is finished at start-up (<see cref="StartupTasks.RecoverFiles"/>). Nothing is ever deleted.
/// </summary>
public class ImageSeriesStartupRecoveryTests
{
    private const int Slices = 3;

    private static async Task<int> Save(int unitId)
    {
        using var t = new TempFolder();
        SeriesSaverTests.WriteSeries(t.Path, Slices);
        var series = await SeriesSaverTests.Scan(t.Path);
        var result = await SeriesSaver.SaveAsync(SeriesSaverTests.Request(series, unitId), null, TestContext.Current.CancellationToken);
        return result.SeriesId;
    }

    /// <summary>
    /// A saved series whose folder is put back in staging: what a crash between registering and moving leaves. Unless
    /// <paramref name="justWritten"/>, the copy is dated an hour back, past the window in which a save may still be running.
    /// </summary>
    private static async Task<ImageSeries> InterruptedSave(TestDatabase db, bool justWritten = false)
    {
        var (_, unit) = db.AddSiteAndUnit();
        SeriesSaverTests.FreshUnitFolder(unit.id!.Value);
        var saved = ImageSeriesManager.Get(await Save(unit.id!.Value))!;
        var staging = SeriesSaver.StagingFolder(saved.Uid);
        Directory.CreateDirectory(Path.GetDirectoryName(staging)!);
        Directory.Move(ImageSeriesManager.FullFolder(saved), staging);
        if (!justWritten) DateBack(staging);
        Assert.True(ImageSeriesManager.Get(saved.Id)!.FilesMissing);
        return saved;
    }

    /// <summary>Dates a staging folder and its files an hour back.</summary>
    private static void DateBack(string folder)
    {
        var then = DateTime.UtcNow.AddHours(-1);
        foreach (var f in Directory.GetFiles(folder)) File.SetLastWriteTimeUtc(f, then);
        Directory.SetLastWriteTimeUtc(folder, then);
    }

    private static string ReadLog()
    {
        using var stream = new FileStream(LogService.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(stream).ReadToEnd();
    }

    /// <summary>The series is found on disk and every registered file reads back with its stored hash.</summary>
    private static void AssertOpens(int seriesId)
    {
        Assert.False(ImageSeriesManager.Get(seriesId)!.FilesMissing);
        var files = ImageSeriesManager.Files(seriesId);
        Assert.Equal(Slices, files.Count);
        foreach (var f in files)
        {
            var path = ImageSeriesManager.FullPath(f);
            Assert.Equal(f.Sha256, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant());
            Assert.Equal("PHANTOM", DicomFile.Open(path).Dataset.GetString(DicomTag.PatientName));
        }
    }

    [Fact]
    public async Task An_interrupted_save_is_moved_into_place_at_start_up_and_the_series_opens()
    {
        using var db = TestDatabase.Create();
        var s = await InterruptedSave(db);

        StartupTasks.RecoverFiles();

        AssertOpens(s.Id);
        Assert.False(Directory.Exists(SeriesSaver.StagingFolder(s.Uid)));
    }

    [Fact]
    public async Task The_staging_sweep_leaves_the_staging_copy_of_a_registered_series()
    {
        using var db = TestDatabase.Create();
        var s = await InterruptedSave(db);

        SimulationStore.Default.SweepStaging();

        Assert.Equal(Slices, Directory.GetFiles(SeriesSaver.StagingFolder(s.Uid)).Length);
        StartupTasks.RecoverFiles();
        AssertOpens(s.Id);
    }

    [Fact]
    public async Task A_save_whose_rows_cannot_be_taken_back_keeps_its_staging_copy_for_recovery()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        SeriesSaverTests.WriteSeries(t.Path, Slices);
        var series = await SeriesSaverTests.Scan(t.Path);
        // A file where the unit's folder should be makes the move fail; the trigger makes taking the rows back out fail too.
        var blocker = SeriesSaverTests.FreshUnitFolder(unit.id!.Value);
        await File.WriteAllTextAsync(blocker, "not a folder", TestContext.Current.CancellationToken);
        using (var c = db.Open()) Db.Execute(c, "CREATE TRIGGER KeepSeries BEFORE DELETE ON ImageSeries BEGIN SELECT RAISE(ABORT, 'held'); END");
        try
        {
            await Assert.ThrowsAnyAsync<IOException>(() =>
                SeriesSaver.SaveAsync(SeriesSaverTests.Request(series, unit.id!.Value), null, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(blocker);
            using var c = db.Open();
            Db.Execute(c, "DROP TRIGGER KeepSeries");
        }

        var s = Assert.Single(ImageSeriesManager.ForUnit(unit.id!.Value));
        Assert.True(Directory.Exists(SeriesSaver.StagingFolder(s.Uid)), "the staging copy of a registered series was deleted");
        DateBack(SeriesSaver.StagingFolder(s.Uid));
        StartupTasks.RecoverFiles();
        AssertOpens(s.Id);
    }

    [Fact]
    public async Task A_series_with_neither_folder_is_left_as_it_is()
    {
        using var db = TestDatabase.Create();
        var s = await InterruptedSave(db);
        using var lost = new TempFolder();
        Directory.Move(SeriesSaver.StagingFolder(s.Uid), Path.Combine(lost.Path, "gone"));

        StartupTasks.RecoverFiles();

        Assert.True(ImageSeriesManager.Get(s.Id)!.FilesMissing);
        Assert.Equal(Slices, ImageSeriesManager.Files(s.Id).Count);
    }

    [Fact]
    public async Task A_staging_folder_written_in_the_last_ten_minutes_is_left_for_the_save_that_may_still_be_running()
    {
        // Another Olympus may be between registering this series and moving its folder: moving it under that save would fail it.
        using var db = TestDatabase.Create();
        var s = await InterruptedSave(db, justWritten: true);

        StartupTasks.RecoverFiles();

        Assert.True(ImageSeriesManager.Get(s.Id)!.FilesMissing);
        Assert.Equal(Slices, Directory.GetFiles(SeriesSaver.StagingFolder(s.Uid)).Length);
        DateBack(SeriesSaver.StagingFolder(s.Uid));
        StartupTasks.RecoverFiles();
        AssertOpens(s.Id);
    }

    /// <summary>Moves the staging folder into place as the last file is reported: what another Olympus's start-up recovery does mid-save.</summary>
    private sealed class MovedByAnotherOlympus(int unitId) : IProgress<int>
    {
        private static string[] StagingFolders()
        {
            var root = Path.Combine(GlobalConfig.assetPath_Images, SeriesSaver.StagingFolderName);
            return Directory.Exists(root) ? Directory.GetDirectories(root) : [];
        }

        private readonly string[] _before = StagingFolders();

        public void Report(int value)
        {
            if (value < Slices) return;
            var staging = Assert.Single(StagingFolders().Except(_before));
            var unitFolder = Path.Combine(GlobalConfig.assetPath_Images, unitId.ToString());
            Directory.CreateDirectory(unitFolder);
            Directory.Move(staging, Path.Combine(unitFolder, Path.GetFileName(staging)));
        }
    }

    [Fact]
    public async Task A_save_whose_folder_another_Olympus_already_moved_into_place_is_kept()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        SeriesSaverTests.FreshUnitFolder(unit.id!.Value);
        using var t = new TempFolder();
        SeriesSaverTests.WriteSeries(t.Path, Slices);
        var series = await SeriesSaverTests.Scan(t.Path);

        var result = await SeriesSaver.SaveAsync(SeriesSaverTests.Request(series, unit.id!.Value), new MovedByAnotherOlympus(unit.id!.Value),
            TestContext.Current.CancellationToken);

        Assert.Equal(Slices, result.Files);
        AssertOpens(result.SeriesId);
    }

    [Fact]
    public async Task A_series_with_neither_folder_is_not_reported_at_every_start()
    {
        using var db = TestDatabase.Create();
        var s = await InterruptedSave(db);
        using var lost = new TempFolder();
        Directory.Move(SeriesSaver.StagingFolder(s.Uid), Path.Combine(lost.Path, "gone"));
        var before = ReadLog().Length;

        StartupTasks.RecoverFiles();

        Assert.DoesNotContain(s.Uid, ReadLog()[before..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_staging_folder_that_belongs_to_no_series_is_logged_and_kept()
    {
        using var db = TestDatabase.Create();
        var orphan = SeriesSaver.StagingFolder(Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(orphan);
        await File.WriteAllTextAsync(Path.Combine(orphan, "0001.dcm"), "orphan", TestContext.Current.CancellationToken);
        DateBack(orphan);
        try
        {
            StartupTasks.RecoverFiles();

            Assert.True(File.Exists(Path.Combine(orphan, "0001.dcm")));
            Assert.Contains(Path.GetFileName(orphan), ReadLog(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(orphan, true);
        }
    }

    [Fact]
    public async Task A_series_already_in_place_is_not_touched_and_a_stray_staging_folder_is_kept()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        SeriesSaverTests.FreshUnitFolder(unit.id!.Value);
        var id = await Save(unit.id!.Value);
        var stray = SeriesSaver.StagingFolder(ImageSeriesManager.Get(id)!.Uid);
        Directory.CreateDirectory(stray);
        await File.WriteAllTextAsync(Path.Combine(stray, "0001.dcm"), "stray", TestContext.Current.CancellationToken);
        try
        {
            StartupTasks.RecoverFiles();

            AssertOpens(id);
            Assert.True(File.Exists(Path.Combine(stray, "0001.dcm")));
        }
        finally
        {
            Directory.Delete(stray, true);
        }
    }
}
