using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using SkiaSharp;

namespace Olympus_2.Tests.Imaging;

public class PaneSyncTests
{
    public PaneSyncTests() => TestEnvironment.UseInvariantNumbers();

    private static double Disc(double x, double y, double offset) =>
        Math.Sqrt(x * x + y * y) <= 10 ? 100 + offset : Math.Sqrt(x * x + y * y) <= 12.8 ? offset : -1000;

    /// <summary>A viewer with series A (5 slices, 5 mm) in pane 1 and B (5 slices, 2.5 mm, +offset HU) in pane 2.</summary>
    private static async Task<(DicomViewerViewModel Vm, ViewerPaneViewModel A, ViewerPaneViewModel B)> TwoPanes(TempFolder t, double offset = 10)
    {
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 5, sliceSpacing: 5, hu: (x, y) => Disc(x, y, 0), seriesDescription: "A");
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "b"), 5, sliceSpacing: 2.5, hu: (x, y) => Disc(x, y, offset), seriesDescription: "B");
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        vm.Layout = 2;
        var a = vm.Panes[0]; var b = vm.Panes[1];
        vm.OpenInPane(vm.Series.Single(s => s.Title == "CT · A"), a);
        vm.OpenInPane(vm.Series.Single(s => s.Title == "CT · B"), b);
        await Task.WhenAll(a.LoadTask, b.LoadTask);
        vm.ActivePane = a;
        return (vm, a, b);
    }

    [AvaloniaFact]
    public void Layout_four_creates_four_panes_and_back_to_one_keeps_first()
    {
        using var vm = new DicomViewerViewModel();
        var first = vm.Panes[0];
        vm.Layout = 4;
        Assert.Equal(4, vm.Panes.Count);
        Assert.Equal(2, vm.PaneColumns);
        Assert.Same(first, vm.Panes[0]);
        vm.ActivePane = vm.Panes[3];
        vm.Layout = 1;
        Assert.Single(vm.Panes);
        Assert.Same(first, vm.Panes[0]);
        Assert.Same(first, vm.ActivePane);
        Assert.Equal(1, vm.PaneColumns);
        Assert.True(vm.IsLayout1);
        vm.Layout = 4;
        Assert.True(vm.IsLayout4);
        Assert.False(vm.IsLayout1);
        Assert.False(vm.IsLayout2);
    }

    [AvaloniaFact]
    public async Task Slice_sync_uses_position_not_index()
    {
        using var t = new TempFolder();
        var (vm, a, b) = await TwoPanes(t);
        using var _ = vm;
        Assert.True(vm.SyncSlices);
        a.Step(2);                               // z = 10 mm
        Assert.Equal(4, b.SliceIndex);           // z = 10 mm in a 2.5 mm series
        Assert.Equal(4, b.NearestSliceTo(11));
        Assert.Equal(0, b.NearestSliceTo(-50));
    }

    [AvaloniaFact]
    public async Task Sync_does_not_loop()
    {
        using var t = new TempFolder();
        var (vm, a, b) = await TwoPanes(t);
        using var _ = vm;
        var bChanges = 0;
        b.ViewChanged += (_, _) => bChanges++;
        vm.SyncWindow = true;
        vm.SyncZoom = true;
        a.Step(1);
        a.ApplyPreset(2);
        a.SetZoom(2, notify: true);
        Assert.Equal(0, bChanges);
        Assert.Equal(1, a.SliceIndex);
        Assert.Equal(a.Window, b.Window);
        Assert.Equal(2, b.Zoom);
    }

    [AvaloniaFact]
    public async Task Window_sync_copies_window_only_when_on()
    {
        using var t = new TempFolder();
        var (vm, a, b) = await TwoPanes(t);
        using var _ = vm;
        var before = b.Window;
        a.ApplyPreset(2);
        Assert.Equal(before, b.Window);
        vm.SyncWindow = true;
        a.ApplyPreset(3);
        Assert.Equal(a.Window, b.Window);
    }

    [AvaloniaFact]
    public async Task Roi_is_mirrored_with_difference()
    {
        using var t = new TempFolder();
        var (vm, a, b) = await TwoPanes(t, offset: 10);
        using var _ = vm;
        var roi = a.BeginShape(ViewerTool.Ellipse, new PixelPoint(28, 28))!;
        a.UpdateShape(new PixelPoint(36, 36));
        a.EndShape(new PixelPoint(36, 36));
        var mirror = Assert.Single(b.Annotations);
        Assert.Equal(roi.Id, mirror.MirrorOf);
        Assert.Equal(110, mirror.Stats!.Mean, 1);
        Assert.Contains("Δ 10.0", mirror.ValueText);
    }

    [AvaloniaFact]
    public async Task Moving_source_moves_mirror()
    {
        using var t = new TempFolder();
        var (vm, a, b) = await TwoPanes(t);
        using var _ = vm;
        var roi = a.BeginShape(ViewerTool.Rectangle, new PixelPoint(30, 30))!;
        a.EndShape(new PixelPoint(34, 34));
        a.MoveAnnotation(roi, 0, 23);
        var mirror = Assert.Single(b.Annotations);
        Assert.Equal(roi.Points[0].Y, mirror.Points[0].Y, 3);
        Assert.Equal(10, mirror.Stats!.Mean, 1);
    }

    [AvaloniaFact]
    public async Task Deleting_source_removes_mirror()
    {
        using var t = new TempFolder();
        var (vm, a, b) = await TwoPanes(t);
        using var _ = vm;
        var roi = a.BeginShape(ViewerTool.Ellipse, new PixelPoint(28, 28))!;
        a.EndShape(new PixelPoint(36, 36));
        Assert.Single(b.Annotations);
        a.Remove(roi);
        Assert.Empty(b.Annotations);
    }

    [AvaloniaFact]
    public async Task Export_png_bytes_for_active_pane()
    {
        using var t = new TempFolder();
        var (vm, a, _) = await TwoPanes(t);
        using var __ = vm;
        var d = a.BeginShape(ViewerTool.Distance, new PixelPoint(10, 10))!;
        a.EndShape(new PixelPoint(40, 10));
        var png = vm.BuildPng()!;
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(128, bmp.Width);
        Assert.Equal("CT_A_1.png", vm.SuggestedPngName());
    }
}
