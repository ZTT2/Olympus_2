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
    public async Task Header_filter_matches_tag_name_or_value()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2);
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.Header;
        vm.ShowAllTags = true;
        await vm.HeaderTask;
        Assert.NotEmpty(vm.HeaderRows);
        vm.HeaderFilter = "0018,0060";
        Assert.Single(vm.HeaderRows, r => r.Tag == "(0018,0060)");
        vm.HeaderFilter = "STANDARD";
        Assert.Contains(vm.HeaderRows, r => r.Value == "STANDARD");
        vm.HeaderFilter = "kvp";
        Assert.Contains(vm.HeaderRows, r => r.Tag == "(0018,0060)");
    }

    [AvaloniaFact]
    public async Task Canvas_drag_with_distance_tool_adds_annotation()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var canvas = new DicomImageCanvas { Pane = pane, Tool = ViewerTool.Distance, Width = 320, Height = 320 };
        var window = new Window { Width = 320, Height = 320, Content = canvas };
        window.Show();
        Dispatcher.UIThread.RunJobs();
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
}
