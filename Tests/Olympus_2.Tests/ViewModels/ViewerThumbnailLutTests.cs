using System.Runtime.InteropServices;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>A series' thumbnail is drawn with the LUT of the pane showing it, and Grey when no pane shows it.</summary>
public class ViewerThumbnailLutTests
{
    public ViewerThumbnailLutTests() => TestEnvironment.UseInvariantNumbers();

    /// <summary>A viewer with two imported CT series, "A" and "B", and the thumbnails drawn.</summary>
    private static async Task<DicomViewerViewModel> ImportTwoSeries(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 3, seriesDescription: "A");
        SyntheticDicom.WriteCtSeries(t.Path, 3, seriesDescription: "B");
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ThumbnailsTask;
        return vm;
    }

    private static ImportedSeriesItem Item(DicomViewerViewModel vm, string description) =>
        vm.Series.Single(i => i.Series.Description == description);

    private static ColourLut Lut(DicomViewerViewModel vm, string name) => vm.LutOptions.Single(l => l.Name == name);

    /// <summary>The thumbnail's pixel bytes.</summary>
    private static byte[] Pixels(ImportedSeriesItem item)
    {
        var bitmap = (WriteableBitmap)item.Thumbnail!;
        using var fb = bitmap.Lock();
        var bytes = new byte[fb.RowBytes * bitmap.PixelSize.Height];
        Marshal.Copy(fb.Address, bytes, 0, bytes.Length);
        return bytes;
    }

    [AvaloniaFact]
    public async Task Thumbnail_is_drawn_with_the_lut_of_the_pane_showing_its_series()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ImportTwoSeries(t);
        var a = Item(vm, "A");
        vm.OpenInPane(a, vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        var grey = Pixels(a);

        vm.Panes[0].Lut = Lut(vm, "Rainbow");

        Assert.NotEqual(grey, Pixels(a));
    }

    [AvaloniaFact]
    public async Task Thumbnail_uses_the_lut_of_a_second_pane_showing_its_series()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ImportTwoSeries(t);
        vm.Layout = 2;
        var a = Item(vm, "A");
        vm.OpenInPane(Item(vm, "B"), vm.Panes[0]);
        vm.OpenInPane(a, vm.Panes[1]);
        await vm.Panes[1].LoadTask;
        var grey = Pixels(a);

        vm.Panes[1].Lut = Lut(vm, "Rainbow");

        Assert.NotEqual(grey, Pixels(a));
    }

    [AvaloniaFact]
    public async Task Thumbnail_returns_to_grey_when_no_pane_shows_its_series()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ImportTwoSeries(t);
        var a = Item(vm, "A");
        vm.OpenInPane(a, vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        var grey = Pixels(a);
        vm.Panes[0].Lut = Lut(vm, "Rainbow");
        Assert.NotEqual(grey, Pixels(a));

        vm.OpenInPane(Item(vm, "B"), vm.Panes[0]);
        await vm.Panes[0].LoadTask;

        Assert.Equal(grey, Pixels(a));
    }
}
