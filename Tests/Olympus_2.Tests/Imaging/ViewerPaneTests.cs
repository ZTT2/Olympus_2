using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using FellowOakDicom;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

public class ViewerPaneTests
{
    public ViewerPaneTests() => TestEnvironment.UseInvariantNumbers();

    private static async Task<ImportedSeries> Series(TempFolder t, int slices = 5)
    {
        SyntheticDicom.WriteCtSeries(t.Path, slices, sliceSpacing: 5);
        return (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
    }

    private static async Task<ViewerPaneViewModel> Loaded(TempFolder t, int slices = 5)
    {
        var pane = new ViewerPaneViewModel();
        pane.Load(await Series(t, slices));
        await pane.LoadTask;
        return pane;
    }

    [Fact]
    public async Task Step_clamps_at_ends()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.Step(-1);
        Assert.Equal(0, pane.SliceIndex);
        pane.Step(10);
        Assert.Equal(4, pane.SliceIndex);
        await pane.LoadTask;
        Assert.Equal("5 / 5", pane.SliceText);
    }

    [Fact]
    public async Task Preset_sets_window()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.ApplyPreset(2);
        Assert.Equal(new WindowLevel(-600, 1500), pane.Window);
        Assert.Equal("W 1500  L -600", pane.WindowText);
        pane.ApplyPreset(99);
        Assert.Equal(new WindowLevel(-600, 1500), pane.Window);
    }

    [Fact]
    public async Task Loading_a_second_series_never_shows_the_first_series_pending_frame()
    {
        using var t = new TempFolder();
        var a = await SeriesIn(Path.Combine(t.Path, "a"), size: 64);
        var b = await SeriesIn(Path.Combine(t.Path, "b"), size: 32);
        var release = new ManualResetEventSlim(false);
        var started = new ManualResetEventSlim(false);
        var finished = new ManualResetEventSlim(false);
        using var pane = new ViewerPaneViewModel();
        try
        {
            // Series A's first slice decodes slowly; B is dropped on the pane before A's slice arrives.
            pane.Load(a, (_, _) =>
            {
                started.Set();
                release.Wait(TimeSpan.FromSeconds(10));
                try { return new ImageFrame(64, 64, new float[64 * 64]); }
                finally { finished.Set(); }
            });
            Task superseded = pane.LoadTask; // A's load: it ends only after its slow decode and the continuation that must ignore it
            // A's decode must be running before B arrives: loading B cancels A's cache, and a decode not yet started is then skipped
            // (under load the thread pool had not started it, so A's decoder never ran and "finished" never came)
            Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            pane.Load(b, (_, _) => new ImageFrame(32, 32, new float[32 * 32]));
            await pane.LoadTask;
            Assert.Same(b, pane.Series);
            Assert.Equal(32, pane.Frame!.Width);

            release.Set();
            Assert.True(finished.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            // the superseded load has ended (it ends cancelled: B's load cancelled A's cache), so nothing of A can still reach the pane
            await superseded.ContinueWith(_ => { }, TaskScheduler.Default).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.Same(b, pane.Series);
            Assert.Equal(32, pane.Frame!.Width);
        }
        finally
        {
            release.Set();
        }
    }

    private static async Task<ImportedSeries> SeriesIn(string folder, int size)
    {
        SyntheticDicom.WriteCtSeries(folder, 2, size: size);
        return (await DicomSeriesLoader.ScanAsync(new[] { folder }, null, TestContext.Current.CancellationToken)).Series.Single();
    }

    [Fact]
    public async Task Right_drag_changes_width_and_centre()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.Window = new WindowLevel(40, 256);
        pane.AdjustWindow(10, -5);
        Assert.Equal(266, pane.Window.Width, 6);
        Assert.Equal(35, pane.Window.Centre, 6);
    }

    [Fact]
    public async Task Slice_text_and_position_text()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.Step(2);
        await pane.LoadTask;
        Assert.Equal("3 / 5", pane.SliceText);
        Assert.Equal("z = 10.0 mm", pane.PositionText);
    }

    [Fact]
    public async Task Window_starts_from_the_header()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        Assert.Equal(new WindowLevel(40, 400), pane.Window);
    }

    [Fact]
    public async Task Failed_slice_shows_error_and_keeps_scrolling()
    {
        using var t = new TempFolder();
        var series = await Series(t, 4);
        var pane = new ViewerPaneViewModel();
        pane.Load(series, (i, _) => i == 2 ? throw new DicomPixelException("Codec not available for JPEG 2000") : DicomPixelLoader.Load(series.FrameAt(i).Header, 0));
        await pane.LoadTask;
        pane.Step(2);
        await pane.LoadTask;
        Assert.Null(pane.Frame);
        Assert.Equal("Codec not available for JPEG 2000", pane.FrameError);
        pane.Step(1);
        await pane.LoadTask;
        Assert.NotNull(pane.Frame);
        Assert.Null(pane.FrameError);
        pane.Dispose();
    }

    [Fact]
    public async Task Reset_view_restores_zoom_pan_and_window()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.Zoom = 3; pane.PanX = 10; pane.Window = new WindowLevel(1, 2); pane.Invert = true;
        pane.ResetView();
        Assert.Equal(1, pane.Zoom);
        Assert.Equal(0, pane.PanX);
        Assert.Equal(new WindowLevel(40, 400), pane.Window);
        Assert.False(pane.Invert);
    }

    private static (Window Window, DicomImageCanvas Canvas) Host(ViewerPaneViewModel pane)
    {
        var canvas = new DicomImageCanvas { Pane = pane, Width = 300, Height = 300 };
        var window = new Window { Width = 300, Height = 300, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, canvas);
    }

    [AvaloniaFact]
    public async Task Canvas_renders_a_frame_headless()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.ApplyPreset(1);
        var (window, _) = Host(pane);
        var frame = window.CaptureRenderedFrame()!;
        using var fb = frame.Lock();
        byte Px(int x, int y) => System.Runtime.InteropServices.Marshal.ReadByte(fb.Address, y * fb.RowBytes + x * 4 + 1);
        Assert.True(Px(150, 150) > Px(290, 150) + 50, $"centre {Px(150, 150)}, edge {Px(290, 150)}");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Wheel_on_canvas_steps_slice()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var (window, _) = Host(pane);
        window.MouseWheel(new Point(150, 150), new Vector(0, -1));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, pane.SliceIndex);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Screen_and_image_coordinates_round_trip()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var (window, canvas) = Host(pane);
        var p = canvas.ScreenToImage(new Point(150, 150));
        Assert.Equal(32, p.X, 1);
        Assert.Equal(32, p.Y, 1);
        var back = canvas.ImageToScreen(p);
        Assert.Equal(150, back.X, 3);
        window.Close();
    }

    // ------------------------------------------------------------------ window fine-tuning

    [Fact]
    public async Task Nudge_steps_by_one_percent_of_the_width_and_at_least_one()
    {
        using var t = new TempFolder();
        var pane = await Loaded(t);
        pane.SetWindow(new WindowLevel(40, 400), notify: true);
        pane.NudgeWindow(1, 0);
        Assert.Equal(new WindowLevel(40, 404), pane.Window);
        pane.NudgeWindow(0, -1);
        Assert.Equal(40 - 4.04, pane.Window.Centre, 3);
        pane.SetWindow(new WindowLevel(0, 50), notify: true);
        pane.NudgeWindow(1, 0);                                   // 1 % would be 0.5
        Assert.Equal(51, pane.Window.Width);
        pane.SetWindow(new WindowLevel(0, 1), notify: true);
        pane.NudgeWindow(-1, 0);
        Assert.Equal(1, pane.Window.Width);
    }

    [Fact]
    public async Task A_nudge_notifies_so_window_sync_can_follow()
    {
        using var t = new TempFolder();
        var pane = await Loaded(t);
        var kinds = new List<ViewChangeKind>();
        pane.ViewChanged += (_, k) => kinds.Add(k);
        pane.NudgeWindow(0, 1);
        Assert.Equal(new[] { ViewChangeKind.Window }, kinds);
    }

    [Fact]
    public void Nudging_an_empty_pane_does_nothing()
    {
        using var pane = new ViewerPaneViewModel();
        var before = pane.Window;
        pane.NudgeWindow(1, 1);
        Assert.Equal(before, pane.Window);
    }
}
