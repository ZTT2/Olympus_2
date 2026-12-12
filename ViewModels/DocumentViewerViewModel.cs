using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Shows a resource's file in a dialog: PDF (one page at a time), Word (.docx), images and plain text.
/// Anything else offers to open the file in its default application.
/// </summary>
public partial class DocumentViewerViewModel : ViewModelBase, IDisposable
{
    /// <summary>Text files bigger than this are cut off in the viewer.</summary>
    public const int MaxTextBytes = 2 * 1024 * 1024;

    public const double MinZoom = 25;
    public const double MaxZoom = 300;

    private readonly DialogManager _dialog;
    private PdfRenderer? _pdf;
    private int _renderVersion;
    private bool _disposed;
    private readonly bool _ownsTemporaryFile;

    public DocumentViewerViewModel(DialogManager dialog, string title, string filePath, bool ownsTemporaryFile = false)
    {
        _dialog = dialog;
        Title = title;
        FilePath = filePath;
        Kind = DocumentTypes.KindOf(filePath);
        _ownsTemporaryFile = ownsTemporaryFile;
    }

    public string Title { get; }
    public string FilePath { get; }

    /// <summary>The PDF page to open at (a document page reference, a bookmark, a find hit); set before <see cref="LoadAsync"/>.</summary>
    public int? StartPage { get; init; }
    public string FileName => Path.GetFileName(FilePath);
    public DocumentKind Kind { get; }
    public string KindText => DocumentTypes.Describe(Kind);

    /// <summary>The line under the title: what kind of document it is and its file name.</summary>
    public string Subtitle => $"{KindText} · {FileName}";

    public bool IsPdf => Kind == DocumentKind.Pdf;
    public bool IsWord => Kind == DocumentKind.Word;
    public bool IsImage => Kind == DocumentKind.Image;
    public bool IsText => Kind == DocumentKind.Text;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContent))]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage), nameof(ShowContent))]
    private string? _message;

    /// <summary>Set when the file could not be opened in another application: the message offers Show in folder.</summary>
    [ObservableProperty]
    private bool _canShowInFolder;

    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);
    public bool ShowContent => !IsLoading && !HasMessage;

    // ------------------------------------------------------------------ content

    /// <summary>The PDF page or image being shown.</summary>
    [ObservableProperty] private Bitmap? _picture;

    [ObservableProperty] private DocxDocument? _wordDocument;
    [ObservableProperty] private string? _text;
    [ObservableProperty] private bool _textTruncated;

    // ------------------------------------------------------------------ pages (PDF)

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText), nameof(CanGoBack), nameof(CanGoForward))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    private int _pageNumber = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText), nameof(CanGoBack), nameof(CanGoForward), nameof(HasPages))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    private int _pageCount;

    public bool HasPages => IsPdf && PageCount > 0;
    public string PageText => PageCount == 0 ? string.Empty : $"Page {PageNumber} of {PageCount}";
    public bool CanGoBack => PageNumber > 1;
    public bool CanGoForward => PageNumber < PageCount;

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private Task PreviousPage() => GoToPage(PageNumber - 1);

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private Task NextPage() => GoToPage(PageNumber + 1);

    public async Task GoToPage(int number)
    {
        if (_pdf is null || number < 1 || number > PageCount) return;
        PageNumber = number;
        PageEntry = number.ToString(System.Globalization.CultureInfo.CurrentCulture);
        await RenderPdfPage();
    }

    /// <summary>
    /// The page to move by for a mouse wheel movement at this scroll position: +1 past the bottom of a page,
    /// -1 above the top of one, 0 to scroll normally (also at the first and last page).
    /// </summary>
    public int PageStepForWheel(double wheelDelta, double offset, double extent, double viewport)
    {
        const double edge = 1;
        if (wheelDelta < 0 && CanGoForward && offset >= extent - viewport - edge) return 1;
        if (wheelDelta > 0 && CanGoBack && offset <= edge) return -1;
        return 0;
    }

    // ------------------------------------------------------------------ zoom

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomText), nameof(ZoomTransform))]
    private double _zoom = 100;

    public string ZoomText => $"{Zoom:0} %";
    public ITransform ZoomTransform => new ScaleTransform(Zoom / 100, Zoom / 100);

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(MaxZoom, Zoom + 25);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(MinZoom, Zoom - 25);

    [RelayCommand]
    private void ResetZoom() => Zoom = 100;

    // ------------------------------------------------------------------ loading

    /// <summary>The load started by the last <see cref="LoadAsync"/> (completed when none has started).</summary>
    public Task LoadTask { get; private set; } = Task.CompletedTask;

    /// <summary>Loads the file (reading and rendering happen off the UI thread).</summary>
    public Task LoadAsync() => LoadTask = LoadCoreAsync();

    private async Task LoadCoreAsync()
    {
        if (_disposed) return;
        if (!File.Exists(FilePath))
        {
            Message = "The file could not be found. It may have been moved or deleted.";
            return;
        }

        if (Kind == DocumentKind.Unsupported)
        {
            Message = DocumentTypes.UnsupportedReason(FilePath) + " Use \"Open in Default App\" to open it in the application your computer uses for it.";
            return;
        }

        IsLoading = true;
        try
        {
            switch (Kind)
            {
                case DocumentKind.Pdf:
                    var path = FilePath;
                    _pdf = await Task.Run(() =>
                    {
                        var renderer = new PdfRenderer(path);
                        if (!_disposed) return renderer;
                        renderer.Dispose();   // closed while opening: release the file here, the UI thread may be busy
                        return null;
                    });
                    if (_pdf is null) return;
                    if (_disposed) { _pdf.Dispose(); _pdf = null; return; }
                    PageCount = _pdf.PageCount;
                    if (PageCount == 0) Message = "The PDF has no pages.";
                    else
                    {
                        if (StartPage is { } start && start > 1 && start <= PageCount)
                        {
                            PageNumber = start;   // a document page reference opens at its page (block #23)
                            PageEntry = start.ToString(System.Globalization.CultureInfo.CurrentCulture);
                        }
                        await RenderPdfPage();
                    }
                    break;
                case DocumentKind.Word:
                    var document = await Task.Run(() => DocxReader.Read(FilePath));
                    WordDocument = document;
                    if (document.Blocks.Count == 0) Message = "The Word document is empty.";
                    break;
                case DocumentKind.Image:
                    Picture = await Task.Run(() =>
                    {
                        using var stream = File.OpenRead(FilePath);
                        return new Bitmap(stream);
                    });
                    break;
                case DocumentKind.Text:
                    (Text, TextTruncated) = await Task.Run(() => ReadText(FilePath));
                    break;
            }
        }
        catch (Exception e)
        {
            LogService.Error($"Could not show {FilePath}", e);
            Message = $"The {KindText.ToLowerInvariant()} could not be shown: {e.Message}";
        }
        finally
        {
            IsLoading = false;
            if (_disposed) DeleteTemporaryFile();
        }
    }

    private async Task RenderPdfPage()
    {
        if (_pdf is not { } pdf) return;
        var version = ++_renderVersion;
        var index = PageNumber - 1;
        try
        {
            // A neighbour rendered in the background shows at once (RES-07); otherwise render it now.
            var bitmap = TakePrefetched(index) ?? await Task.Run(() => ToBitmap(pdf.RenderPage(index)));
            if (version != _renderVersion || _disposed)
            {
                bitmap.Dispose();     // a newer page was asked for meanwhile
                return;
            }

            var old = Picture;
            var oldIndex = _shownIndex;
            Picture = bitmap;
            _shownIndex = index;
            KeepOrDispose(old, oldIndex);
            _ = PrefetchNeighboursAsync(pdf, version, index);
        }
        catch (Exception e)
        {
            LogService.Error($"Could not render page {PageNumber} of {FilePath}", e);
            Message = $"Page {PageNumber} could not be shown: {e.Message}";
        }
    }

    internal static Bitmap ToBitmap(RenderedPage page)
    {
        var handle = GCHandle.Alloc(page.Bgra, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, handle.AddrOfPinnedObject(),
                new PixelSize(page.Width, page.Height), new Vector(96, 96), page.Width * 4);
        }
        finally
        {
            handle.Free();
        }
    }

    internal static (string Text, bool Truncated) ReadText(string path)
    {
        using var stream = File.OpenRead(path);
        var truncated = stream.Length > MaxTextBytes;
        var buffer = new byte[Math.Min(stream.Length, MaxTextBytes)];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = stream.Read(buffer, read, buffer.Length - read);
            if (n == 0) break;
            read += n;
        }

        using var reader = new StreamReader(new MemoryStream(buffer, 0, read), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return (reader.ReadToEnd(), truncated);
    }

    // ------------------------------------------------------------------ commands

    [RelayCommand]
    private async Task OpenExternally(Control? anchor)
    {
        var result = await LauncherService.OpenFileAsync(anchor, FilePath);
        if (result == OpenFileResult.Opened) return;
        CanShowInFolder = true;
        Message ??= result == OpenFileResult.NotAllowed
            ? "Olympus does not open this type of file. Use Show in folder to find it."
            : "The file could not be opened in its default application.";
    }

    [RelayCommand]
    private async Task ShowInFolder(Control? anchor) => await LauncherService.ShowInFolderAsync(anchor, FilePath);

    [RelayCommand]
    private void Close() => _dialog.Close(this);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _renderVersion++;
        _pdf?.Dispose();
        _pdf = null;
        DisposePrefetched();
        DisposeThumbnails();
        Picture?.Dispose();
        Picture = null;
        if (!IsLoading) DeleteTemporaryFile();
        GC.SuppressFinalize(this);
    }

    private void DeleteTemporaryFile()
    {
        if (!_ownsTemporaryFile) return;
        try { File.Delete(FilePath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error($"Could not remove temporary report {FilePath}", e);
        }

        TempReportFile.RemoveFolderOf(FilePath);
    }
}
