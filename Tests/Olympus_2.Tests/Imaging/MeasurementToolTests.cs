using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using PixelPoint = Olympus_2.Models.Imaging.PixelPoint;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Imaging;

public class MeasurementToolTests
{
    public MeasurementToolTests() => TestEnvironment.UseInvariantNumbers();

    private static async Task<ViewerPaneViewModel> Loaded(TempFolder t, int slices = 3)
    {
        SyntheticDicom.WriteCtSeries(t.Path, slices, sliceSpacing: 5);
        var series = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
        var pane = new ViewerPaneViewModel();
        pane.Load(series);
        await pane.LoadTask;
        return pane;
    }

    private static Annotation Draw(ViewerPaneViewModel pane, ViewerTool tool, PixelPoint from, PixelPoint to)
    {
        var a = pane.BeginShape(tool, from)!;
        pane.UpdateShape(to);
        pane.EndShape(to);
        return a;
    }

    [Fact]
    public async Task Distance_tool_creates_measured_annotation()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var a = Draw(pane, ViewerTool.Distance, new PixelPoint(10, 10), new PixelPoint(30, 10));
        Assert.Equal("10.0 mm", a.ValueText);
        Assert.Single(pane.Annotations);
        Assert.Same(a, pane.Selected);
    }

    [Fact]
    public async Task Angle_needs_three_clicks()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var a = Draw(pane, ViewerTool.Angle, new PixelPoint(20, 10), new PixelPoint(10, 10));
        Assert.Equal(string.Empty, a.ValueText);
        var again = pane.BeginShape(ViewerTool.Angle, new PixelPoint(10, 20));
        Assert.Same(a, again);
        pane.EndShape(new PixelPoint(10, 20));
        Assert.Equal("90.0°", a.ValueText);
        Assert.Single(pane.Annotations);
    }

    [Fact]
    public async Task Ellipse_tool_stats_on_disc()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var a = Draw(pane, ViewerTool.Ellipse, new PixelPoint(27, 27), new PixelPoint(37, 37));
        Assert.Equal(100, a.Stats!.Mean, 1);
        Assert.StartsWith("Mean 100.0 HU", a.ValueText);
    }

    [Fact]
    public async Task Tiny_drag_does_not_leave_an_empty_roi()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        Draw(pane, ViewerTool.Rectangle, new PixelPoint(10, 10), new PixelPoint(10.1, 10.1));
        Assert.Empty(pane.Annotations);
    }

    [Fact]
    public async Task Annotations_are_per_slice()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        Draw(pane, ViewerTool.Distance, new PixelPoint(10, 10), new PixelPoint(30, 10));
        pane.Step(1);
        Assert.Empty(pane.Annotations);
        pane.Step(-1);
        Assert.Single(pane.Annotations);
    }

    [Fact]
    public async Task Delete_removes_selected()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        Draw(pane, ViewerTool.Distance, new PixelPoint(10, 10), new PixelPoint(30, 10));
        pane.DeleteSelected();
        Assert.Empty(pane.Annotations);
        Assert.Null(pane.Selected);
    }

    [Fact]
    public async Task Moving_a_roi_remeasures()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var a = Draw(pane, ViewerTool.Ellipse, new PixelPoint(31, 31), new PixelPoint(33, 33));
        Assert.Equal(100, a.Stats!.Mean, 1);
        pane.MoveAnnotation(a, 0, 23);
        Assert.Equal(0, a.Stats!.Mean, 1);
    }

    [Fact]
    public async Task Hit_test_finds_annotation_near_its_line()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var a = Draw(pane, ViewerTool.Distance, new PixelPoint(10, 10), new PixelPoint(30, 10));
        Assert.Same(a, pane.HitTest(new PixelPoint(20, 11), 2));
        Assert.Null(pane.HitTest(new PixelPoint(20, 20), 2));
    }

    [Fact]
    public async Task Profile_selection_exposes_fwhm()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        Draw(pane, ViewerTool.Profile, new PixelPoint(8, 32), new PixelPoint(56, 32));
        Assert.NotNull(pane.SelectedProfile);
        Assert.Equal(20, pane.SelectedFwhm!.Value, 0);
    }

    [Fact]
    public async Task Freehand_drag_creates_polygon_roi()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var a = pane.BeginShape(ViewerTool.Freehand, new PixelPoint(26, 26))!;
        foreach (var p in new[] { new PixelPoint(38, 26), new PixelPoint(38, 38), new PixelPoint(26, 38) }) pane.UpdateShape(p);
        pane.EndShape(new PixelPoint(26, 38));
        Assert.True(a.Points.Count >= 4);
        Assert.Equal(100, a.Stats!.Mean, 1);
    }

    [Fact]
    public async Task Text_tool_adds_an_editable_note()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var a = Draw(pane, ViewerTool.Text, new PixelPoint(5, 5), new PixelPoint(5, 5));
        Assert.Equal("Note", a.ValueText);
        a.Label = "Streak";
        Assert.Equal("Streak", a.ValueText);
    }

    [AvaloniaFact]
    public async Task Canvas_drag_with_distance_tool_adds_annotation()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var canvas = new DicomImageCanvas { Pane = pane, Tool = ViewerTool.Distance, Width = 320, Height = 320 };
        var window = TestWindows.Show(canvas, 320, 320);
        window.MouseDown(new Point(100, 160), MouseButton.Left);
        window.MouseMove(new Point(150, 160), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(200, 160), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(200, 160), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var a = Assert.Single(pane.Annotations);
        Assert.EndsWith(" mm", a.ValueText);
        Assert.Equal(100 / canvas.Scale * 0.5, double.Parse(a.ValueText.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture), 1);
        Assert.NotNull(window.CaptureRenderedFrame());
        window.Close();
    }

    /// <summary>The pointer the canvas pressed with, so a test can take its capture away as another window or a popup does.</summary>
    private static Func<IPointer> PressedPointer(DicomImageCanvas canvas)
    {
        IPointer? pointer = null;
        canvas.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer,
            Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        return () => pointer!;
    }

    /// <summary>A02-11: losing the pointer mid-stroke drops the half-drawn shape; the finished one stays as it was.</summary>
    [AvaloniaFact]
    public async Task Losing_the_pointer_while_drawing_drops_the_unfinished_shape()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var canvas = new DicomImageCanvas { Pane = pane, Tool = ViewerTool.Distance, Width = 320, Height = 320 };
        var pointer = PressedPointer(canvas);
        var window = TestWindows.Show(canvas, 320, 320);
        try
        {
            window.MouseDown(new Point(100, 160), MouseButton.Left);
            window.MouseMove(new Point(200, 160), RawInputModifiers.LeftMouseButton);
            window.MouseUp(new Point(200, 160), MouseButton.Left);
            var finished = Assert.Single(pane.Annotations);
            var points = finished.Points.ToList();
            var value = finished.ValueText;

            window.MouseDown(new Point(100, 220), MouseButton.Left);
            window.MouseMove(new Point(180, 220), RawInputModifiers.LeftMouseButton);
            pointer().Capture(null);   // capture lost, and no release follows
            window.MouseMove(new Point(260, 260));
            Dispatcher.UIThread.RunJobs();

            Assert.Same(finished, Assert.Single(pane.Annotations));
            Assert.Equal(points, finished.Points);
            Assert.Equal(value, finished.ValueText);

            // The next stroke draws one new shape as usual.
            window.MouseDown(new Point(100, 280), MouseButton.Left);
            window.MouseMove(new Point(200, 280), RawInputModifiers.LeftMouseButton);
            window.MouseUp(new Point(200, 280), MouseButton.Left);
            Assert.Equal(2, pane.Annotations.Count);
        }
        finally { window.Close(); }
    }

    /// <summary>A02-11: losing the pointer while moving a measurement puts it back, measured, and later hovering does not move it.</summary>
    [AvaloniaFact]
    public async Task Losing_the_pointer_while_moving_puts_the_measurement_back()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var roi = Draw(pane, ViewerTool.Rectangle, new PixelPoint(4, 4), new PixelPoint(20, 20));
        var points = roi.Points.ToList();
        var value = roi.ValueText;
        Assert.NotNull(roi.Stats);
        var canvas = new DicomImageCanvas { Pane = pane, Tool = ViewerTool.Pointer, Width = 320, Height = 320 };
        var pointer = PressedPointer(canvas);
        var window = TestWindows.Show(canvas, 320, 320);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var inside = canvas.TranslatePoint(new Point(0, 0), window)!.Value + canvas.ImageToScreen(new PixelPoint(12, 4));
            window.MouseDown(inside, MouseButton.Left);
            window.MouseMove(inside + new Point(40, 30), RawInputModifiers.LeftMouseButton);
            Assert.NotEqual(points, roi.Points);   // it was being moved
            pointer().Capture(null);
            window.MouseMove(inside + new Point(80, 60));
            Dispatcher.UIThread.RunJobs();

            Assert.Same(roi, Assert.Single(pane.Annotations));
            Assert.Equal(points, roi.Points);
            Assert.NotNull(roi.Stats);
            Assert.Equal(value, roi.ValueText);
        }
        finally { window.Close(); }
    }
}
