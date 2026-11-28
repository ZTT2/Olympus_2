using Avalonia.Headless.XUnit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Closing the document viewer while its PDF is still being opened must not keep the file locked.</summary>
public class DocumentViewerDisposeTests
{
    [AvaloniaFact]
    public async Task Disposing_while_a_pdf_is_loading_releases_the_file()
    {
        var path = Path.Combine(TestEnvironment.Root, $"viewer {Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, "%PDF-1.4 sample");
        try
        {
            var viewer = new DocumentViewerViewModel(new DialogManager(), "Survey", path);

            _ = viewer.LoadAsync();
            viewer.Dispose();
            await viewer.LoadTask.WaitAsync(TimeSpan.FromSeconds(10));

            File.Delete(path);
            Assert.False(File.Exists(path));
            Assert.False(viewer.IsLoading);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [AvaloniaFact]
    public void A_viewer_that_owns_a_temp_report_also_removes_its_folder_and_leaves_other_folders_alone()
    {
        var path = Olympus_2.Services.TempReportFile.PathFor("Report.pdf");
        File.WriteAllText(path, "%PDF-1.4 sample");
        var folder = Path.GetDirectoryName(path)!;
        new DocumentViewerViewModel(new DialogManager(), "Report", path, ownsTemporaryFile: true).Dispose();
        Assert.False(Directory.Exists(folder));

        var other = Path.Combine(TestEnvironment.Root, $"viewer {Guid.NewGuid():N}");
        Directory.CreateDirectory(other);
        var file = Path.Combine(other, "Report.pdf");
        File.WriteAllText(file, "%PDF-1.4 sample");
        new DocumentViewerViewModel(new DialogManager(), "Report", file, ownsTemporaryFile: true).Dispose();
        Assert.False(File.Exists(file));
        Assert.True(Directory.Exists(other));
        Directory.Delete(other);
    }

    [AvaloniaFact]
    public async Task A_viewer_that_owns_its_temporary_file_deletes_it_when_disposed_during_the_load()
    {
        var path = Path.Combine(TestEnvironment.Root, $"viewer {Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, "%PDF-1.4 sample");
        try
        {
            var viewer = new DocumentViewerViewModel(new DialogManager(), "Report", path, ownsTemporaryFile: true);

            _ = viewer.LoadAsync();
            viewer.Dispose();
            await viewer.LoadTask.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.False(File.Exists(path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
