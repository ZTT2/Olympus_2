using Avalonia.Headless.XUnit;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The document viewer's page strip and shared toolbar (RES-07): one strip entry per PDF page, a picture made only when asked for,
/// choosing an entry goes to its page, and Fit Width fills the page area.
/// </summary>
public sealed class ViewerPageStripTests : IDisposable
{
    private readonly List<string> _files = new();

    public void Dispose()
    {
        foreach (var file in _files.Where(File.Exists)) File.Delete(file);
    }

    private string PdfFile(int pages)
    {
        var path = Path.Combine(Path.GetTempPath(), "olympus-strip-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, DocumentViewerTests.Pdf(pages));
        _files.Add(path);
        return path;
    }

    [AvaloniaFact]
    public async Task A_pdf_of_several_pages_gets_a_strip_whose_pictures_are_made_when_asked_for()
    {
        using var viewer = new DocumentViewerViewModel(new DialogManager(), "Three pages", PdfFile(3));
        await viewer.LoadAsync();

        Assert.True(viewer.ShowsPageStrip);
        Assert.Equal(new[] { 1, 2, 3 }, viewer.Thumbnails.Select(t => t.Number));
        Assert.All(viewer.Thumbnails, t => Assert.Null(t.Picture));

        viewer.RequestThumbnail(2);
        await viewer.LastThumbnailTask;

        Assert.NotNull(viewer.Thumbnails[2].Picture);
        Assert.Null(viewer.Thumbnails[0].Picture);
        Assert.True(viewer.Thumbnails[2].Picture!.PixelSize.Height <= DocumentViewerViewModel.ThumbnailLongSide);
    }

    [AvaloniaFact]
    public async Task Choosing_a_strip_entry_goes_to_its_page_and_the_strip_follows_the_page()
    {
        using var viewer = new DocumentViewerViewModel(new DialogManager(), "Three pages", PdfFile(3));
        await viewer.LoadAsync();
        Assert.Equal(0, viewer.StripIndex);

        viewer.StripIndex = 2;
        await viewer.LoadTask;
        for (var i = 0; i < 50 && viewer.PageNumber != 3; i++) await Task.Delay(20);
        Assert.Equal(3, viewer.PageNumber);

        await viewer.GoToPage(1);
        Assert.Equal(0, viewer.StripIndex);
    }

    [AvaloniaFact]
    public async Task A_one_page_pdf_has_no_strip()
    {
        using var viewer = new DocumentViewerViewModel(new DialogManager(), "One page", PdfFile(1));
        await viewer.LoadAsync();

        Assert.False(viewer.ShowsPageStrip);
        Assert.Single(viewer.Thumbnails);
    }

    [AvaloniaFact]
    public async Task Fit_Width_fills_the_page_area_the_view_reports()
    {
        using var viewer = new DocumentViewerViewModel(new DialogManager(), "Two pages", PdfFile(2));
        await viewer.LoadAsync();

        viewer.FitWidthCommand.Execute(null);
        Assert.Equal(100, viewer.Zoom);   // not laid out yet: nothing to fill

        viewer.ViewportWidth = 1384;
        viewer.FitWidthCommand.Execute(null);
        Assert.Equal(150, viewer.Zoom);
    }
}
