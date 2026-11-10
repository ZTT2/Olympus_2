using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The fast reader of uncompressed pixel data must give exactly the frames fo-dicom gives, and step aside for
/// everything else. Also the preload that uses it: during the scan, after an import, and in the panes.
/// </summary>
public class NativePixelReaderTests
{
    private const int Size = 32;   // 2 KB of pixel data: enough for the header read to leave it in the file

    /// <summary>Stored values that exercise the masks: zero, small, the top of 12 bits, and bits above them.</summary>
    private static int[] Pattern(bool signed)
    {
        var edge = signed
            ? new[] { 0, 1, -1, 2047, -2047, -2048, 2048, 4095, -4096, 32767, -32768, 1234, -1234, 0x0800, 0x0FFF, 0x7000 }
            : new[] { 0, 1, 2047, 2048, 4095, 4096, 65535, 32768, 1234, 0x0FFF, 0x1000, 0xF000, 0x8001, 255, 256, 40000 };
        return Enumerable.Range(0, Size * Size).Select(i => i < edge.Length ? edge[i] : (i * 37 + 11) % (signed ? 2000 : 4000) - (signed ? 1000 : 0)).ToArray();
    }

    private static DicomHeader Save(TempFolder t, DicomDataset ds, string name = "x.dcm")
    {
        var path = t.File(name);
        new DicomFile(ds).Save(path);
        return DicomFileReader.Read(path).Header!;
    }

    private static void AssertSameAsFoDicom(DicomHeader header, int frame = 0)
    {
        Assert.NotNull(header.NativePixels);
        var fast = NativePixelReader.TryRead(header, header.Image!, frame);
        Assert.NotNull(fast);
        var reference = DicomPixelLoader.LoadWithFoDicom(header, frame);
        var differing = Enumerable.Range(0, reference.Values.Length).Where(i => fast![i] != reference.Values[i]).Take(8)
            .Select(i => $"[{i}] fast {fast![i]} fo-dicom {reference.Values[i]}").ToList();
        Assert.True(differing.Count == 0, "the fast reader's values differ from fo-dicom's: " + string.Join("; ", differing));

        var loaded = DicomPixelLoader.Load(header, frame);   // the public entry point takes the fast reader
        Assert.True(loaded.Values.AsSpan().SequenceEqual(reference.Values));
        Assert.Equal((reference.Width, reference.Height, reference.Units, reference.InvertDisplay), (loaded.Width, loaded.Height, loaded.Units, loaded.InvertDisplay));
        Assert.Equal((reference.RowSpacingMm, reference.ColumnSpacingMm, reference.HeaderWindowCentre, reference.HeaderWindowWidth),
            (loaded.RowSpacingMm, loaded.ColumnSpacingMm, loaded.HeaderWindowCentre, loaded.HeaderWindowWidth));
        Assert.Null(loaded.Rgb);
    }

    [Theory]
    [InlineData(false, 16, "MONOCHROME2", 1, 0)]
    [InlineData(false, 12, "MONOCHROME2", 1, -1024)]      // bits above the stored ones are not part of the value
    [InlineData(false, 16, "MONOCHROME1", 1, 0)]
    [InlineData(false, 16, "MONOCHROME2", 0.37, -12.5)]   // a slope that does not divide evenly
    [InlineData(true, 16, "MONOCHROME2", 1, 0)]
    [InlineData(true, 12, "MONOCHROME2", 1, 0)]
    [InlineData(true, 12, "MONOCHROME2", 2.5, -3)]
    [InlineData(true, 10, "MONOCHROME1", 1, 100)]
    public void Sixteen_bit_frames_match_fo_dicom_exactly(bool signed, int bitsStored, string photometric, double slope, double intercept)
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.MonoSlice(photometric, signed, Pattern(signed), Size, Size, bitsStored: bitsStored, slope: slope, intercept: intercept);
        AssertSameAsFoDicom(Save(t, ds));
    }

    [Fact]
    public void A_ct_slice_matches_fo_dicom_exactly_and_is_in_hu()
    {
        using var t = new TempFolder();
        var header = Save(t, SyntheticDicom.CtSlice(size: 64, spacing: 0.5));
        AssertSameAsFoDicom(header);
        var frame = DicomPixelLoader.Load(header, 0);
        Assert.Equal("HU", frame.Units);
        Assert.Equal(100, frame.ValueAt(32, 32), 3);
        Assert.Equal(-1000, frame.ValueAt(0, 0), 3);
    }

    [Fact]
    public void Eight_bit_frames_match_fo_dicom_exactly()
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.MonoSlice(rows: Size, cols: Size, slope: 2, intercept: -5);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)8);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)8);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)7);
        ds.AddOrUpdate(new DicomOtherByte(DicomTag.PixelData, Enumerable.Range(0, Size * Size).Select(i => (byte)(i * 7)).ToArray()));
        AssertSameAsFoDicom(Save(t, ds));
    }

    [Fact]
    public void Every_frame_of_a_multi_frame_object_matches_fo_dicom()
    {
        using var t = new TempFolder();
        var header = Save(t, SyntheticDicom.MultiFrame(3, rows: Size, cols: Size));
        Assert.Equal(3, header.FrameCount);
        if (header.NativePixels is { SamplesPerPixel: 1 })
            for (var frame = 0; frame < 3; frame++) AssertSameAsFoDicom(header, frame);
        else
            Assert.Null(NativePixelReader.TryRead(header, header.Image!, 0));   // a colour multi-frame goes to fo-dicom

        Assert.Null(NativePixelReader.TryRead(header, header.Image!, 3));       // no such frame: fo-dicom reports it
        Assert.Throws<DicomPixelException>(() => DicomPixelLoader.Load(header, 3));
    }

    [Fact]
    public void Colour_tiny_and_undecodable_files_are_left_to_fo_dicom()
    {
        using var t = new TempFolder();
        var colour = Save(t, SyntheticDicom.RgbSlice(Size, Size), "rgb.dcm");
        Assert.Null(NativePixelReader.TryRead(colour, colour.Image!, 0));
        Assert.NotNull(DicomPixelLoader.Load(colour, 0).Rgb);

        // Tiny pixel data: fo-dicom reads it into memory and reports no position; the fast header reader knows
        // where it is. Either way the value is the same.
        var tiny = Save(t, SyntheticDicom.MonoSlice(pixels: new[] { 562, 0, 0, 0 }, rows: 2, cols: 2, slope: 2, intercept: -1024), "tiny.dcm");
        Assert.Null(DicomFileReader.ReadWithFoDicom(tiny.FilePath).Header!.NativePixels);
        Assert.Equal(100, DicomPixelLoader.LoadWithFoDicom(tiny, 0).ValueAt(0, 0), 3);
        Assert.Equal(100, DicomPixelLoader.Load(tiny, 0).ValueAt(0, 0), 3);

        var undecodable = Save(t, SyntheticDicom.UndecodableSlice(), "bad.dcm");
        Assert.Null(undecodable.NativePixels);
        Assert.Null(DicomPixelLoader.TryLoadFast(undecodable, 0));
    }

    [Fact]
    public void A_file_cut_short_or_removed_after_the_scan_is_not_read_by_the_fast_reader()
    {
        using var t = new TempFolder();
        var header = Save(t, SyntheticDicom.MonoSlice(pixels: Pattern(false), rows: Size, cols: Size));
        Assert.NotNull(NativePixelReader.TryRead(header, header.Image!, 0));

        using (var stream = new FileStream(header.FilePath, FileMode.Open, FileAccess.Write))
            stream.SetLength(header.NativePixels!.Offset + 100);
        Assert.Null(NativePixelReader.TryRead(header, header.Image!, 0));

        File.Delete(header.FilePath);
        Assert.Null(NativePixelReader.TryRead(header, header.Image!, 0));
        Assert.Throws<DicomPixelException>(() => DicomPixelLoader.Load(header, 0));   // reported as before
    }

    // ------------------------------------------------------------------ preload

    private static int Decoded(ImportedSeries s) => SeriesPreloader.FramesOf(s).Count;

    [Fact]
    public async Task A_scan_with_a_budget_decodes_the_frames_it_reads_and_a_plain_scan_decodes_none()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 5, size: 64);

        var plain = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
        Assert.Equal(0, Decoded(plain));

        var preloaded = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None, long.MaxValue)).Series.Single();
        Assert.Equal(5, Decoded(preloaded));
        for (var i = 0; i < 5; i++)
        {
            var (header, frame) = preloaded.FrameAt(i);   // each frame is stored at its place in the sorted series
            Assert.True(SeriesPreloader.FramesOf(preloaded).Get(i)!.Values.AsSpan().SequenceEqual(DicomPixelLoader.LoadWithFoDicom(header, frame).Values));
        }

        // A budget of two frames decodes two; the others are decoded when they are shown.
        var twoFrames = 2L * 64 * 64 * sizeof(float);
        var limited = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None, twoFrames)).Series.Single();
        Assert.Equal(2, Decoded(limited));
    }

    [Fact]
    public async Task Preloading_fills_what_the_scan_left_within_the_budget_and_stops_when_cancelled()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, size: 64, seriesDescription: "A");
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "b"), 4, size: 64, seriesDescription: "B");
        var series = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series;
        Assert.Equal(4L * 64 * 64 * sizeof(float), SeriesPreloader.DecodedBytes(series[0]));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await SeriesPreloader.PreloadAsync(series, long.MaxValue, cancelled.Token);
        Assert.All(series, s => Assert.Equal(0, Decoded(s)));

        // Room for one series only: the first is decoded whole, the second not at all.
        await SeriesPreloader.PreloadAsync(series, SeriesPreloader.DecodedBytes(series[0]), CancellationToken.None);
        Assert.Equal(new[] { 4, 0 }, series.Select(Decoded));

        await SeriesPreloader.PreloadAsync(series, long.MaxValue, CancellationToken.None);
        Assert.Equal(new[] { 4, 4 }, series.Select(Decoded));

        SeriesPreloader.FramesOf(series[0]).Clear();
        Assert.Equal(0, Decoded(series[0]));
        Assert.Null(SeriesPreloader.FramesOf(series[0]).Get(0));
    }

    [Fact]
    public async Task The_frame_cache_hands_out_a_preloaded_frame_without_decoding()
    {
        var ready = new ImageFrame(1, 1, new float[] { 42 });
        var loads = 0;
        using var cache = new FrameCache(3, (i, _) => { Interlocked.Increment(ref loads); return new ImageFrame(1, 1, new float[] { i }); },
            prefetch: 1, ready: i => i == 1 ? ready : null);

        Assert.True(cache.TryGetCached(1, out var cached));
        Assert.Same(ready, cached);
        Assert.Same(ready, await cache.GetAsync(1, CancellationToken.None));
        Assert.Equal(0, loads);
        Assert.Equal(0, cache.CachedBytes);                    // not counted against the cache's own budget

        Assert.Equal(0, (await cache.GetAsync(0, CancellationToken.None))!.Values[0]);   // not preloaded: decoded as before
        Assert.Equal(1, loads);
    }

    [AvaloniaFact]
    public async Task The_viewer_import_decodes_every_frame_and_closing_the_page_lets_them_go()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, size: 64, seriesDescription: "A");
        new DicomFile(SyntheticDicom.MultiFrame(3, rows: Size, cols: Size)).Save(Path.Combine(t.Path, "multi.dcm"));

        var viewer = new DicomViewerViewModel();
        await viewer.ImportPathsAsync(new[] { t.Path });
        await viewer.PreloadTask;
        await viewer.ThumbnailsTask;

        var all = viewer.Series.Select(i => i.Series).ToList();
        Assert.Equal(2, all.Count);
        Assert.All(all, s => Assert.Equal(s.FrameCount, Decoded(s)));   // the multi-frame object too, after the scan

        // The pane shows the very frame that was preloaded.
        var ct = all.Single(s => s.Modality == "CT");
        viewer.OpenInPane(viewer.Series.Single(i => ReferenceEquals(i.Series, ct)), viewer.Panes[0]);
        await viewer.Panes[0].LoadTask;
        Assert.Same(SeriesPreloader.FramesOf(ct).Get(viewer.Panes[0].SliceIndex), viewer.Panes[0].Frame);

        viewer.Dispose();
        Assert.All(all, s => Assert.Equal(0, Decoded(s)));
    }

    [Fact]
    public async Task The_warm_up_runs_an_import_and_leaves_nothing_behind()
    {
        var root = Path.Combine(Path.GetTempPath(), "Olympus", "ViewerWarmUp");
        var before = Directory.Exists(root) ? Directory.GetDirectories(root).ToHashSet() : new HashSet<string>();

        await DicomImportWarmUp.RunAsync();

        var left = Directory.Exists(root) ? Directory.GetDirectories(root).Where(d => !before.Contains(d)).ToList() : new List<string>();
        Assert.Empty(left);

        // Switched off (as the test suite has it), opening a viewer starts nothing.
        Assert.False(DicomImportWarmUp.Enabled);
        Assert.Same(Task.CompletedTask, DicomImportWarmUp.Start());
    }
}
