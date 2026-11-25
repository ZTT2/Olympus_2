using System.IO.Compression;
using FellowOakDicom;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

public class DicomSeriesLoaderTests
{
    private static double Z(DicomHeader h) => h.Image!.Position![2];

    [Fact]
    public async Task Groups_two_series_and_sorts_by_position()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 4, sliceSpacing: 5, seriesDescription: "A");
        SyntheticDicom.WriteCtSeries(t.Path, 3, sliceSpacing: 2.5, seriesDescription: "B");
        var r = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None);
        Assert.Equal(2, r.Series.Count);
        var a = r.Series.Single(s => s.Description == "A");
        Assert.Equal(new[] { 0.0, 5, 10, 15 }, a.Slices.Select(Z));
        Assert.Equal(4, a.FrameCount);
        Assert.Empty(r.Skipped);
    }

    [Fact]
    public async Task Folder_with_junk_files_loads_the_good_ones_and_lists_the_rest()
    {
        using var t = new TempFolder();
        var files = SyntheticDicom.WriteCtSeries(t.Path, 3);
        File.WriteAllBytes(t.File("Thumbs.db"), new byte[] { 0, 1, 2, 3, 4, 5, 6 });
        File.WriteAllText(t.File("notes.txt"), "not an image");
        File.WriteAllBytes(t.File("bad.dcm"), File.ReadAllBytes(files[0])[..10]);
        var r = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None);
        Assert.Single(r.Series);
        Assert.Equal(3, r.Series[0].Slices.Count);
        Assert.Equal(3, r.Skipped.Count);
        Assert.All(r.Skipped, s => Assert.False(string.IsNullOrWhiteSpace(s.Reason)));
    }

    [Fact]
    public async Task Zip_is_extracted_and_its_temp_folder_reported()
    {
        using var t = new TempFolder();
        var src = Path.Combine(t.Path, "src");
        SyntheticDicom.WriteCtSeries(src, 2);
        var zip = t.File("series.zip");
        ZipFile.CreateFromDirectory(src, zip);
        var r = await DicomSeriesLoader.ScanAsync(new[] { zip }, null, CancellationToken.None);
        Assert.Single(r.Series);
        var temp = Assert.Single(r.TempFolders);
        Assert.True(Directory.Exists(temp));
        Directory.Delete(temp, true);
    }

    [Fact]
    public async Task Dicomdir_file_imports_its_folder()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2);
        File.WriteAllBytes(t.File("DICOMDIR"), new byte[] { 1, 2, 3 });
        var r = await DicomSeriesLoader.ScanAsync(new[] { t.File("DICOMDIR") }, null, CancellationToken.None);
        Assert.Single(r.Series);
        Assert.Contains(r.Skipped, s => s.Reason == DicomFileReader.DicomDirIndex);
    }

    [Fact]
    public async Task Missing_positions_fall_back_to_instance_number_with_warning()
    {
        using var t = new TempFolder();
        var uid = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        foreach (var n in new[] { 3, 1, 2 })
        {
            var ds = SyntheticDicom.CtSlice(z: 10 * n, seriesUid: uid, instance: n);
            ds.Remove(DicomTag.ImagePositionPatient);
            new DicomFile(ds).Save(t.File($"s{n}.dcm"));
        }
        var r = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None);
        var s = Assert.Single(r.Series);
        Assert.Equal(new int?[] { 1, 2, 3 }, s.Slices.Select(h => h.InstanceNumber));
        Assert.Contains(s.Warnings, w => w.Contains("instance number"));
    }

    [Fact]
    public async Task Cancellation_stops_the_scan()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 3);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, cts.Token));
    }

    [Fact]
    public async Task Multiframe_object_is_one_series_with_its_frames()
    {
        using var t = new TempFolder();
        new DicomFile(SyntheticDicom.MultiFrame(5)).Save(t.File("cine.dcm"));
        var r = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None);
        var s = Assert.Single(r.Series);
        Assert.Equal(5, s.FrameCount);
    }

    [Fact]
    public void Walker_skips_a_folder_that_throws_and_keeps_the_rest()
    {
        var tree = new Dictionary<string, string[]>
        {
            ["root"] = new[] { "root/a", "root/locked", "root/b" },
            ["root/a"] = new[] { "root/a/1" },
            ["root/b"] = new[] { "root/b/1" },
        };
        var skipped = new List<SkippedFile>();
        var files = DicomFolderWalker.Files("root", skipped, CancellationToken.None,
            f => f == "root/locked" ? throw new UnauthorizedAccessException("denied")
                : f == "root" ? new[] { "root/x.dcm" } : new[] { f + "/f.dcm" },
            f => f == "root/locked" ? throw new UnauthorizedAccessException("denied") : tree.GetValueOrDefault(f, Array.Empty<string>()));

        Assert.Equal(new[] { "root/x.dcm", "root/a/f.dcm", "root/a/1/f.dcm", "root/b/f.dcm", "root/b/1/f.dcm" }, files);
        var s = Assert.Single(skipped);
        Assert.Equal("root/locked", s.Path);
        Assert.StartsWith(DicomFolderWalker.FolderUnreadable, s.Reason);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Unreadable_subfolder_is_listed_as_skipped_and_the_rest_imports()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Removing read permission with a Unix file mode does not apply on Windows.");
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "good"), 3);
        var locked = Path.Combine(t.Path, "locked");
        Directory.CreateDirectory(locked);
        var mode = File.GetUnixFileMode(locked);
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            Assert.SkipWhen(Environment.UserName == "root", "root can read any folder.");
            var r = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None);
            Assert.Single(r.Series);
            var s = Assert.Single(r.Skipped);
            Assert.Equal(locked, s.Path);
        }
        finally { File.SetUnixFileMode(locked, mode); }
    }
}
