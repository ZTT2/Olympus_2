using System.IO.Compression;
using Avalonia.Headless.XUnit;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;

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

        // Importing the same folder again does not duplicate its series.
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
        await vm.TempCleanupTask;      // a preload or thumbnail read may still hold a file open at Dispose
        Assert.False(Directory.Exists(temp));
    }

    [AvaloniaFact]
    public async Task A_temp_folder_still_in_use_at_Dispose_is_deleted_once_it_is_free()
    {
        using var t = new TempFolder();
        var src = Path.Combine(t.Path, "src");
        SyntheticDicom.WriteCtSeries(src, 2);
        var zip = t.File("s.zip");
        ZipFile.CreateFromDirectory(src, zip);
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { zip });
        await Task.WhenAll(vm.PreloadTask, vm.ThumbnailsTask, vm.ActivePane.LoadTask);
        var temp = Assert.Single(vm.TempFolders);
        var held = File.Open(Directory.GetFiles(temp, "*", SearchOption.AllDirectories)[0], FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            vm.Dispose();
            if (OperatingSystem.IsWindows()) Assert.True(Directory.Exists(temp));   // an open file blocks the delete on Windows only
        }
        finally
        {
            held.Dispose();
        }

        await vm.TempCleanupTask;
        Assert.False(Directory.Exists(temp));
    }

    [AvaloniaFact]
    public async Task Viewer_page_renders_with_two_panes_and_measurements()
    {
        using var t = TwoSeriesAndJunk();
        using var vm = new DicomViewerViewModel();
        var window = new Window { Width = 1600, Height = 900, Content = new DicomViewerView { DataContext = vm } };
        window.Show();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        vm.Layout = 2;
        vm.OpenInPane(vm.Series[1], vm.Panes[1]);
        await vm.Panes[1].LoadTask;
        vm.ActivePane.BeginShape(ViewerTool.Ellipse, new Olympus_2.Models.Imaging.PixelPoint(28, 28));
        vm.ActivePane.EndShape(new Olympus_2.Models.Imaging.PixelPoint(36, 36));
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(window.CaptureRenderedFrame());
        Assert.Equal(2, vm.Panes.Count);
        var ellipse = Assert.Single(vm.ActivePane.Annotations);
        Assert.StartsWith("Mean", ellipse.ValueText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Cancelling_an_import_replaces_the_reading_status()
    {
        using var t = TwoSeriesAndJunk();
        using var vm = new DicomViewerViewModel();

        var import = vm.ImportPathsAsync(new[] { t.Path });
        Assert.Equal("Reading files…", vm.StatusText);
        vm.CancelImportCommand.Execute(null);
        await import;

        Assert.False(vm.IsImporting);
        Assert.Equal("Import cancelled.", vm.StatusText);
        Assert.Empty(vm.Series);
    }
}
