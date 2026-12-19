using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Report Templates page (administrators only): the report designer for test report templates. The Templates pane lists the
/// templates and their template versions; selecting a version opens the designer on it (palette, canvas, properties and preview all
/// working on one <see cref="TemplateDraftViewModel"/>), editable for a draft and read-only for a published or retired version.
/// The open draft is saved when another version is selected, when the page is left (<see cref="Dispose"/>) and when the app exits
/// (<see cref="FlushOpenDraft"/>), so there is no unsaved-changes prompt.
/// </summary>
public partial class ReportTemplatesViewModel : PageViewModel, IDisposable
{
    private static WeakReference<ReportTemplatesViewModel>? _openPage;

    private readonly ReportPreviewSeams? _previewSeams;

    /// <summary>Hosts the confirmation and Publish dialogs.</summary>
    [ObservableProperty] private DialogManager _dialog;

    /// <summary>The template list and template version list.</summary>
    [ObservableProperty] private TemplateListViewModel _list;

    /// <summary>The designer of the selected template version, or null when no version is selected.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDesigner), nameof(IsReadOnly), nameof(EmptyText), nameof(OpenTemplateName), nameof(OpenState))] private ReportDesignerViewModel? _designer;

    /// <summary>Creates the page.</summary>
    public ReportTemplatesViewModel() : this(null)
    {
    }

    /// <summary>Creates the page with replacement preview steps.</summary>
    /// <param name="previewSeams">Replacement steps for the preview, for tests; null means the real ones.</param>
    public ReportTemplatesViewModel(ReportPreviewSeams? previewSeams)
    {
        _previewSeams = previewSeams;
        _dialog = new DialogManager();
        _dialog.Register<PublishTemplateView, PublishTemplateViewModel>();
        _dialog.Register<ReissueReportsView, ReissueReportsViewModel>();   // B3.11
        _list = new TemplateListViewModel(autoSelectFirst: false) { Confirm = ConfirmAsync };
        _list.PropertyChanged += OnListChanged;
        _list.PropertyChanged += OnListMessage;
        _openPage = new WeakReference<ReportTemplatesViewModel>(this);
        LoadDesigner();
    }

    /// <summary>The page title.</summary>
    public string Title => "Report Templates";

    /// <summary>True when a template version is open in the designer.</summary>
    public bool HasDesigner => Designer is not null;

    /// <summary>True when the open template version cannot be edited (published or retired): the designer shows it read-only.</summary>
    public bool IsReadOnly => Designer is { CanEdit: false };

    /// <summary>What the empty area says when no template version is open.</summary>
    public string EmptyText => "Open a template version to design it, or start a new template.";

    /// <summary>The note above a read-only template version.</summary>
    public string ReadOnlyNote => "Published versions can't be edited. Start a new draft from this one to change it.";

    /// <summary>The name of the open template (shown in the page header); empty when no template version is open.</summary>
    public string OpenTemplateName => Designer?.Draft.TemplateName ?? string.Empty;

    /// <summary>The state of the open template version: Draft, Published or Retired; empty when none is open.</summary>
    public string OpenState => Designer is null ? string.Empty : List.SelectedVersion?.State ?? (Designer.Draft.IsDraft ? SuiteStates.Draft : string.Empty);

    /// <summary>What the user was told when the draft could not be saved on leaving the page or on exit; null when nothing was lost.</summary>
    public string? LeaveNotice { get; private set; }

    /// <summary>Saves the open draft, stops its autosave and lets go of the page; called when the user leaves the page.</summary>
    public void Dispose()
    {
        List.PropertyChanged -= OnListChanged;
        List.PropertyChanged -= OnListMessage;
        if (Designer is { } designer)
        {
            // There is no unsaved-changes prompt, so a refused save must not be silent.
            if (!designer.Flush()) ReportUnsavedEdits(designer, notify: true);
            designer.Stop();
        }
        if (_openPage is { } open && open.TryGetTarget(out var page) && ReferenceEquals(page, this)) _openPage = null;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Saves the draft that the Report Templates page has open, if any (the app calls it on exit, before the exit backup). Never
    /// throws; returns true when nothing was left unsaved.
    /// </summary>
    public static bool FlushOpenDraft()
    {
        if (_openPage is not { } open || !open.TryGetTarget(out var page)) return true;
        if (page.Designer is not { } designer) return true;
        if (designer.Flush()) return true;
        page.ReportUnsavedEdits(designer, notify: false);
        return false;
    }

    private void ReportUnsavedEdits(ReportDesignerViewModel designer, bool notify)
    {
        var why = string.IsNullOrWhiteSpace(designer.Draft.SaveError) ? "the save was refused" : designer.Draft.SaveError.TrimEnd('.');
        LeaveNotice = $"Your edits to the draft of {designer.Draft.TemplateName} could not be saved ({why}).";
        LogService.Warn(LeaveNotice);
        if (notify) UserNotices.Warn("Report Templates", LeaveNotice);
    }

    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TemplateListViewModel.SelectedVersion)) return;
        LoadDesigner();
        OnPropertyChanged(nameof(OpenState));
        RaiseFrameTexts();
    }

    private void LoadDesigner()
    {
        var selected = List.SelectedVersion;
        if (Designer is { } open)
        {
            if (selected?.Version.Id == open.Draft.VersionId) return;
            // Save on leave. A draft that was deleted (or published) meanwhile has nowhere to be saved.
            if (IsOpenDraft(open.Draft.VersionId) && !open.Flush())
            {
                // The save was refused: keep the open draft (its save status says why) and put the selection back.
                // The template too: choosing another template has already replaced the version list.
                List.PropertyChanged -= OnListChanged;
                try
                {
                    if (List.SelectedTemplate?.Id != open.Draft.TemplateId && List.Templates.FirstOrDefault(t => t.Id == open.Draft.TemplateId) is { } template)
                        List.SelectedTemplate = template;
                    if (List.Versions.FirstOrDefault(v => v.Version.Id == open.Draft.VersionId) is { } back) List.SelectedVersion = back;
                }
                finally
                {
                    List.PropertyChanged += OnListChanged;
                }
                return;
            }
            CloseDesigner();
        }
        if (selected is null) return;
        ReportDesignerViewModel? created = null;
        var failure = Attempt(() => created = new ReportDesignerViewModel(new TemplateDraftViewModel(selected.Version.Id), _previewSeams),
            "The template version could not be opened.");
        if (failure is not null)
        {
            List.Message = failure;
            return;
        }
        if (created is not null)
        {
            created.CanvasZoom = _canvasZoom;
            created.Preview.Zoom = _previewZoom;
            created.Preview.LastUsedSessionId = _lastPreviewSession;
            created.PickUnderlayFile = PickUnderlayFile;
        }
        Designer = created;
    }

    /// <summary>Asks for the reference PDF of the open designer (RPT.11); set by the view, handed to each designer it opens.</summary>
    public Func<Task<string?>>? PickUnderlayFile { get; set; }

    /// <summary>True when the template version still exists and is a draft (a database error counts as still open, so the save is attempted and reports it).</summary>
    private bool IsOpenDraft(int versionId)
    {
        try
        {
            return ReportTemplateManager.GetVersion(versionId) is { State: SuiteStates.Draft };
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not check whether the open template draft still exists.", e);
            return true;
        }
    }

    private double _canvasZoom = SheetZoom.Default;
    private double _previewZoom = 100;
    private int? _lastPreviewSession;

    /// <summary>Stops the open designer's autosave and preview work and clears it.</summary>
    private void CloseDesigner()
    {
        var gone = Designer;
        if (gone is not null)
        {
            // The zooms are the reader's choice for the page, not for one template version: the next designer opens with them.
            _canvasZoom = gone.CanvasZoom;
            _previewZoom = gone.Preview.Zoom;
            _lastPreviewSession = gone.Preview.LastUsedSessionId ?? _lastPreviewSession;
        }
        Designer = null;
        gone?.Stop();
    }

    partial void OnDesignerChanged(ReportDesignerViewModel? oldValue, ReportDesignerViewModel? newValue)
    {
        if (oldValue is not null) oldValue.Draft.PropertyChanged -= OnOpenDraftChanged;
        if (newValue is not null) newValue.Draft.PropertyChanged += OnOpenDraftChanged;
        PublishCommand.NotifyCanExecuteChanged();
        DuplicateBlockCommand.NotifyCanExecuteChanged();
        RemoveBlockCommand.NotifyCanExecuteChanged();
        RaiseFrameTexts();
    }

    private void OnOpenDraftChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TemplateDraftViewModel.SelectedBlockId)) return;
        DuplicateBlockCommand.NotifyCanExecuteChanged();
        RemoveBlockCommand.NotifyCanExecuteChanged();
    }

    private bool CanChangeSelectedBlock() => Designer is { CanEdit: true, Draft.SelectedBlockId: not null };

    /// <summary>Duplicate (ribbon, Edit): copies the selected block and selects the copy; a refusal shows in the designer's message line.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeSelectedBlock))]
    private void DuplicateBlock()
    {
        if (Designer is not { } designer || designer.Draft.SelectedBlockId is not { } id) return;
        ApplyBlockEdit(designer, LayoutEditor.Duplicate(designer.Draft.Layout, id));
    }

    /// <summary>Remove (ribbon, Edit): removes the selected block with its children; a refusal shows in the designer's message line.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeSelectedBlock))]
    private void RemoveBlock()
    {
        if (Designer is not { } designer || designer.Draft.SelectedBlockId is not { } id) return;
        ApplyBlockEdit(designer, LayoutEditor.Remove(designer.Draft.Layout, id));
    }

    private static void ApplyBlockEdit(ReportDesignerViewModel designer, LayoutEdit edit)
    {
        if (!edit.Ok) designer.Message = edit.Problem!;
        else designer.Draft.Apply(edit);
    }

    /// <summary>Asks a confirmation question in a dialog; the confirm button is labelled with the action; true when the user confirmed.</summary>
    private Task<bool> ConfirmAsync(string text, string confirmLabel)
    {
        var done = new TaskCompletionSource<bool>();
        Dialog.CreateDialog("Report Templates", text)
            .WithPrimaryButton(confirmLabel, () =>
            {
                Dialog.Close(true);
                done.TrySetResult(true);
            })
            .WithCancelButton("Cancel", () =>
            {
                Dialog.Close(false);
                done.TrySetResult(false);
            })
            .Show();
        return done.Task;
    }

    private bool CanPublish() => Designer is { CanEdit: true };

    /// <summary>
    /// Publish: refused with a message while the draft has errors; otherwise saves the draft and opens the Publish dialog, and after
    /// a publish reloads the list and shows the new template version (read-only).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPublish))]
    private void Publish()
    {
        if (Designer is not { } designer || !designer.Draft.CanEdit) return;
        var draft = designer.Draft;
        if (draft.HasErrors)
        {
            var errors = draft.Problems.Count(p => p.Severity == ProblemSeverity.Error);
            List.Message = errors == 1
                ? "The draft has 1 error. Fix it before publishing."
                : $"The draft has {errors} errors. Fix them before publishing.";
            return;
        }
        if (!designer.Flush())
        {
            List.Message = draft.SaveError;
            return;
        }
        PublishTemplateViewModel dialog;
        try
        {
            dialog = new PublishTemplateViewModel(Dialog, draft.VersionId);
        }
        catch (ArgumentException e)
        {
            ReportDialogOpenFailed(e);
            return;
        }
        catch (TemplateLifecycleException e)
        {
            ReportDialogOpenFailed(e);
            return;
        }
        catch (System.Data.Common.DbException e)
        {
            ReportDialogOpenFailed(e);
            return;
        }
        var finished = false;
        void ReportDialogOpenFailed(Exception e)
        {
            LogService.Warn("The Publish dialog for a template draft could not be opened.", e);
            List.Message = e.Message;
        }
        void Finish()
        {
            // The dialog stays open after a publish, so this runs whenever it ends: Close, Cancel, outside click or Escape.
            if (finished || dialog.PublishedVersionNumber is null) return;
            finished = true;
            List.Message = $"Published as version {dialog.PublishedVersionNumber}.";
            CloseDesigner();
            List.Reload();
            // The reload keeps the selected version, so it does not report a change: open the published version's designer here.
            LoadDesigner();
        }
        Dialog.CreateDialog(dialog)
            .Dismissible()
            .WithSuccessCallback(_ => Finish())
            .WithCancelCallback(Finish)
            .Show();
    }
}
