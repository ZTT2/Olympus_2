using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>
/// The report designer for ONE open template version: it holds the <see cref="TemplateDraftViewModel"/> and the palette, properties
/// pane and preview that all work on that same draft, and gives the Report Templates page what its toolbar and canvas show (the
/// title, the problems line, the save status, Undo, Redo and Save, and the preview's sample facts, page map and stale-marker flag).
/// The page creates one per selected template version and disposes it when another is selected. It holds no Avalonia type.
/// </summary>
public sealed partial class ReportDesignerViewModel : ViewModelBase, IDisposable
{
    private bool _disposed;

    /// <summary>Opens the designer on a template version.</summary>
    /// <param name="draft">The open template version; the palette, properties pane and preview are built on it.</param>
    /// <param name="previewSeams">Replacement steps for the preview, for tests; null means the real ones.</param>
    public ReportDesignerViewModel(TemplateDraftViewModel draft, ReportPreviewSeams? previewSeams = null)
    {
        Draft = draft ?? throw new ArgumentNullException(nameof(draft));
        Palette = new BlockPaletteViewModel(draft);
        Properties = new BlockPropertiesViewModel(draft);
        Preview = new ReportPreviewViewModel(draft, draft.Scope, previewSeams);
        UndoCommand = new RelayCommand(() => Draft.UndoCommand.Execute(null), () => Draft.UndoCommand.CanExecute(null));
        RedoCommand = new RelayCommand(() => Draft.RedoCommand.Execute(null), () => Draft.RedoCommand.CanExecute(null));
        SaveCommand = new RelayCommand(Save, () => Draft.CanEdit);
        AddPageCommand = new RelayCommand(AddPage, () => Draft.CanEdit);
        Draft.PropertyChanged += OnDraftChanged;
        Draft.UndoCommand.CanExecuteChanged += OnUndoRedoChanged;
        Draft.RedoCommand.CanExecuteChanged += OnUndoRedoChanged;
        Preview.PropertyChanged += OnPreviewChanged;
        Palette.PropertyChanged += OnPaletteChanged;
        _sampleModality = SampleReportContext.ModalityOf(draft.Scope);
        _ = RestoreUnderlayAsync();
        RefreshProblems();
    }

    /// <summary>The open template version: its layout, selection, Undo history, problems and autosave.</summary>
    public TemplateDraftViewModel Draft { get; }

    /// <summary>The block palette, inserting into <see cref="Draft"/>.</summary>
    public BlockPaletteViewModel Palette { get; }

    /// <summary>The properties pane of the block selected in <see cref="Draft"/>.</summary>
    public BlockPropertiesViewModel Properties { get; }

    /// <summary>The preview pane: test session picker, Client Copy, Refresh Preview and the page-break markers.</summary>
    public ReportPreviewViewModel Preview { get; }

    /// <summary>The heading above the canvas: the template's name and whether this is its draft or a read-only version.</summary>
    public string Title => Draft.IsDraft ? $"{Draft.TemplateName} · Draft" : $"{Draft.TemplateName} · Read-only version";

    /// <summary>True when the version can be edited (a draft, and the signed-in user is an administrator).</summary>
    public bool CanEdit => Draft.CanEdit;

    /// <summary>The sample test session facts the canvas summaries quote (from the preview); null when none is chosen.</summary>
    public SampleFacts? Facts => Preview.Facts;

    /// <summary>The pages of the last preview, for the canvas's page-break markers; null before the first preview.</summary>
    public PageMap? PageMap => Preview.PageMap;

    /// <summary>True when the draft changed since the last preview, so the canvas greys its page markers.</summary>
    public bool MarkersStale => Preview.MarkersStale;

    /// <summary>The problems line: "No problems", or the count of errors and warnings in the draft.</summary>
    [ObservableProperty] private string _problems = string.Empty;

    /// <summary>The problems themselves, one per line, for the line's tooltip; empty when there are none.</summary>
    [ObservableProperty] private string _problemDetails = string.Empty;

    /// <summary>True when the draft has at least one error (Publish is refused until they are fixed).</summary>
    [ObservableProperty] private bool _hasErrors;

    /// <summary>The last edit the canvas refused (for example a page break dropped into the header); empty when none. The page sets it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMessage))] private string _message = string.Empty;

    /// <summary>The zoom of the Design tab's canvas in percent (see <see cref="SheetZoom"/>); the zoom buttons and Ctrl with the mouse wheel change it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanvasZoomText))] private double _canvasZoom = SheetZoom.Default;

    /// <summary>The canvas zoom as the reset button shows it, for example "100 %".</summary>
    public string CanvasZoomText => $"{CanvasZoom:0} %";

    /// <summary>Zoom in: one step larger, up to the largest zoom.</summary>
    [RelayCommand]
    private void ZoomCanvasIn() => CanvasZoom = SheetZoom.In(CanvasZoom);

    /// <summary>Zoom out: one step smaller, down to the smallest zoom.</summary>
    [RelayCommand]
    private void ZoomCanvasOut() => CanvasZoom = SheetZoom.Out(CanvasZoom);

    /// <summary>Back to 100 %.</summary>
    [RelayCommand]
    private void ResetCanvasZoom() => CanvasZoom = SheetZoom.Default;

    /// <summary>Fit Width (RPT-06): zooms so one sheet fills the canvas, given the canvas's width; nothing before it is laid out.</summary>
    [RelayCommand]
    private void FitCanvasWidth(double canvasWidth)
    {
        if (canvasWidth > SheetZoom.CanvasChrome) CanvasZoom = SheetZoom.FitWidth(canvasWidth);
    }

    /// <summary>The canvas bar's page count (RPT-06): "1 page", "3 pages"; a Page Break in the body starts the next sheet.</summary>
    public string PageCountText
    {
        get
        {
            var count = BodySheets.Split(Draft.Layout.Body).Count;
            return count == 1 ? "1 page" : $"{count} pages";
        }
    }

    /// <summary>True when <see cref="Message"/> has text.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>"Saved", "Unsaved changes" (the draft saves itself shortly after an edit), or why the last save was refused.</summary>
    public string SaveStatus =>
        !string.IsNullOrEmpty(Draft.SaveError) ? Draft.SaveError : Draft.IsDirty ? "Unsaved changes" : "Saved";

    /// <summary>Undo: goes back to the layout before the last edit.</summary>
    public IRelayCommand UndoCommand { get; }

    /// <summary>Redo: reapplies the layout that Undo left.</summary>
    public IRelayCommand RedoCommand { get; }

    /// <summary>Save: saves the draft now (it also saves itself, and when the page is left).</summary>
    public IRelayCommand SaveCommand { get; }

    /// <summary>Add Page: adds a Page Break at the end of the body (one more sheet on the canvas) and selects it; Undo takes it back.</summary>
    public IRelayCommand AddPageCommand { get; }

    private void AddPage()
    {
        Message = string.Empty;
        var edit = LayoutEditor.AddPage(Draft.Layout);
        if (!Draft.Apply(edit))
        {
            if (edit.Problem is not null) Message = edit.Problem;
            return;
        }

        Draft.SelectedBlockId = edit.BlockId;
    }

    /// <summary>Saves the draft when it has unsaved edits; true when it is saved afterwards, false when the save was refused (<see cref="SaveStatus"/> says why).</summary>
    public bool Flush()
    {
        var saved = Draft.Flush();
        OnPropertyChanged(nameof(SaveStatus));
        return saved;
    }

    private void Save() => Flush();

    /// <summary>Stops the draft's autosave and the preview's work and lets go of the draft; the page calls it when it closes the designer.</summary>
    public void Stop() => Dispose();

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Draft.PropertyChanged -= OnDraftChanged;
        Draft.UndoCommand.CanExecuteChanged -= OnUndoRedoChanged;
        Draft.RedoCommand.CanExecuteChanged -= OnUndoRedoChanged;
        Preview.PropertyChanged -= OnPreviewChanged;
        Palette.PropertyChanged -= OnPaletteChanged;
        Palette.Dispose();
        Properties.Dispose();
        Preview.Dispose();
        DisposeSampleCases();
        DisposeUnderlay();
        Draft.Stop();
        GC.SuppressFinalize(this);
    }

    private void OnUndoRedoChanged(object? sender, EventArgs e)
    {
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    private void OnDraftChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TemplateDraftViewModel.HasErrors):
                RefreshProblems();
                break;
            case nameof(TemplateDraftViewModel.Layout):
                Message = string.Empty;   // a refusal belongs to the edit that was refused, not to the ones after it
                OnPropertyChanged(nameof(SaveStatus));
                OnPropertyChanged(nameof(PageCountText));
                MarkSampleCasesOutOfDate();
                if (_sample is not null && SampleKey() != _sampleKey) InvalidateSample();
                break;
            case nameof(TemplateDraftViewModel.SelectedBlockId):
                Message = string.Empty;
                break;
            case nameof(TemplateDraftViewModel.IsDirty):
            case nameof(TemplateDraftViewModel.SaveError):
                OnPropertyChanged(nameof(SaveStatus));
                break;
        }
    }

    private void OnPreviewChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ReportPreviewViewModel.Facts): OnPropertyChanged(nameof(Facts)); break;
            case nameof(ReportPreviewViewModel.PageMap): OnPropertyChanged(nameof(PageMap)); break;
            case nameof(ReportPreviewViewModel.MarkersStale): OnPropertyChanged(nameof(MarkersStale)); break;
        }
    }

    // ------------------------------------------------------------------ sample data of the canvas (D289)

    private readonly Dictionary<string, ReportContext> _baseSamples = new(StringComparer.Ordinal);
    private SampleReport? _sample;
    private string? _sampleKey;
    private bool _sampleFailed;

    /// <summary>The modalities the canvas can draw sample data for (the picker shows when the template's scope is Any).</summary>
    public IReadOnlyList<string> SampleModalities => Modalities.All;

    /// <summary>True when the template has no suite of its own (scope Any), so the canvas asks which modality's sample data to draw.</summary>
    public bool ShowsModalityPicker => Draft.Suite is null;

    /// <summary>The modality whose sample test session the canvas draws (the template's scope, or the picker's choice for scope Any).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SelectedSample))] private string _sampleModality;

    /// <summary>The sample data scenario the canvas draws (the scenario chips).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsTypical), nameof(IsAllPass), nameof(IsNothingRecorded), nameof(IsLongText), nameof(SelectedSample))]
    private SampleScenario _sampleScenario = SampleScenario.Typical;

    /// <summary>How the canvas lays out the sheets: pages, page spread, or client and internal copies side by side.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPagesView), nameof(IsSpreadView), nameof(IsCopiesView))]
    private CanvasView _canvasView = CanvasView.Pages;

    /// <summary>True when the canvas draws the redline: the margins, each block's size and the gaps, in points.</summary>
    [ObservableProperty] private bool _redline;

    /// <summary>Scenario chip "Typical": a completed test with one failed result.</summary>
    public bool IsTypical { get => SampleScenario == SampleScenario.Typical; set { if (value) SampleScenario = SampleScenario.Typical; } }

    /// <summary>Scenario chip "All pass".</summary>
    public bool IsAllPass { get => SampleScenario == SampleScenario.AllPass; set { if (value) SampleScenario = SampleScenario.AllPass; } }

    /// <summary>Scenario chip "Nothing recorded": a draft with no readings.</summary>
    public bool IsNothingRecorded { get => SampleScenario == SampleScenario.NothingRecorded; set { if (value) SampleScenario = SampleScenario.NothingRecorded; } }

    /// <summary>Scenario chip "Long text": long names and notes.</summary>
    public bool IsLongText { get => SampleScenario == SampleScenario.LongText; set { if (value) SampleScenario = SampleScenario.LongText; } }

    /// <summary>View "Pages".</summary>
    public bool IsPagesView { get => CanvasView == CanvasView.Pages; set { if (value) CanvasView = CanvasView.Pages; } }

    /// <summary>View "Spread".</summary>
    public bool IsSpreadView { get => CanvasView == CanvasView.Spread; set { if (value) CanvasView = CanvasView.Spread; } }

    /// <summary>View "Client and internal".</summary>
    public bool IsCopiesView { get => CanvasView == CanvasView.ClientAndInternal; set { if (value) CanvasView = CanvasView.ClientAndInternal; } }

    /// <summary>
    /// The sample data the canvas draws the blocks with: a made-up test session of <see cref="SampleModality"/> in the chosen
    /// <see cref="SampleScenario"/>, prepared for the draft's blocks. Made when first read and again when the scenario, the modality
    /// or a block it prepares data for changes. Null when it could not be made (the canvas then draws block cards).
    /// </summary>
    public SampleReport? Sample
    {
        get
        {
            if (_sample is not null || _sampleFailed) return _sample;
            var key = SampleKey();
            _sample = SampleReportContext.TryMake(() => BaseSample(SampleModality, SampleScenario), Draft.Layout, key);
            _sampleFailed = _sample is null;
            _sampleKey = _sample is null ? null : key;
            Palette.Sample = _sample;
            return _sample;
        }
    }

    /// <summary>The sample test session of a modality and scenario before it is prepared for a layout; made once per designer.</summary>
    private ReportContext BaseSample(string modality, SampleScenario scenario)
    {
        var baseKey = modality + "|" + scenario;
        if (_baseSamples.TryGetValue(baseKey, out var context)) return context;
        var suite = Draft.Suite is { } own && string.Equals(SampleReportContext.ModalityOf(Draft.Scope), modality, StringComparison.Ordinal) ? own : null;
        // RPT.18: a template kind draws a made-up dose report or annual summary instead of a test session.
        context = ReportDocumentSamples.For(Draft.Scope, scenario, SampleReportContext.PracticeLetterhead())
                  ?? SampleReportContext.Build(modality, scenario, suite, SampleReportContext.PracticeLetterhead());
        _baseSamples[baseKey] = context;
        return context;
    }

    private string SampleKey() => SampleModality + "|" + SampleScenario + "|" + SampleReportContext.DataKey(Draft.Layout);

    private void InvalidateSample()
    {
        _sample = null;
        _sampleFailed = false;
        OnPropertyChanged(nameof(Sample));
        if (Palette.ShowPictures) _ = Sample;
    }

    partial void OnSampleModalityChanged(string value)
    {
        InvalidateSample();
        MarkSampleCasesOutOfDate();
    }

    partial void OnSampleScenarioChanged(SampleScenario value) => InvalidateSample();

    private void OnPaletteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BlockPaletteViewModel.ShowPictures) && Palette.ShowPictures) Palette.Sample = Sample;
    }

    private void RefreshProblems()
    {
        var problems = Draft.Problems.ToList();
        var errors = problems.Count(p => p.Severity == ProblemSeverity.Error);
        var warnings = problems.Count - errors;
        HasErrors = errors > 0;
        Problems = problems.Count == 0
            ? "No problems"
            : string.Join(", ", new[]
            {
                errors > 0 ? errors.Plural("error") : null,
                warnings > 0 ? warnings.Plural("warning") : null,
            }.Where(s => s is not null));
        ProblemDetails = string.Join(Environment.NewLine, problems.Take(8).Select(p => p.Text));
    }
}
