using System;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The shielding design editor's drawing import: Set Scale (two points measured on the canvas and their real
/// distance) and importing a page of a PDF drawing as the floorplan underlay. What it needs from the editor arrives
/// as delegates; it raises <see cref="Changed"/> when the drawing on screen changed, so the editor redraws its preview.
/// </summary>
public sealed partial class DrawingImportViewModel : ViewModelBase
{
    private readonly Func<bool> _isReadOnly;
    private readonly Func<double> _underlayWidth;
    private readonly Action<double> _rescale;
    private readonly Action<Bitmap> _showPage;
    private readonly Action<FloorplanTool> _setTool;
    private readonly Action<string> _showError;

    /// <param name="isReadOnly">The editor is in View mode: nothing is rescaled or imported.</param>
    /// <param name="underlayWidth">The imported drawing's real width in metres (for the Set Scale preview).</param>
    /// <param name="rescale">Rescales the drawing and everything traced over it by a factor.</param>
    /// <param name="showPage">Shows a rendered PDF page as the floorplan underlay.</param>
    /// <param name="setTool">Switches the floorplan tool.</param>
    /// <param name="showError">Shows a message in the editor's validation line.</param>
    public DrawingImportViewModel(Func<bool> isReadOnly, Func<double> underlayWidth, Action<double> rescale,
        Action<Bitmap> showPage, Action<FloorplanTool> setTool, Action<string> showError)
    {
        _isReadOnly = isReadOnly;
        _underlayWidth = underlayWidth;
        _rescale = rescale;
        _showPage = showPage;
        _setTool = setTool;
        _showError = showError;
    }

    /// <summary>The drawing on screen changed (rescaled, or another PDF page shown): the editor redraws its preview.</summary>
    public event EventHandler? Changed;

    // ----- Set Scale
    /// <summary>Distance between the two Set Scale points, in current drawing metres (from the canvas).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsScaleMeasured), nameof(MeasuredScaleDisplay))]
    private double? _measuredScaleLength;

    /// <summary>The real distance between the two points, as typed ("3.5 m", "12' 6\"").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ScalePreviewDisplay))] private string? _scaleRealDistanceText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasScaleMessage))] private string? _scaleMessage;
    public bool HasScaleMessage => !string.IsNullOrEmpty(ScaleMessage);

    public bool IsScaleMeasured => MeasuredScaleLength is > 0;

    public string MeasuredScaleDisplay => MeasuredScaleLength is { } d
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.00} m on the drawing", d)
        : "—";

    /// <summary>What applying the scale would do, e.g. "× 2.37 (drawing 47.4 m wide)".</summary>
    public string? ScalePreviewDisplay => MeasuredScaleLength is > 0 && LengthParser.ParseMetres(ScaleRealDistanceText) is { } real
        ? string.Format(CultureInfo.CurrentCulture, "× {0:0.###}  ·  imported drawing becomes {1:0.##} m wide",
            real / MeasuredScaleLength.Value, _underlayWidth() * real / MeasuredScaleLength.Value)
        : null;

    /// <summary>Rescales the imported drawing and everything traced over it so the two points are the real distance apart.</summary>
    [RelayCommand]
    private void ApplyScale()
    {
        if (_isReadOnly() || MeasuredScaleLength is not > 0 || MeasuredScaleLength is not { } measured) return;
        if (LengthParser.ParseMetres(ScaleRealDistanceText) is not { } real)
        {
            ScaleMessage = "Enter the real distance, e.g. 3.5 m, 350 cm or 12' 6\".";
            return;
        }

        _rescale(real / measured);
        ScaleMessage = null;
        ScaleRealDistanceText = null;
        MeasuredScaleLength = null;
        _setTool(FloorplanTool.Select);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    public void CancelScale()
    {
        ScaleMessage = null;
        ScaleRealDistanceText = null;
        MeasuredScaleLength = null;
        _setTool(FloorplanTool.Select);
    }

    // ----- PDF drawing import
    private byte[]? _pdfDrawing;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPdfPages), nameof(PdfPageDisplay))] private int _pdfPageCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PdfPageDisplay))] private int _pdfPageNumber;

    /// <summary>The imported drawing came from a PDF with more than one page: show the page stepper.</summary>
    public bool HasPdfPages => _pdfDrawing is not null && PdfPageCount > 1;
    public string PdfPageDisplay => $"Page {PdfPageNumber} of {PdfPageCount}";

    /// <summary>Imports a page of a PDF drawing as the floorplan underlay, then starts Set Scale.</summary>
    [RelayCommand]
    private async Task ImportFloorplanPdf(Control? anchor)
    {
        if (_isReadOnly()) return;
        var pdf = await ImageService.PickPdfAsync(anchor, "Select Floorplan PDF");
        if (pdf is null) return;
        await LoadPdfDrawingAsync(pdf);
    }

    /// <summary>Shows page 1 of a PDF drawing; split from the command so it can be tested without a file picker.</summary>
    public async Task<bool> LoadPdfDrawingAsync(byte[] pdf)
    {
        if (_isReadOnly()) return false;
        var count = 0;
        const string openFailure = "That PDF could not be opened. Check it isn't password-protected or damaged.";
        if (await AttemptAsync(async () => count = await Task.Run(() => PdfDrawingImporter.PageCount(pdf)), openFailure) is not null)
        {
            // The fixed sentence, not the exception's own text.
            _showError(openFailure);
            return false;
        }

        if (count < 1)
        {
            _showError("That PDF has no pages.");
            return false;
        }

        _pdfDrawing = pdf;
        PdfPageCount = count;
        if (!await ShowPdfPageAsync(1)) return false;

        // A drawing imported from a PDF is rarely at the right size yet: go straight to Set Scale.
        _setTool(FloorplanTool.SetScale);
        return true;
    }

    [RelayCommand]
    private Task NextPdfPage() => ShowPdfPageAsync(PdfPageNumber + 1);

    [RelayCommand]
    private Task PreviousPdfPage() => ShowPdfPageAsync(PdfPageNumber - 1);

    private async Task<bool> ShowPdfPageAsync(int number)
    {
        if (_pdfDrawing is not { } pdf || number < 1 || number > PdfPageCount || _isReadOnly()) return false;
        var showFailure = $"Page {number} of the PDF could not be shown.";
        if (await AttemptAsync(async () =>
            {
                var page = await Task.Run(() => PdfDrawingImporter.RenderPage(pdf, number - 1));
                _showPage(DocumentViewerViewModel.ToBitmap(page));
            }, showFailure) is not null)
        {
            // The fixed sentence, not the exception's own text.
            _showError(showFailure);
            return false;
        }

        PdfPageNumber = number;
        OnPropertyChanged(nameof(HasPdfPages));
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>The underlay is no longer a PDF page (another image was imported, or it was removed).</summary>
    public void ForgetPdfDrawing()
    {
        _pdfDrawing = null;
        PdfPageCount = 0;
        PdfPageNumber = 0;
        OnPropertyChanged(nameof(HasPdfPages));
    }
}
