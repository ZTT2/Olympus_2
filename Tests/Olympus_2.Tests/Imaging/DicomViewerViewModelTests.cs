using System.IO.Compression;
using Avalonia.Headless.XUnit;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

public class DicomViewerViewModelTests
{
    private static TempFolder TwoSeriesAndJunk()
    {
        var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 4, seriesDescription: "Head");
        SyntheticDicom.WriteCtSeries(t.Path, 3, seriesDescription: "Body");
        File.WriteAllText(t.File("readme.txt"), "not dicom");
        return t;
    }

    [AvaloniaFact]
    public async Task Import_adds_series_and_skipped_files()
    {
        using var t = TwoSeriesAndJunk();
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        Assert.Equal(2, vm.Series.Count);
        Assert.Single(vm.Skipped);
        Assert.False(vm.IsImporting);
        Assert.Equal("Imported 2 series (7 images). 1 file skipped.", vm.StatusText);
        Assert.Contains(vm.Series, s => s.Title == "CT · Head" && s.Detail.StartsWith("4 images"));
    }

    [AvaloniaFact]
    public async Task Importing_the_same_series_twice_does_not_duplicate_it()
    {
        using var t = TwoSeriesAndJunk();
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ImportPathsAsync(new[] { t.Path });
        Assert.Equal(2, vm.Series.Count);
    }

    [AvaloniaFact]
    public async Task Thumbnail_is_rendered_after_import()
    {
        using var t = TwoSeriesAndJunk();
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ThumbnailsTask;
        Assert.All(vm.Series, s => Assert.NotNull(s.Thumbnail));
    }

    [AvaloniaFact]
    public async Task Opening_a_series_fills_the_active_pane()
    {
        using var t = TwoSeriesAndJunk();
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        var head = vm.Series.Single(s => s.Title == "CT · Head");
        vm.OpenInPane(head);
        await vm.ActivePane.LoadTask;
        Assert.Same(head.Series, vm.ActivePane.Series);
        Assert.Equal(4, vm.ActivePane.SliceCount);
        Assert.NotNull(vm.ActivePane.Frame);
    }

    [AvaloniaFact]
    public async Task Second_import_cancels_the_first()
    {
        using var t = TwoSeriesAndJunk();
        using var other = new TempFolder();
        SyntheticDicom.WriteCtSeries(other.Path, 2, seriesDescription: "Other");
        using var vm = new DicomViewerViewModel();
        var first = vm.ImportPathsAsync(new[] { t.Path });
        var second = vm.ImportPathsAsync(new[] { other.Path });
        await Task.WhenAll(first, second);
        Assert.False(vm.IsImporting);
        Assert.Contains(vm.Series, s => s.Title == "CT · Other");
        Assert.StartsWith("Imported 1 series", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Dispose_deletes_zip_temp_folder()
    {
        using var t = new TempFolder();
        var src = Path.Combine(t.Path, "src");
        SyntheticDicom.WriteCtSeries(src, 2);
        var zip = t.File("s.zip");
        ZipFile.CreateFromDirectory(src, zip);
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { zip });
        var temp = Assert.Single(vm.TempFolders);
        Assert.True(Directory.Exists(temp));
        vm.Dispose();
        Assert.False(Directory.Exists(temp));
    }
}
