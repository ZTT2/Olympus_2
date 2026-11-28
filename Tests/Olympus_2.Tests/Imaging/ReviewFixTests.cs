using Avalonia.Headless.XUnit;
using FellowOakDicom;
using FellowOakDicom.Imaging.Codec;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>Regression tests for the final review of the DICOM Viewer.</summary>
public class ReviewFixTests
{
    public ReviewFixTests() => TestEnvironment.UseInvariantNumbers();

    private static ImageFrame Uniform(int index) =>
        new(8, 8, Enumerable.Repeat((float)(index * 100), 64).ToArray()) { RowSpacingMm = 1, ColumnSpacingMm = 1 };

    private static async Task<(ViewerPaneViewModel Pane, TaskCompletionSource Gate)> SlowSecondSlice(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 3);
        var series = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pane = new ViewerPaneViewModel();
        pane.Load(series, (i, _) =>
        {
            if (i == 1) gate.Task.Wait();
            return Uniform(i);
        });
        await pane.LoadTask;
        return (pane, gate);
    }

    // A20-19: scrolling on cancelled the superseded slice's load task, so awaiting it threw.
    [Fact]
    public async Task A_superseded_slice_request_ends_quietly()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 8);
        var series = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var pane = new ViewerPaneViewModel();
        try
        {
            pane.Load(series, (i, _) =>
            {
                if (i == 1) gate.Task.Wait();
                return Uniform(i);
            });
            await pane.LoadTask;

            pane.ShowSlice(1, notify: false);   // waits for the gated slice
            var superseded = pane.LoadTask;
            pane.ShowSlice(7, notify: false);   // a newer request supersedes it
            await pane.LoadTask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            var failure = await Record.ExceptionAsync(() => superseded.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            Assert.Null(failure);
            Assert.Equal(7, pane.SliceIndex);
        }
        finally
        {
            gate.TrySetResult();
        }
    }

    [Fact]
    public async Task Measurement_waits_for_the_current_slice()
    {
        using var t = new TempFolder();
        var (pane, gate) = await SlowSecondSlice(t);
        using var _ = pane;
        pane.Step(1);
        Assert.False(pane.IsFrameCurrent);
        Assert.Null(pane.BeginShape(ViewerTool.Rectangle, new PixelPoint(1, 1)));
        gate.SetResult();
        await pane.LoadTask;
        Assert.True(pane.IsFrameCurrent);
        var a = pane.BeginShape(ViewerTool.Rectangle, new PixelPoint(1, 1))!;
        pane.EndShape(new PixelPoint(5, 5));
        Assert.Equal(100, a.Stats!.Mean, 3);
    }

    [Fact]
    public async Task Annotation_added_while_loading_is_measured_when_its_frame_arrives()
    {
        using var t = new TempFolder();
        var (pane, gate) = await SlowSecondSlice(t);
        using var _ = pane;
        pane.Step(1);
        var a = new Annotation(AnnotationKind.Rectangle);
        a.Points.AddRange(new[] { new PixelPoint(1, 1), new PixelPoint(5, 5) });
        pane.Annotations.Add(a);
        pane.Remeasure(a);
        Assert.Null(a.Stats);
        gate.SetResult();
        await pane.LoadTask;
        Assert.StartsWith("Mean 100.0", a.ValueText);
    }

    [Fact]
    public async Task Abandoned_loads_are_skipped()
    {
        var loads = new List<int>();
        using var gate = new ManualResetEventSlim(false);
        using var cache = new FrameCache(200, (i, _) =>
        {
            lock (loads) loads.Add(i);
            if (!gate.Wait(TimeSpan.FromSeconds(30))) throw new TimeoutException("gate was never released");
            return Uniform(i);
        }, prefetch: 0);
        // Two loader slots: frames 0 and 1 start at once (each is current when it asks) and block on the gate.
        // Frames 2..50 then queue for a slot; by the time one frees up the viewer is on 100, so each is skipped.
        var requests = new List<Task<ImageFrame?>>();
        for (var i = 0; i <= 50; i++) requests.Add(cache.GetAsync(i, CancellationToken.None));
        var last = cache.GetAsync(100, CancellationToken.None);
        gate.Set();
        Assert.NotNull(await last.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        // Every request settles (a slot's load may start on the pool after 100 has finished when the machine is busy).
        await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        lock (loads)
            Assert.Equal(new[] { 0, 1, 100 }, loads.OrderBy(x => x).ToArray());
    }

    [Fact]
    public async Task Roi_stats_are_computed_when_drawing_ends()
    {
        using var t = new TempFolder();
        var (pane, gate) = await SlowSecondSlice(t);
        using var _ = pane;
        gate.SetResult();
        var a = pane.BeginShape(ViewerTool.Rectangle, new PixelPoint(1, 1))!;
        pane.UpdateShape(new PixelPoint(4, 4));
        Assert.Null(a.Stats);
        pane.UpdateShape(new PixelPoint(5, 5));
        pane.EndShape(new PixelPoint(5, 5));
        Assert.NotNull(a.Stats);
    }

    [Fact]
    public void Garbage_after_the_dicm_preamble_never_throws()
    {
        using var t = new TempFolder();
        for (var seed = 0; seed < 25; seed++)
        {
            var random = new Random(seed);
            var bytes = new byte[132 + 400];
            "DICM"u8.ToArray().CopyTo(bytes, 128);
            random.NextBytes(bytes.AsSpan(132));
            var path = t.File($"g{seed}.dcm");
            File.WriteAllBytes(path, bytes);
            var r = DicomFileReader.Read(path);
            Assert.True(r.Header is not null || !string.IsNullOrEmpty(r.SkipReason));
        }
    }

    [Fact]
    public void Compressed_multiframe_frame_is_decoded()
    {
        using var t = new TempFolder();
        var file = new DicomFile(SyntheticDicom.MultiFrame(5));
        var rle = new DicomTranscoder(DicomTransferSyntax.ExplicitVRLittleEndian, DicomTransferSyntax.RLELossless).Transcode(file);
        var path = t.File("rle.dcm");
        rle.Save(path);
        var header = DicomFileReader.Read(path).Header!;
        Assert.Equal(30, DicomPixelLoader.Load(header, 3).ValueAt(0, 0), 3);
    }

    [AvaloniaFact]
    public async Task Thumbnail_is_at_most_64_pixels()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2, size: 256);
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ThumbnailsTask;
        var thumb = vm.Series.Single().Thumbnail!;
        Assert.True(thumb.PixelSize.Width <= 64 && thumb.PixelSize.Height <= 64, thumb.PixelSize.ToString());
    }

    [AvaloniaFact]
    public async Task Header_is_read_once_after_fast_scrolling()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 6);
        using var vm = new DicomViewerViewModel();
        var reads = 0;
        vm.HeaderReader = path => { Interlocked.Increment(ref reads); return DicomFileReader.ReadTags(path); };
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.Header;
        vm.ShowAllTags = true;
        await vm.HeaderTask;
        reads = 0;
        for (var i = 0; i < 5; i++) vm.ActivePane.Step(1);
        await vm.HeaderTask;
        Assert.Equal(1, reads);
        Assert.NotEmpty(vm.HeaderRows);
    }
}
