using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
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

    /// <summary>The number of sheets (pages) the canvas draws for the body: one more than the Page Breaks in it.</summary>
    public int PageCount => BodySheets.Split(Draft.Layout.Body).Count;

    private void AddPage()
    {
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
        Palette.Dispose();
        Properties.Dispose();
        Preview.Dispose();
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
                OnPropertyChanged(nameof(PageCount));
                OnPropertyChanged(nameof(SaveStatus));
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
                errors > 0 ? (errors == 1 ? "1 error" : $"{errors} errors") : null,
                warnings > 0 ? (warnings == 1 ? "1 warning" : $"{warnings} warnings") : null,
            }.Where(s => s is not null));
        ProblemDetails = string.Join(Environment.NewLine, problems.Take(8).Select(p => p.BlockId is null ? p.Message : $"{p.BlockId}: {p.Message}"));
    }
}
