using System;
using System.ComponentModel;
using System.IO;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Test Suites page (administrators only): the Suites tab (suite list, suite version list, the draft editor for the
/// selected draft suite version with its override layers on a sub-tab, and Publish) and the Releases tab. The open draft is
/// saved when the page is left (<see cref="Dispose"/>), when another suite version is selected, and when the app exits
/// (<see cref="FlushOpenDraft"/>), so there is no unsaved-changes prompt.
/// </summary>
public partial class TestSuitesViewModel : PageViewModel, IDisposable
{
    private static WeakReference<TestSuitesViewModel>? _openPage;


    /// <summary>Hosts the confirmation and Publish dialogs.</summary>
    [ObservableProperty] private DialogManager _dialog;

    /// <summary>The suite list and suite version list.</summary>
    [ObservableProperty] private SuiteListViewModel _list;

    /// <summary>The Releases tab's content.</summary>
    [ObservableProperty] private ReleasesViewModel _releases;

    /// <summary>The editor of the selected draft suite version, or null when the selection is not a draft.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDraft), nameof(GoBackText), nameof(ShowsSuiteToolbar), nameof(DesignerScreen), nameof(LibraryEditScreen), nameof(ShowsPageTabs), nameof(ShowsPageHeader), nameof(ShowsBreadcrumbBar))] private SuiteDraftViewModel? _draft;

    /// <summary>The override layer editor of the selected draft, or null.</summary>
    [ObservableProperty] private ScopeViewModel? _scope;

    /// <summary>The full-page step shown; <see cref="SuiteScreen.SuiteList"/> is the suite list with its page tabs.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSuiteListScreen), nameof(IsVersionsScreen), nameof(IsOutlineScreen), nameof(IsEditTestScreen), nameof(IsScopeScreen), nameof(IsPreviewScreen), nameof(IsPublishScreen), nameof(IsInputPagesScreen), nameof(IsProblemsScreen), nameof(ShowsPreview), nameof(TabsColumnSpan), nameof(ShowsBreadcrumbBar), nameof(ShowsSuiteToolbar), nameof(DesignerScreen), nameof(LibraryEditScreen), nameof(ShowsPageTabs), nameof(ShowsPageHeader), nameof(ShowsPreviewSwitch), nameof(ShowsViewSwitch))]
    private SuiteScreen _screen = SuiteScreen.SuiteList;

    /// <summary>The screen the Edit Test screen returns to.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GoBackText))] private SuiteScreen? _previousScreen;

    /// <summary>The selected page tab (bound to the page tabs' selected index).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSuitesTab), nameof(ShowsPreview), nameof(TabsColumnSpan), nameof(ShowsBreadcrumbBar), nameof(ShowsSuiteToolbar), nameof(DesignerScreen), nameof(LibraryEditScreen), nameof(ShowsPageTabs), nameof(ShowsPageHeader))] private int _pageTab;

    /// <summary>True on the Suites tab; the breadcrumb of the suite screens shows only there (Releases and Test Library are not suite screens).</summary>
    public bool IsSuitesTab => PageTab == 0;

    /// <summary>Where the test on the Edit Test screen lives: the suite draft, an override layer or the test library.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsLibraryEdit), nameof(ShowSuiteLinks), nameof(GoBackText), nameof(ShowsSuiteToolbar), nameof(DesignerScreen), nameof(LibraryEditScreen), nameof(ShowsPageTabs), nameof(ShowsPageHeader), nameof(ShowsBreadcrumbBar))] private SuiteEditSource _editSource = SuiteEditSource.Suite;

    /// <summary>True when the Edit Test screen edits a library test.</summary>
    public bool IsLibraryEdit => EditSource == SuiteEditSource.Library;

    /// <summary>True when the suite links show (Preview This Test, the Tests and Outline crumb, previous and next, the position text).</summary>
    public bool ShowSuiteLinks => EditSource != SuiteEditSource.Library;

    /// <summary>True while the suite list screen is shown.</summary>
    public bool IsSuiteListScreen => Screen == SuiteScreen.SuiteList;

    /// <summary>True while the Versions screen is shown.</summary>
    public bool IsVersionsScreen => Screen == SuiteScreen.Versions;

    /// <summary>True while the Tests and Outline screen is shown.</summary>
    public bool IsOutlineScreen => Screen == SuiteScreen.Outline;

    /// <summary>True while the Edit Test screen is shown.</summary>
    public bool IsEditTestScreen => Screen == SuiteScreen.EditTest;

    /// <summary>True while the Scope screen is shown.</summary>
    public bool IsScopeScreen => Screen == SuiteScreen.Scope;

    /// <summary>True while the Preview and Try screen is shown.</summary>
    public bool IsPreviewScreen => Screen == SuiteScreen.Preview;

    /// <summary>True while the Publish screen is shown.</summary>
    public bool IsPublishScreen => Screen == SuiteScreen.Publish;

    /// <summary>True while the Input Pages screen is shown.</summary>
    public bool IsInputPagesScreen => Screen == SuiteScreen.InputPages;

    /// <summary>True while the Problems screen is shown.</summary>
    public bool IsProblemsScreen => Screen == SuiteScreen.Problems;

    private InputPagesCardViewModel? _inputPages;
    private TestEditorViewModel? _hookedDraftEditor;
    private TestEditorViewModel? _hookedScopeEditor;

    /// <summary>The Input Pages card on the open draft (base scope, then the override layers); null without a draft.</summary>
    public InputPagesCardViewModel? InputPages
    {
        get => _inputPages;
        private set
        {
            if (ReferenceEquals(_inputPages, value)) return;
            if (_inputPages is not null) _inputPages.OpenTestRequested -= OnOwnedPageOpened;
            _inputPages = value;
            if (value is not null) value.OpenTestRequested += OnOwnedPageOpened;
            OnPropertyChanged();
        }
    }

    /// <summary>Raised after Open on an owned page moved to its test: the view moves the focus into the input page panel.</summary>
    public event Action? FocusInputPagePanelRequested;

    /// <summary>Builds the Input Pages card on the draft's current definition (its writes mark the draft changed, which gives Undo, Save and the leave check).</summary>
    private void RebuildInputPages(SuiteDraftViewModel? draft)
    {
        InputPages?.Stop();
        if (draft is null) { InputPages = null; return; }
        var baseScope = new SuitePageScope(draft.Definition, () => draft.MarkEdited(null));
        InputPages = new InputPagesCardViewModel(baseScope, draft.Definition, Scope, ModalityOf(draft), SuiteDraftViewModel.ValidationTimerFactory)
        {
            DraftProblems = draft.CurrentProblems,
            Published = draft.PublishedDefinitions,
            BackToSuiteCommand = BackToSuiteCommand,
            OpenProblemsCommand = new RelayCommand(() => ShowScreenCommand.Execute(SuiteScreen.Problems))
        };
    }

    private void RehookEditors()
    {
        Swap(ref _hookedDraftEditor, Draft?.Editor);
        Swap(ref _hookedScopeEditor, Scope?.Editor);
    }

    private void Swap(ref TestEditorViewModel? hooked, TestEditorViewModel? next)
    {
        if (ReferenceEquals(hooked, next)) return;
        if (hooked is not null) hooked.EditSharedPageRequested -= OnEditSharedPageRequested;
        hooked = next;
        if (next is not null) next.EditSharedPageRequested += OnEditSharedPageRequested;
    }

    /// <summary>The "Edit in Input Pages" link of a test: shows the Input Pages screen with that shared page selected.</summary>
    private async void OnEditSharedPageRequested(string pageId)
    {
        await RequestScreenAsync(SuiteScreen.InputPages, () =>
        {
            if (InputPages is not { } card) return false;
            if (Screen == SuiteScreen.EditTest) PreviousScreen = SuiteScreen.EditTest;
            card.SelectPage(pageId);
            return true;
        });
    }

    /// <summary>Open on an owned page: opens the owning test on the Edit Test screen and focuses the panel.</summary>
    private async void OnOwnedPageOpened(string testId)
    {
        if (Draft?.Definition.Find(testId) is not { } test) return;
        await OpenTestAsync(test);
        if (Screen == SuiteScreen.EditTest) FocusInputPagePanelRequested?.Invoke();
    }

    /// <summary>The breadcrumb trail of the current screen; empty until task 5.4 computes it.</summary>
    [ObservableProperty] private IReadOnlyList<BreadcrumbItem> _breadcrumbs = Array.Empty<BreadcrumbItem>();

    /// <summary>The editor of the current test: the library's for a library test, the layer's for a layer test, else the draft's.</summary>
    public TestEditorViewModel? ActiveEditor => EditSource switch
    {
        SuiteEditSource.Library => Library.Editor,
        SuiteEditSource.Layer => Scope?.Editor,
        _ => Draft?.Editor
    };

    /// <summary>
    /// Asks the leave check question. Null (the default) shows the Leave screen dialog on <see cref="Dialog"/>; a test (or a host) can
    /// set it to answer without a dialog. Receives the question and returns the choice.
    /// </summary>
    public Func<string, Task<LeaveChoice>>? LeaveChooser { get; set; }

    /// <summary>The leave check prompt that was shown last (null before the first); kept so tests can answer it.</summary>
    public LeaveScreenViewModel? LeaveDialog { get; private set; }

    partial void OnEditSourceChanged(SuiteEditSource value)
    {
        OnPropertyChanged(nameof(ActiveEditor));
        RefreshToolbarSelection();
        RefreshBreadcrumbs();
    }

    partial void OnScreenChanged(SuiteScreen value)
    {
        // The outline's chips are worked out only while the outline shows (each pass builds a trial testing dialog).
        if (Draft is { } draft) draft.ShowsSamples = value == SuiteScreen.Outline;
        // Back on the outline: the docked input page reads the pages again (Input Pages may have changed them).
        if (value == SuiteScreen.Outline) Draft?.Editor?.PagePicker?.Refresh();
        if (value == SuiteScreen.Outline) RefreshDesignerView();
        RefreshBreadcrumbs();
        // Back on the list: the preview picks up what changed on the suite screens (edits, problems, a new draft).
        if (value == SuiteScreen.SuiteList) RefreshPreview(usedBy: true);
    }

    partial void OnEditingLayerNameChanged(string? value) => RefreshBreadcrumbs();

    partial void OnScopeChanging(ScopeViewModel? oldValue, ScopeViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnEditorSourceChanged;
            oldValue.Dispose(); // its layer editor's timers and picture reads (A22-21)
        }
        if (newValue is not null) newValue.PropertyChanged += OnEditorSourceChanged;
    }

    partial void OnScopeChanged(ScopeViewModel? value)
    {
        HookScopeSwitch(value);
        OnPropertyChanged(nameof(ActiveEditor));
    }

    partial void OnDraftChanging(SuiteDraftViewModel? oldValue, SuiteDraftViewModel? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= OnDraftPropertyChanged;
        if (newValue is not null) newValue.PropertyChanged += OnDraftPropertyChanged;
    }

    private void OnEditorSourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Editor")
        {
            OnPropertyChanged(nameof(ActiveEditor));
            RehookEditors();
        }
    }

    private void OnDraftPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SuiteDraftViewModel.Editor))
        {
            OnPropertyChanged(nameof(ActiveEditor));
            RehookEditors();
        }
        else if (e.PropertyName == nameof(SuiteDraftViewModel.CanUndo)) RefreshPending();
        else if (e.PropertyName == nameof(SuiteDraftViewModel.SelectedTest)) RefreshToolbarSelection();
        // One side sheet at a time (TST-09): opening Try draft on unit closes a publish sheet that has not published.
        else if (e.PropertyName == nameof(SuiteDraftViewModel.Trying) && Draft?.Trying is not null && Publishing is { HasPublished: false }) Publishing = null;
        OnDraftChangedForViews(e);
    }

    private void OnLibraryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryViewModel.Editor)) OnPropertyChanged(nameof(ActiveEditor));
        else if (e.PropertyName == nameof(LibraryViewModel.HasUnsavedChanges)) RefreshPending();
    }

    /// <summary>The name of the override layer being edited, or null.</summary>
    [ObservableProperty] private string? _editingLayerName;

    /// <summary>The Publish screen's view model; null until the Publish screen is entered.</summary>
    [ObservableProperty] private PublishSuiteViewModel? _publishing;

    /// <summary>True when the screen being left has edits that were not saved explicitly.</summary>
    [ObservableProperty] private bool _pendingEdits;

    /// <summary>The Test Library tab's content.</summary>
    public LibraryViewModel Library { get; }

    /// <summary>The Suggest From Pattern dialog that was opened last (null before the first); kept so tests can reach it.</summary>
    public NewTestPatternViewModel? PatternDialog { get; private set; }

    /// <summary>Creates the page.</summary>
    public TestSuitesViewModel()
    {
        _dialog = new DialogManager();
        _dialog.Register<PublishSuiteView, PublishSuiteViewModel>();
        _dialog.Register<NewTestPatternView, NewTestPatternViewModel>();
        _dialog.Register<FormulaDialogView, FormulaDialogViewModel>();
        _dialog.Register<LeaveScreenView, LeaveScreenViewModel>();
        _dialog.Register<ReferenceModelEditorView, ReferenceModelEditorViewModel>();
        _dialog.Register<FindReplaceView, FindReplaceViewModel>();
        _dialog.Register<LimitReplayView, LimitReplayViewModel>();
        _list =new SuiteListViewModel() { Confirm = ConfirmAsync };
        _releases = new ReleasesViewModel();
        _list.PropertyChanged += OnListChanged;
        _list.Reloaded += OnListReloaded;
        _list.Loading.PropertyChanged += OnListLoadingChanged;
        _list.BackCommand = BackToListCommand;
        _list.OpenCommand = OpenSuiteCommand;
        _list.VersionsCommand = ShowVersionsCommand;
        _list.SubjectName = _list.SelectedSuite?.Name;
        Library = new LibraryViewModel { CurrentDraft = () => Draft };
        Library.PropertyChanged += OnLibraryPropertyChanged;
        RefreshBreadcrumbs();
        _openPage = new WeakReference<TestSuitesViewModel>(this);
        LoadDraft();
        RefreshPreview(usedBy: true);
    }

    /// <summary>True when a draft suite version is open in the editor.</summary>
    public bool HasDraft => Draft is not null;

    /// <summary>Saves the open draft, stops its autosave and lets go of the page; called when the user leaves the page.</summary>
    public void Dispose()
    {
        List.PropertyChanged -= OnListChanged;
        List.Reloaded -= OnListReloaded;
        List.Loading.PropertyChanged -= OnListLoadingChanged;
        Library.PropertyChanged -= OnLibraryPropertyChanged;
        // Pending edits are saved, not prompted for: a dialog cannot be relied on while the page is being disposed.
        if (Draft is { } draft)
        {
            // There is no unsaved-changes prompt (the draft is not live), so a refused save must not be silent: keep a copy and say so.
            if (!draft.Flush()) ReportUnsavedEdits(draft, notify: true);
        }
        Library.Dispose();
        Scope?.Dispose();
        Draft?.Stop();
        InputPages?.Stop();
        if (_openPage is { } open && open.TryGetTarget(out var page) && ReferenceEquals(page, this)) _openPage = null;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Saves the draft that the Test Suites page has open, if any (the app calls it on exit, before the exit backup). Never throws;
    /// returns true when nothing was left unsaved.
    /// </summary>
    public static bool FlushOpenDraft()
    {
        if (_openPage is not { } open || !open.TryGetTarget(out var page)) return true;
        var draftSaved = true;
        if (page.Draft is { } draft && !draft.Flush())
        {
            draftSaved = false;
            page.ReportUnsavedEdits(draft, notify: false);
        }
        var librarySaved = page.Library.Flush();
        return draftSaved && librarySaved;
    }

    /// <summary>
    /// What the user was told when edits could not be saved on leaving the page (or on exit): why, and where the copy of the draft
    /// was kept (a file in the Recovery folder that Import on the Suites tab reads). Null when nothing was lost.
    /// </summary>
    public string? LeaveNotice { get; private set; }

    /// <summary>
    /// The draft could not be saved while the page was being left: keeps a copy of the unsaved suite definition in the Recovery folder
    /// (the draft's own JSON; Import would refuse a half-finished draft, so it is not in the exchange format), logs it and, when
    /// <paramref name="notify"/>, raises a notice for the main window. Leaving is never blocked (spec §8.5: no navigation veto).
    /// </summary>
    private void ReportUnsavedEdits(SuiteDraftViewModel draft, bool notify)
    {
        string? path = null;
        Attempt(() => path = WriteRecoveryCopy(draft), "The unsaved edits could not be kept.");
        var why = string.IsNullOrWhiteSpace(draft.SaveError) ? "the save was refused" : draft.SaveError.TrimEnd('.');
        LeaveNotice = path is null
            ? $"Your edits to the draft could not be saved ({why}) and no copy could be kept."
            : $"Your edits to the draft could not be saved ({why}). A copy of the draft was kept in {path}.";
        LogService.Warn(LeaveNotice);
        if (notify) UserNotices.Warn("Test Suites", LeaveNotice);
    }

    private string WriteRecoveryCopy(SuiteDraftViewModel draft)
    {
        var folder = Path.Combine(GlobalConfig.appFolder, "Recovery");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"suite-draft-{draft.VersionId}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        File.WriteAllText(file, draft.Definition.ToJson());
        return file;
    }

    partial void OnDraftChanged(SuiteDraftViewModel? value)
    {
        Library?.RefreshDraftState();
        OnPropertyChanged(nameof(ActiveEditor));
        RefreshToolbarSelection();
        ResetDesignerViewForDraft();
        RefreshPreview();
        if (value is null && Screen is SuiteScreen.Outline or SuiteScreen.EditTest or SuiteScreen.Scope or SuiteScreen.Preview or SuiteScreen.InputPages)
        {
            // The draft is gone (deleted, or the selection moved to a published version): there is nothing left to show on a draft screen.
            if (EditSource != SuiteEditSource.Library) ApplyScreen(SuiteScreen.Versions);
        }
        RefreshPending();
    }

    /// <summary>A list reload restored the selection once: the draft, subject, breadcrumbs and preview follow once, not once per step.</summary>
    private void OnListReloaded(object? sender, EventArgs e)
    {
        List.SubjectName = List.SelectedSuite?.Name;
        LoadDraft();
        RefreshBreadcrumbs();
        RefreshPreview(usedBy: true);
    }

    /// <summary>
    /// A list load failed (for example the reload after Publish, Delete Draft or New Draft From...): the open draft may no longer be a draft,
    /// and its edits would have nowhere to go, so the editor closes. A database error counts as still open (<see cref="IsOpenDraft"/>).
    /// </summary>
    private void OnListLoadingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LoadState.HasError) && List.Loading.HasError && Draft is { } open && !IsOpenDraft(open.VersionId)) CloseDraft();
    }

    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (List.IsReloading) return; // OnListReloaded runs the cascade once, when the reload is done
        if (e.PropertyName == nameof(SuiteListViewModel.SelectedVersion)) LoadDraft();
        if (e.PropertyName == nameof(SuiteListViewModel.SelectedSuite)) List.SubjectName = List.SelectedSuite?.Name;
        if (e.PropertyName is nameof(SuiteListViewModel.SelectedVersion) or nameof(SuiteListViewModel.SelectedSuite))
        {
            RefreshBreadcrumbs();
            RefreshPreview(usedBy: e.PropertyName == nameof(SuiteListViewModel.SelectedSuite));
        }
    }

    private void LoadDraft()
    {
        if (Draft is { } gone && List.SelectedVersion?.Version.Id != gone.VersionId && !IsOpenDraft(gone.VersionId))
        {
            // The draft was deleted (Delete Draft, New Draft From... over it) or is no longer a draft: its edits have nowhere to go.
            CloseDraft();
        }
        if (Draft is { } open && List.SelectedVersion?.Version.Id != open.VersionId && !open.Flush())
        {
            // The save was refused: keep the open draft (its SaveError says why) and put the selection back.
            var back = List.Versions.FirstOrDefault(v => v.Version.Id == open.VersionId);
            if (back is not null)
            {
                List.PropertyChanged -= OnListChanged;
                List.SelectedVersion = back;
                List.PropertyChanged += OnListChanged;
            }
            return;
        }
        if (List.SelectedVersion is not { State: SuiteStates.Draft } row)
        {
            Loading.Forget(OpenDraftWhat);
            CloseDraft();
            return;
        }
        if (Draft?.VersionId == row.Version.Id) return;
        // The open draft (another one) was saved above; close it before the read so a failed read leaves no editor of the wrong draft.
        if (Draft is not null) CloseDraft();
        var version = row.Version;
        _ = Loading.Run(OpenDraftWhat, () => ReadDraft(version), read => OpenDraft(version, read));
    }

    private const string OpenDraftWhat = "the draft";

    private sealed record DraftRead(SuiteVersion? Current, SuiteVersion? BasedOn, List<SuiteVersion> History);

    /// <summary>The reads that open a draft: what it is based on and the suite's earlier versions (their definitions are its history).</summary>
    private static DraftRead ReadDraft(SuiteVersion version)
    {
        // The draft itself is read again: the list row holds the definition as of the last list read, and the editor has saved since.
        var current = SuiteManager.GetVersion(version.Id);
        return new(current, SuiteManager.GetVersion(current?.BasedOnVersionId),
            SuiteManager.GetVersions(version.SuiteId).Where(v => v.State != SuiteStates.Draft).ToList());
    }

    /// <summary>Builds the editor of a draft from what was read, then shows it; if anything fails nothing stays half built.</summary>
    private void OpenDraft(SuiteVersion version, DraftRead read)
    {
        if (List.SelectedVersion?.Version.Id != version.Id || Draft?.VersionId == version.Id) return; // the selection moved on, or it is open already
        if (read.Current is not { State: SuiteStates.Draft } current)
        {
            // Published, retired or deleted since the list was read: there is no draft to open.
            List.Message = "That draft is no longer open for editing. The list was refreshed.";
            List.Reload();
            return;
        }
        var definition = SuiteDefinition.FromJson(current.Definition);
        var basedOn = read.BasedOn is { } b ? SuiteDefinition.FromJson(b.Definition) : null;
        var history = read.History.Select(v => SuiteDefinition.FromJson(v.Definition)).ToList();
        var draft = new SuiteDraftViewModel(version.Id, definition, basedOn, history)
        {
            DialogProvider = () => Dialog,
            DraftNumber = (read.History.Max(v => v.VersionNumber) ?? 0) + 1,
            BasedOnNumber = read.BasedOn?.VersionNumber,
            MadeOnOpen = _draftMadeOnOpen == version.Id,
            SavedAt = current.ModifiedDate?.ToLocalTime()
        };
        draft.DefinitionReplaced += (_, _) =>
        {
            if (!ReferenceEquals(Draft, draft)) return;
            Scope = NewScope(draft);
            RebuildInputPages(draft);
            RehookEditors();
        };
        var shown = false;
        try
        {
            Draft?.Stop();
            Draft = draft;
            Scope = NewScope(draft);
            RebuildInputPages(draft);
            RehookEditors();
            draft.ShowsSamples = Screen == SuiteScreen.Outline;
            shown = true;
        }
        finally
        {
            if (!shown) CloseDraft();
        }
    }

    /// <summary>True when the suite version still exists and is a draft (a database error counts as still open, so the save is attempted and reports it).</summary>
    private bool IsOpenDraft(int versionId)
    {
        try
        {
            return SuiteManager.GetVersion(versionId) is { State: SuiteStates.Draft };
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Olympus_2.Services.LogService.Warn("Could not check whether the open draft still exists.", e);
            return true;
        }
    }

    /// <summary>
    /// The override layer editor on the draft's current definition (an edit in it counts as a structure edit for Undo). Only an
    /// administrator may edit in it. The tint by origin shows in the Scope tab's own list of the layer's resolved suite; the
    /// Draft tab's outline stays the base suite and is never tinted.
    /// </summary>
    private ScopeViewModel NewScope(SuiteDraftViewModel draft)
    {
        var modality = ModalityOf(draft);
        return new(draft.Definition, () => draft.MarkEdited(null), GlobalConfig.currentUser is not { } user || user.IsAdministrator,
            () => MakeModelChoices.ForModality(modality), onSaved => OpenReferenceModelEditor(modality, onSaved), modality, () => draft.EditCount);
    }

    /// <summary>Opens the Resources reference model editor as a dialog on this page; <paramref name="saved"/> runs after it saves.</summary>
    private void OpenReferenceModelEditor(string? modality, Action saved)
    {
        var group = ModalityGroup.ForModality(modality)?.Name;
        if (group is null) return;
        var editor = new ReferenceModelEditorViewModel(Dialog, group, null);
        Dialog.CreateDialog(editor).Dismissible().WithSuccessCallback(_ => { if (editor.Result is not null) saved(); }).Show();
    }

    /// <summary>Stops the open draft's autosave and clears the draft and its layer editor.</summary>
    private void CloseDraft()
    {
        Draft?.Stop();
        Draft = null;
        Scope = null;
        RebuildInputPages(null);
        RehookEditors();
    }

    /// <summary>Asks a confirmation question in a dialog; the confirm button is labelled with the action; true when the user confirmed.</summary>
    private Task<bool> ConfirmAsync(string text, string confirmLabel)
    {
        var done = new TaskCompletionSource<bool>();
        Dialog.CreateDialog("Test Suites", text)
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

    /// <summary>
    /// Suggest From Pattern…: opens the pattern dialog on the open draft; the test it creates is added after the selected test (or
    /// at the end of its section) and selected in the editor.
    /// </summary>
    [RelayCommand]
    public void SuggestFromPattern()
    {
        if (Draft is not { } draft) return;
        var sections = draft.Definition.Tests.Select(t => t.Section).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).ToList();
        var ids = draft.Definition.Tests.SelectMany(t => (t.PreviousIds ?? new List<string>()).Prepend(t.Id)).ToList();
        var dialog = new NewTestPatternViewModel(Dialog, sections, ids, test => AddSuggestedTest(draft, test));
        PatternDialog = dialog;
        Dialog.CreateDialog(dialog).Dismissible().Show();
    }

    /// <summary>
    /// Adds a test made by the pattern dialog to the draft in its section (after the selected test when that is in the same section,
    /// else after the section's last test, else at the end), selects it in the outline and the editor and marks the draft changed.
    /// </summary>
    /// <param name="draft">The open draft.</param>
    /// <param name="test">The new suite test.</param>
    public void AddSuggestedTest(SuiteDraftViewModel draft, SuiteTest test)
    {
        test.Section = test.Section.TextOr("General");
        var tests = draft.Definition.Tests;
        var selected = draft.SelectedTest is { } current ? tests.IndexOf(current) : -1;
        int at;
        if (selected >= 0 && string.Equals(tests[selected].Section, test.Section, StringComparison.Ordinal)) at = selected + 1;
        else
        {
            var last = tests.FindLastIndex(t => string.Equals(t.Section, test.Section, StringComparison.Ordinal));
            at = last < 0 ? tests.Count : last + 1;
        }
        tests.Insert(at, test);
        draft.Tests.Insert(Math.Min(at, draft.Tests.Count), test);
        if (draft.Outline.Filter.Length > 0) draft.Outline.Filter = string.Empty;
        draft.Outline.Rebuild();
        draft.Outline.SelectedTest = test;
        draft.MarkChanged();
    }

    /// <summary>Save To Library: copies the selected test of the open draft into the test library and says so in the suite list's message.</summary>
    [RelayCommand]
    public void SaveSelectedToLibrary()
    {
        if (!CanSaveSelectedToLibrary || Draft is not { SelectedTest: { } test } draft) return;
        // SUI.09: every test of a multi-selection, else the one selected test.
        var tests = draft.Outline.HasManySelected ? draft.Outline.SelectedTests.ToList() : new List<SuiteTest> { test };
        var modality = ModalityOf(draft);
        var saved = tests.Count(t => Library.SaveToLibrary(t, modality, draft.Definition) is not null);
        List.Message = tests.Count == 1 ? Library.Notice : $"Saved {saved.Plural("test")} to the library." + (saved < tests.Count ? " " + Library.Notice : string.Empty);
    }

    /// <summary>The modality of the draft's suite, or null when it cannot be read.</summary>
    private string? ModalityOf(SuiteDraftViewModel draft)
    {
        try
        {
            var version = SuiteManager.GetVersion(draft.VersionId);
            return version == null ? null : SuiteManager.GetSuites().FirstOrDefault(s => s.Id == version.SuiteId)?.Modality;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the modality of the open draft.", e);
            return null;
        }
    }
}
