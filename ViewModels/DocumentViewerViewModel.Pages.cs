using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The viewer's page tools (RES-07): the page number you can type into (Enter jumps), and the pages either side of the shown one
/// rendered in the background, so Next and Previous show at once. At most the two neighbours are kept; the rest are let go.
/// </summary>
public partial class DocumentViewerViewModel
{
    private readonly Dictionary<int, Bitmap> _prefetched = new();

    /// <summary>The zero-based index of the page in <see cref="Picture"/> (-1 before the first).</summary>
    private int _shownIndex = -1;

    /// <summary>The page box in the toolbar (two-way): what is typed; Enter or leaving the box jumps there.</summary>
    [ObservableProperty] private string _pageEntry = "1";

    /// <summary>"Pages 2 and 4 ready": the neighbours already rendered; empty while none is.</summary>
    [ObservableProperty] private string _readyText = string.Empty;

    /// <summary>The width of a PDF or Word page at 100 % (DocumentPageWidth in Styles/Theme.axaml).</summary>
    public const double PageWidthAtFullSize = 880;

    /// <summary>The room left and right of the page in the page area (ScreenPadding on both sides).</summary>
    public const double PageSideMargins = 64;

    /// <summary>The width of the area the page is shown in; the view that shows the document sets it (0 until it is laid out).</summary>
    public double ViewportWidth { get; set; }

    /// <summary>The zoom at which a page fills an area this wide (whole percent, inside the zoom range).</summary>
    public static double FitWidthZoom(double viewportWidth) =>
        System.Math.Clamp(System.Math.Floor((viewportWidth - PageSideMargins) / PageWidthAtFullSize * 100), MinZoom, MaxZoom);

    /// <summary>Fit Width (RES-07, RPT-06): zooms so the page fills the width of the page area. Does nothing before the area is laid out.</summary>
    [RelayCommand]
    private void FitWidth()
    {
        if (ViewportWidth > PageSideMargins) Zoom = FitWidthZoom(ViewportWidth);
    }

    /// <summary>"of 48" after the page box.</summary>
    public string PageCountText => $"of {PageCount}";

    partial void OnPageCountChanged(int value)
    {
        OnPropertyChanged(nameof(PageCountText));
        FillThumbnails(value);
        RebuildNoteRows();
    }

    /// <summary>Jumps to the page typed in the box; a number out of range or no number puts the shown page back.</summary>
    [RelayCommand]
    private async Task GoToEnteredPage()
    {
        if (int.TryParse(PageEntry?.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var number) &&
            number >= 1 && number <= PageCount && number != PageNumber)
            await GoToPage(number);
        else
            PageEntry = PageNumber.ToString(CultureInfo.CurrentCulture);
    }

    private Bitmap? TakePrefetched(int index)
    {
        if (!_prefetched.Remove(index, out var bitmap)) return null;
        UpdateReadyText();
        return bitmap;
    }

    /// <summary>The page that was shown stays ready when it is next to the new one; otherwise it is let go.</summary>
    private void KeepOrDispose(Bitmap? old, int oldIndex)
    {
        foreach (var far in _prefetched.Keys.Where(i => i < _shownIndex - 1 || i > _shownIndex + 1).ToList())
        {
            _prefetched[far].Dispose();
            _prefetched.Remove(far);
        }
        if (old is not null)
        {
            if (oldIndex >= 0 && oldIndex != _shownIndex && System.Math.Abs(oldIndex - _shownIndex) == 1 && !_prefetched.ContainsKey(oldIndex))
                _prefetched[oldIndex] = old;
            else
                old.Dispose();
        }
        UpdateReadyText();
    }

    /// <summary>Renders the next page, then the previous one, in the background, unless another page was asked for meanwhile.</summary>
    private async Task PrefetchNeighboursAsync(PdfRenderer pdf, int version, int index)
    {
        foreach (var neighbour in new[] { index + 1, index - 1 })
        {
            if (neighbour < 0 || neighbour >= PageCount || _prefetched.ContainsKey(neighbour)) continue;
            Bitmap bitmap;
            try
            {
                bitmap = await Task.Run(() => ToBitmap(pdf.RenderPage(neighbour)));
            }
            catch (System.Exception e) when (e is System.IO.IOException or System.InvalidOperationException or System.ObjectDisposedException)
            {
                LogService.Error($"Could not render page {neighbour + 1} ahead", e);
                return;   // the page shows the usual message when it is asked for
            }
            if (version != _renderVersion || _disposed || _prefetched.ContainsKey(neighbour))
            {
                bitmap.Dispose();
                return;
            }
            _prefetched[neighbour] = bitmap;
            UpdateReadyText();
        }
    }

    private void UpdateReadyText()
    {
        var pages = _prefetched.Keys.Order().Select(i => (i + 1).ToString(CultureInfo.CurrentCulture)).ToList();
        ReadyText = pages.Count switch
        {
            0 => string.Empty,
            1 => $"Page {pages[0]} ready",
            _ => $"Pages {string.Join(", ", pages.Take(pages.Count - 1))} and {pages[^1]} ready"
        };
    }

    private void DisposePrefetched()
    {
        foreach (var bitmap in _prefetched.Values) bitmap.Dispose();
        _prefetched.Clear();
    }

    /// <summary>The pages kept ready, for tests.</summary>
    internal IReadOnlyCollection<int> PrefetchedPages => _prefetched.Keys.Select(i => i + 1).Order().ToList();
}
