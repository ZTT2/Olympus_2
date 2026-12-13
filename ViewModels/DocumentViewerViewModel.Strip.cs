using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One page of the viewer's page strip: its number and a small picture, made only when the strip shows it.</summary>
public sealed partial class PageThumbnail : ObservableObject
{
    /// <summary>Creates the strip entry of a page (1-based).</summary>
    public PageThumbnail(int number) => Number = number;

    /// <summary>The page number, 1-based.</summary>
    public int Number { get; }

    /// <summary>The number under the picture.</summary>
    public string Label => Number.ToString(CultureInfo.CurrentCulture);

    /// <summary>The low-resolution picture of the page; null until it has been rendered.</summary>
    [ObservableProperty] private Bitmap? _picture;

    /// <summary>True once a render was asked for, so scrolling past again does not render twice.</summary>
    internal bool Requested { get; set; }
}

/// <summary>
/// The viewer's page strip (RES-07): a column of small page pictures at the left of a PDF with more than one page. The entries exist
/// for every page, but a picture is rendered (on the thread pool, by a second low-resolution reader) only when the strip shows its
/// entry; the view asks through <see cref="RequestThumbnail"/>. Choosing an entry goes to that page.
/// </summary>
public partial class DocumentViewerViewModel
{
    /// <summary>A strip picture fits inside this many pixels across and down.</summary>
    public const int ThumbnailShortSide = 120;

    /// <summary>See <see cref="ThumbnailShortSide"/>.</summary>
    public const int ThumbnailLongSide = 156;

    private readonly object _thumbnailGate = new();
    private PdfRenderer? _thumbnails;

    /// <summary>One entry per page of a PDF, in order; empty for other kinds of document.</summary>
    public ObservableCollection<PageThumbnail> Thumbnails { get; } = new();

    /// <summary>True when the strip shows: a PDF with more than one page.</summary>
    public bool ShowsPageStrip => HasPages && PageCount > 1;

    /// <summary>The strip's selected entry (0-based) follows the shown page; choosing another entry goes to its page.</summary>
    public int StripIndex
    {
        get => PageNumber - 1;
        set
        {
            if (value >= 0 && value < PageCount && value + 1 != PageNumber) _ = GoToPage(value + 1);
        }
    }

    partial void OnPageNumberChanged(int value)
    {
        OnPropertyChanged(nameof(StripIndex));
        RebuildNoteRows();
    }

    /// <summary>Makes the strip's entries for a new page count (no pictures yet).</summary>
    private void FillThumbnails(int count)
    {
        DisposeThumbnails();
        if (!IsPdf) return;
        for (var number = 1; number <= count; number++) Thumbnails.Add(new PageThumbnail(number));
        OnPropertyChanged(nameof(ShowsPageStrip));
        OnPropertyChanged(nameof(StripIndex));
    }

    /// <summary>The strip shows entry <paramref name="index"/> (0-based): render its picture once, in the background.</summary>
    public void RequestThumbnail(int index)
    {
        if (_disposed || index < 0 || index >= Thumbnails.Count) return;
        var thumbnail = Thumbnails[index];
        if (thumbnail.Requested) return;
        thumbnail.Requested = true;
        _ = RenderThumbnailAsync(thumbnail);
    }

    /// <summary>The render started by the last <see cref="RequestThumbnail"/>, for tests.</summary>
    internal Task LastThumbnailTask { get; private set; } = Task.CompletedTask;

    private Task RenderThumbnailAsync(PageThumbnail thumbnail) => LastThumbnailTask = AttemptAsync(async () =>
    {
        var path = FilePath;
        var bitmap = await Task.Run(() =>
        {
            if (_disposed) return null;
            PdfRenderer reader;
            lock (_thumbnailGate) reader = _thumbnails ??= new PdfRenderer(path, ThumbnailShortSide, ThumbnailLongSide);
            return ToBitmap(reader.RenderPage(thumbnail.Number - 1));
        });
        if (bitmap is null) return;
        if (_disposed || !Thumbnails.Contains(thumbnail))
        {
            bitmap.Dispose();
            return;
        }
        thumbnail.Picture = bitmap;
    }, $"The picture of page {thumbnail.Number} could not be made.");

    private void DisposeThumbnails()
    {
        foreach (var thumbnail in Thumbnails) thumbnail.Picture?.Dispose();
        Thumbnails.Clear();
        lock (_thumbnailGate)
        {
            _thumbnails?.Dispose();
            _thumbnails = null;
        }
    }
}
