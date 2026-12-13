using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>
/// One sample case of the Sample cases tab (RPT.09): the client copy of the draft rendered with one sample scenario, its page count
/// and a picture of the page the tab shows.
/// </summary>
public sealed partial class SampleCaseViewModel : ObservableObject, IDisposable
{
    /// <summary>Creates the case of a scenario.</summary>
    public SampleCaseViewModel(SampleScenario scenario, string name)
    {
        Scenario = scenario;
        Name = name;
    }

    /// <summary>The sample scenario this case renders.</summary>
    public SampleScenario Scenario { get; }

    /// <summary>The scenario's name: "Typical", "All pass", "Nothing recorded", "Long text".</summary>
    public string Name { get; }

    /// <summary>The PDF of the last render; null before the first one or when it failed.</summary>
    internal byte[]? Pdf { get; set; }

    /// <summary>The shown page as a picture; null when the case has no such page, is busy or failed.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasPicture))] private Bitmap? _picture;

    /// <summary>The number of pages of the rendered report; 0 before the first render.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageCountText))] private int _pageCount;

    /// <summary>True when the page count differs from the Typical case (a long text or an empty report changes the length).</summary>
    [ObservableProperty] private bool _differsFromTypical;

    /// <summary>True while the case renders.</summary>
    [ObservableProperty] private bool _isBusy;

    /// <summary>Why the case could not be rendered, or "No page n" when it is shorter; empty otherwise.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMessage))] private string _message = string.Empty;

    /// <summary>True when <see cref="Picture"/> is set.</summary>
    public bool HasPicture => Picture is not null;

    /// <summary>True when <see cref="Message"/> has text.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>"4 pages", "1 page", or empty before the first render.</summary>
    public string PageCountText => PageCount == 0 ? string.Empty : PageCount.Plural("page");

    /// <summary>Replaces the picture and disposes the old one.</summary>
    internal void Show(Bitmap? picture)
    {
        var old = Picture;
        Picture = picture;
        if (!ReferenceEquals(old, picture)) old?.Dispose();
    }

    /// <inheritdoc />
    public void Dispose() => Show(null);
}

public sealed partial class ReportDesignerViewModel
{
    /// <summary>The resolution of the sample case pictures, in dots per inch (a Letter page is 612 px wide).</summary>
    internal const double SampleCaseDpi = 72;

    private int _sampleCasesRun;

    /// <summary>
    /// The Sample cases tab (RPT.09): the draft rendered with every sample scenario of <see cref="SampleModality"/>, side by side, so a
    /// layout that breaks with long text or no readings shows without switching the Sample select.
    /// </summary>
    public IReadOnlyList<SampleCaseViewModel> SampleCases { get; } =
        Scenarios.Select(s => new SampleCaseViewModel(s.Scenario, s.Name)).ToList();

    /// <summary>The page every case shows (1-based); Previous Page and Next Page step it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ComparePageText))]
    [NotifyCanExecuteChangedFor(nameof(PreviousComparePageCommand), nameof(NextComparePageCommand))]
    private int _comparePage = 1;

    /// <summary>True when the draft or the modality changed since the cases were rendered (the tab's Out of date pill).</summary>
    [ObservableProperty] private bool _sampleCasesOutOfDate;

    /// <summary>True while the cases render.</summary>
    [ObservableProperty] private bool _isRenderingSampleCases;

    /// <summary>True once the cases were rendered at least once.</summary>
    [ObservableProperty] private bool _hasSampleCases;

    /// <summary>"Page 2 of 5" over the longest case.</summary>
    public string ComparePageText => $"Page {ComparePage} of {Math.Max(1, MaxCasePages)}";

    private int MaxCasePages => SampleCases.Max(c => c.PageCount);

    /// <summary>Refresh: renders the client copy of the draft with each sample scenario, then shows <see cref="ComparePage"/> of each.</summary>
    [RelayCommand]
    private async Task RefreshSampleCasesAsync()
    {
        if (_disposed) return;
        var run = ++_sampleCasesRun;
        var layout = Draft.Layout;
        var modality = SampleModality;
        IsRenderingSampleCases = true;
        SampleCasesOutOfDate = false;
        foreach (var item in SampleCases)
        {
            item.IsBusy = true;
            item.Message = string.Empty;
        }

        foreach (var item in SampleCases)
        {
            if (run != _sampleCasesRun || _disposed) return;
            byte[]? pdf = null;
            var pages = 0;
            var problem = await AttemptAsync(async () =>
            {
                // ForLayout typesets formula pictures, which needs the UI thread; the render runs on the pool.
                var context = SampleReportContext.ForLayout(BaseSample(modality, item.Scenario), layout);
                (pdf, pages) = await Task.Run(() =>
                {
                    var bytes = ReportRenderer.Render(layout, context, new RenderOptions(ClientCopy: true));
                    return (bytes, PdfDrawingImporter.PageCount(bytes));
                });
            }, $"The {item.Name} sample case could not be rendered.");
            if (run != _sampleCasesRun || _disposed) return;
            item.Pdf = pdf;
            item.PageCount = pages;
            if (problem is not null) item.Message = problem;
        }

        if (run != _sampleCasesRun || _disposed) return;
        var typical = SampleCases.First(c => c.Scenario == SampleScenario.Typical).PageCount;
        foreach (var item in SampleCases) item.DiffersFromTypical = typical > 0 && item.PageCount > 0 && item.PageCount != typical;
        HasSampleCases = true;
        ComparePage = Math.Clamp(ComparePage, 1, Math.Max(1, MaxCasePages));
        OnPropertyChanged(nameof(ComparePageText));
        PreviousComparePageCommand.NotifyCanExecuteChanged();
        NextComparePageCommand.NotifyCanExecuteChanged();
        await DrawComparePageAsync(run);
        if (run == _sampleCasesRun && !_disposed) IsRenderingSampleCases = false;
    }

    /// <summary>Previous Page: every case one page back.</summary>
    [RelayCommand(CanExecute = nameof(CanGoToPreviousComparePage))]
    private Task PreviousComparePageAsync()
    {
        ComparePage--;
        return DrawComparePageAsync(_sampleCasesRun);
    }

    private bool CanGoToPreviousComparePage() => ComparePage > 1;

    /// <summary>Next Page: every case one page on, up to the longest case.</summary>
    [RelayCommand(CanExecute = nameof(CanGoToNextComparePage))]
    private Task NextComparePageAsync()
    {
        ComparePage++;
        return DrawComparePageAsync(_sampleCasesRun);
    }

    private bool CanGoToNextComparePage() => ComparePage < MaxCasePages;

    private async Task DrawComparePageAsync(int run)
    {
        var index = ComparePage - 1;
        foreach (var item in SampleCases)
        {
            if (run != _sampleCasesRun || _disposed) return;
            if (item.Pdf is not { } pdf)
            {
                item.Show(null);
                item.IsBusy = false;
                continue;
            }

            if (index >= item.PageCount)
            {
                item.Show(null);
                item.Message = $"No page {ComparePage}: this case has {item.PageCountText}.";
                item.IsBusy = false;
                continue;
            }

            item.IsBusy = true;
            RenderedPage? page = null;
            var problem = await AttemptAsync(async () => page = await Task.Run(() => PdfDrawingImporter.RenderPage(pdf, index, SampleCaseDpi)),
                $"Page {ComparePage} could not be drawn.");
            if (run != _sampleCasesRun || _disposed) return;
            item.Show(page is null ? null : DocumentViewerViewModel.ToBitmap(page));
            item.Message = problem ?? string.Empty;

            item.IsBusy = false;
        }
    }

    private void MarkSampleCasesOutOfDate()
    {
        if (HasSampleCases) SampleCasesOutOfDate = true;
    }

    private void DisposeSampleCases()
    {
        _sampleCasesRun++;
        foreach (var item in SampleCases) item.Dispose();
    }
}
