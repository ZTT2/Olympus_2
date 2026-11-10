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

    private readonly SuiteManager _suiteManager;

    /// <summary>Hosts the confirmation and Publish dialogs.</summary>
    [ObservableProperty] private DialogManager _dialog;

    /// <summary>The suite list and suite version list.</summary>
    [ObservableProperty] private SuiteListViewModel _list;

    /// <summary>The Releases tab's content.</summary>
    [ObservableProperty] private ReleasesViewModel _releases;

    /// <summary>The editor of the selected draft suite version, or null when the selection is not a draft.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDraft))] private SuiteDraftViewModel? _draft;

    /// <summary>The override layer editor of the selected draft, or null.</summary>
    [ObservableProperty] private ScopeViewModel? _scope;

    /// <summary>The full-page step shown; <see cref="SuiteScreen.SuiteList"/> is the suite list with its page tabs.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSuiteListScreen), nameof(IsVersionsScreen), nameof(IsHomeScreen), nameof(IsOutlineScreen), nameof(IsEditTestScreen), nameof(IsScopeScreen), nameof(IsPreviewScreen), nameof(IsPublishScreen))]
    private SuiteScreen _screen = SuiteScreen.SuiteList;

    /// <summary>The screen the Edit Test screen returns to.</summary>
    [ObservableProperty] private SuiteScreen? _previousScreen;

    /// <summary>The selected page tab (bound to the page tabs' selected index).</summary>
    [ObservableProperty] private int _pageTab;

    /// <summary>Where the test on the Edit Test screen lives: the suite draft, an override layer or the test library.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsLibraryEdit), nameof(ShowSuiteLinks))] private SuiteEditSource _editSource = SuiteEditSource.Suite;

    /// <summary>True when the Edit Test screen edits a library test.</summary>
    public bool IsLibraryEdit => EditSource == SuiteEditSource.Library;

    /// <summary>True when the suite links show (Preview This Test, the Tests and Outline crumb, previous and next, the position text).</summary>
    public bool ShowSuiteLinks => EditSource != SuiteEditSource.Library;

    /// <summary>True while the suite list screen is shown.</summary>
    public bool IsSuiteListScreen => Screen == SuiteScreen.SuiteList;

    /// <summary>True while the Versions screen is shown.</summary>
    public bool IsVersionsScreen => Screen == SuiteScreen.Versions;

    /// <summary>True while the suite home is shown.</summary>
    public bool IsHomeScreen => Screen == SuiteScreen.Home;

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

    /// <summary>The suite home for the open draft; null until task 5.4 builds it.</summary>
    [ObservableProperty] private SuiteHomeViewModel? _home;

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
        RefreshBreadcrumbs();
    }

    partial void OnScreenChanged(SuiteScreen value) => RefreshBreadcrumbs();

    partial void OnEditingLayerNameChanged(string? value) => RefreshBreadcrumbs();

    partial void OnScopeChanging(ScopeViewModel? oldValue, ScopeViewModel? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= OnEditorSourceChanged;
        if (newValue is not null) newValue.PropertyChanged += OnEditorSourceChanged;
    }

    partial void OnScopeChanged(ScopeViewModel? value) => OnPropertyChanged(nameof(ActiveEditor));

    partial void OnDraftChanging(SuiteDraftViewModel? oldValue, SuiteDraftViewModel? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= OnDraftPropertyChanged;
        if (newValue is not null) newValue.PropertyChanged += OnDraftPropertyChanged;
    }

    private void OnEditorSourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Editor") OnPropertyChanged(nameof(ActiveEditor));
    }

    private void OnDraftPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SuiteDraftViewModel.Editor)) OnPropertyChanged(nameof(ActiveEditor));
        else if (e.PropertyName == nameof(SuiteDraftViewModel.CanUndo)) RefreshPending();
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

    /// <summary>Creates the page on the real managers.</summary>
    public TestSuitesViewModel() : this(new SuiteManager(), new ReleaseManager())
    {
    }

    /// <summary>Creates the page on the given managers.</summary>
    public TestSuitesViewModel(SuiteManager suites, ReleaseManager releases)
    {
        _suiteManager = suites;
        _dialog = new DialogManager();
        _dialog.Register<PublishSuiteView, PublishSuiteViewModel>();
        _dialog.Register<NewTestPatternView, NewTestPatternViewModel>();
        _dialog.Register<FormulaDialogView, FormulaDialogViewModel>();
        _dialog.Register<LeaveScreenView, LeaveScreenViewModel>();
        _list =new SuiteListViewModel(suites) { Confirm = ConfirmAsync };
        _releases = new ReleasesViewModel(releases, suites);
        _list.PropertyChanged += OnListChanged;
        _list.BackCommand = BackToListCommand;
        _list.SubjectName = _list.SelectedSuite?.Name;
        Library = new LibraryViewModel { CurrentDraft = () => Draft };
        Library.PropertyChanged += OnLibraryPropertyChanged;
        _home = new SuiteHomeViewModel { Navigate = ShowScreenAsync };
        RefreshBreadcrumbs();
        _openPage = new WeakReference<TestSuitesViewModel>(this);
        LoadDraft();
    }

    /// <summary>True when a draft suite version is open in the editor.</summary>
    public bool HasDraft => Draft is not null;

    /// <summary>Saves the open draft, stops its autosave and lets go of the page; called when the user leaves the page.</summary>
    public void Dispose()
    {
        List.PropertyChanged -= OnListChanged;
        Library.PropertyChanged -= OnLibraryPropertyChanged;
        // Pending edits are saved, not prompted for: a dialog cannot be relied on while the page is being disposed.
        if (Draft is { } draft)
        {
            // There is no unsaved-changes prompt (the draft is not live), so a refused save must not be silent: keep a copy and say so.
            if (!draft.Flush()) ReportUnsavedEdits(draft, notify: true);
        }
        Library.Dispose();
        Draft?.Stop();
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
        RefreshHome();
        if (value is null && Screen is SuiteScreen.Home or SuiteScreen.Outline or SuiteScreen.EditTest or SuiteScreen.Scope or SuiteScreen.Preview or SuiteScreen.InputPages)
        {
            // The draft is gone (deleted, or the selection moved to a published version): there is nothing left to show on a draft screen.
            if (EditSource != SuiteEditSource.Library) ApplyScreen(SuiteScreen.Versions);
        }
        RefreshPending();
    }

    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SuiteListViewModel.SelectedVersion)) LoadDraft();
        if (e.PropertyName == nameof(SuiteListViewModel.SelectedSuite)) List.SubjectName = List.SelectedSuite?.Name;
        if (e.PropertyName is nameof(SuiteListViewModel.SelectedVersion) or nameof(SuiteListViewModel.SelectedSuite)) RefreshBreadcrumbs();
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
            CloseDraft();
            return;
        }
        if (Draft?.VersionId == row.Version.Id) return;
        var definition = SuiteDefinition.FromJson(row.Version.Definition);
        var basedOn = _suiteManager.GetVersion(row.Version.BasedOnVersionId) is { } b ? SuiteDefinition.FromJson(b.Definition) : null;
        var history = _suiteManager.GetVersions(row.Version.SuiteId).Where(v => v.State != SuiteStates.Draft)
            .Select(v => SuiteDefinition.FromJson(v.Definition)).ToList();
        var draft = new SuiteDraftViewModel(_suiteManager, row.Version.Id, definition, basedOn, history) { DialogProvider = () => Dialog };
        draft.DefinitionReplaced += (_, _) =>
        {
            if (ReferenceEquals(Draft, draft)) Scope = NewScope(draft);
        };
        Draft?.Stop();
        Draft = draft;
        Scope = NewScope(draft);
    }

    /// <summary>True when the suite version still exists and is a draft (a database error counts as still open, so the save is attempted and reports it).</summary>
    private bool IsOpenDraft(int versionId)
    {
        try
        {
            return _suiteManager.GetVersion(versionId) is { State: SuiteStates.Draft };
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
    private ScopeViewModel NewScope(SuiteDraftViewModel draft) =>
        new(draft.Definition, () => draft.MarkEdited(null), GlobalConfig.currentUser is not { } user || user.IsAdministrator);

    /// <summary>Stops the open draft's autosave and clears the draft and its layer editor.</summary>
    private void CloseDraft()
    {
        Draft?.Stop();
        Draft = null;
        Scope = null;
    }

    /// <summary>Asks a yes/no question in a dialog; true when the user chose Yes.</summary>
    private Task<bool> ConfirmAsync(string text)
    {
        var done = new TaskCompletionSource<bool>();
        Dialog.CreateDialog("Test Suites", text)
            .WithPrimaryButton("Yes", () =>
            {
                Dialog.Close(true);
                done.TrySetResult(true);
            })
            .WithCancelButton("No", () =>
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
        var ids = draft.Definition.Tests.Select(t => t.Id).ToList();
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
        test.Section = string.IsNullOrWhiteSpace(test.Section) ? "General" : test.Section.Trim();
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
        if (Draft is not { SelectedTest: { } test } draft) return;
        Library.SaveToLibrary(test, ModalityOf(draft));
        List.Message = Library.Notice;
    }

    /// <summary>The modality of the draft's suite, or null when it cannot be read.</summary>
    private string? ModalityOf(SuiteDraftViewModel draft)
    {
        try
        {
            var version = _suiteManager.GetVersion(draft.VersionId);
            return version == null ? null : _suiteManager.GetSuites().FirstOrDefault(s => s.Id == version.SuiteId)?.Modality;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the modality of the open draft.", e);
            return null;
        }
    }

    // ------------------------------------------------------------------ Screens, breadcrumbs and the leave check

    private static bool IsEditingScreen(SuiteScreen screen) => screen is SuiteScreen.Outline or SuiteScreen.EditTest or SuiteScreen.Scope;

    private static bool NeedsDraft(SuiteScreen screen) =>
        screen is SuiteScreen.Home or SuiteScreen.Outline or SuiteScreen.EditTest or SuiteScreen.Scope or SuiteScreen.Preview or SuiteScreen.InputPages or SuiteScreen.Publish;

    private static string ScreenTitle(SuiteScreen screen) => screen switch
    {
        SuiteScreen.Outline => "Tests & Outline",
        SuiteScreen.EditTest => "Edit Test",
        SuiteScreen.Scope => "Scope",
        SuiteScreen.Preview => "Preview & Try",
        SuiteScreen.InputPages => "Input Pages",
        SuiteScreen.Publish => "Publish",
        SuiteScreen.Home => "Home",
        SuiteScreen.Versions => "Versions",
        _ => "Test Suites"
    };

    /// <summary>True when the screen shown is an editing screen with edits that were not saved explicitly (autosave does not count).</summary>
    private bool ComputePending()
    {
        if (!IsEditingScreen(Screen)) return false;
        return EditSource == SuiteEditSource.Library ? Library.HasPendingEdits : Draft?.HasPendingEdits ?? false;
    }

    private void RefreshPending() => PendingEdits = ComputePending();

    /// <summary>Refreshes the suite home's card summaries from the open draft.</summary>
    private void RefreshHome()
    {
        if (Home is not { } home) return;
        if (Draft is not { } draft)
        {
            home.Update(0, 0, 0, 0, 0);
            return;
        }
        var tests = draft.Definition.Tests;
        var groups = tests.Select(t => string.IsNullOrWhiteSpace(t.Section) ? "General" : t.Section).Distinct(StringComparer.Ordinal).Count();
        home.Update(tests.Count, groups, draft.Definition.Overrides.Count, draft.ErrorCount, draft.Problems.Count(p => p.Severity == ProblemSeverity.Warning));
    }

    /// <summary>
    /// Recomputes <see cref="Breadcrumbs"/>. Every crumb but the last opens a screen (<c>Target</c>) or a page tab (<c>PageTab</c>); the last one,
    /// the current screen, has both null.
    /// </summary>
    private void RefreshBreadcrumbs()
    {
        var root = new BreadcrumbItem("Test Suites", SuiteScreen.SuiteList, null);
        var trail = new List<BreadcrumbItem>();
        var suite = List.SelectedSuite?.Name is { Length: > 0 } name ? name : "Suite";
        var draftName = suite + " Draft";
        string last;
        if (Screen == SuiteScreen.SuiteList)
        {
            last = "Test Suites";
        }
        else if (Screen == SuiteScreen.EditTest && EditSource == SuiteEditSource.Library)
        {
            trail.Add(root);
            trail.Add(new BreadcrumbItem("Test Library", null, 2));
            last = Library.Selected?.Name is { Length: > 0 } libraryName ? libraryName : "Test";
        }
        else if (Screen == SuiteScreen.Versions)
        {
            trail.Add(root);
            last = suite;
        }
        else if (Screen == SuiteScreen.Home)
        {
            trail.Add(root);
            last = draftName;
        }
        else
        {
            trail.Add(root);
            trail.Add(new BreadcrumbItem(draftName, SuiteScreen.Home, null));
            if (Screen == SuiteScreen.EditTest && EditSource == SuiteEditSource.Layer)
            {
                trail.Add(new BreadcrumbItem("Scope", SuiteScreen.Scope, null));
                last = $"Edit Test ({EditingLayerName})";
            }
            else if (Screen == SuiteScreen.EditTest)
            {
                trail.Add(new BreadcrumbItem("Tests & Outline", SuiteScreen.Outline, null));
                last = "Edit Test";
            }
            else
            {
                last = ScreenTitle(Screen);
            }
        }
        trail.Add(new BreadcrumbItem(last, null, null));
        Breadcrumbs = trail;
    }

    private Task<LeaveChoice> AskLeaveAsync()
    {
        var prompt = $"Save your changes on the {ScreenTitle(Screen)} screen before leaving?";
        if (LeaveChooser is { } chooser) return chooser(prompt);
        var done = new TaskCompletionSource<LeaveChoice>();
        LeaveScreenViewModel? dialog = null;
        dialog = new LeaveScreenViewModel(prompt, choice =>
        {
            done.TrySetResult(choice);
            try { Dialog.Close(dialog!, new CloseDialogOptions { Success = choice != LeaveChoice.Stay }); }
            catch (InvalidOperationException) { /* The dialog was never shown (no host window): the choice is already given. */ }
        });
        LeaveDialog = dialog;
        Dialog.CreateDialog(dialog)
            .Dismissible()
            .WithCancelCallback(() => done.TrySetResult(LeaveChoice.Stay))
            .Show();
        return done.Task;
    }

    /// <summary>Explicit save of the editor the screen shows (Save Test, Ctrl+S, the leave prompt's Save): saves, then takes a new baseline.</summary>
    private bool SaveActive()
    {
        bool saved;
        if (EditSource == SuiteEditSource.Library) saved = Library.SaveEditor();
        else if (Draft is { } draft)
        {
            saved = draft.Flush();
            if (saved) draft.MarkEditBaseline();
        }
        else saved = true;
        RefreshPending();
        return saved;
    }

    private bool DiscardActive()
    {
        var restored = EditSource == SuiteEditSource.Library ? Library.DiscardEditor() : Draft?.DiscardToBaseline() ?? true;
        RefreshPending();
        return restored;
    }

    /// <summary>
    /// The leave check, then the move: with edits pending on an editing screen it asks Save, Discard or Stay (no edits, no prompt).
    /// <paramref name="enter"/> prepares the target (selects the test, sets the edit source) after the check and may refuse by returning false.
    /// Returns true when the screen changed.
    /// </summary>
    private async Task<bool> RequestScreenAsync(SuiteScreen target, Func<bool>? enter = null, int? pageTab = null, bool library = false)
    {
        if (ComputePending())
        {
            var choice = await AskLeaveAsync();
            if (choice == LeaveChoice.Stay) return false;
            if (choice == LeaveChoice.Save ? !SaveActive() : !DiscardActive()) return false;
        }
        if (Screen == SuiteScreen.Publish && target != SuiteScreen.Publish && Publishing?.PublishedVersionNumber is not null)
        {
            // Published while the screen was open: the draft is gone, so only the lists remain.
            FinishPublish();
            if (NeedsDraft(target)) target = SuiteScreen.SuiteList;
            enter = null;
        }
        else if (NeedsDraft(target) && Draft is null && !library) return false;
        if (enter is not null && !enter()) return false;
        ApplyScreen(target);
        if (pageTab is { } tab) PageTab = tab;
        return true;
    }

    /// <summary>Shows a screen with no leave check, resets what only an edit screen uses and takes the baseline of an editing screen.</summary>
    private void ApplyScreen(SuiteScreen target)
    {
        if (target is not (SuiteScreen.EditTest or SuiteScreen.Preview))
        {
            EditSource = SuiteEditSource.Suite;
            EditingLayerName = null;
        }
        Screen = target;
        if (target == SuiteScreen.Home) RefreshHome();
        if (IsEditingScreen(target))
        {
            if (EditSource == SuiteEditSource.Library) Library.MarkEditBaseline();
            else Draft?.MarkEditBaseline();
        }
        RefreshBreadcrumbs();
        RefreshPending();
    }

    /// <summary>Saves the editor that the current screen shows (explicit Save, Ctrl+S); the baseline is taken again.</summary>
    [RelayCommand]
    private void ActiveSave() => SaveActive();

    /// <summary>Opens a screen through the leave check.</summary>
    [RelayCommand]
    private async Task ShowScreenAsync(SuiteScreen screen)
    {
        switch (screen)
        {
            case SuiteScreen.Publish:
                await PublishAsync();
                break;
            case SuiteScreen.Versions:
                if (List.SelectedSuite is not null) await RequestScreenAsync(screen);
                break;
            case SuiteScreen.InputPages:
                if (Home?.InputPagesAvailable == true) await RequestScreenAsync(screen);
                break;
            case SuiteScreen.Preview:
                await RequestScreenAsync(screen, () =>
                {
                    PreviousScreen = Screen;
                    return true;
                });
                break;
            case SuiteScreen.EditTest:
                if (Draft?.SelectedTest is { } selected) await OpenTestAsync(selected);
                break;
            default:
                await RequestScreenAsync(screen);
                break;
        }
    }

    /// <summary>Open on the suite list: the selected suite's home when it has a draft, else its Versions screen.</summary>
    [RelayCommand]
    private async Task OpenSuiteAsync()
    {
        if (List.SelectedSuite is null) return;
        var draftRow = List.Versions.FirstOrDefault(v => v.State == SuiteStates.Draft);
        await RequestScreenAsync(draftRow is null ? SuiteScreen.Versions : SuiteScreen.Home, () =>
        {
            if (draftRow is null) return true;
            if (!ReferenceEquals(List.SelectedVersion, draftRow)) List.SelectedVersion = draftRow;
            return Draft?.VersionId == draftRow.Version.Id;
        });
    }

    /// <summary>Back To Suite: returns to the suite home through the leave check.</summary>
    [RelayCommand]
    private Task BackToSuiteAsync() => RequestScreenAsync(SuiteScreen.Home);

    /// <summary>Back To Suite List: returns to the suite list through the leave check.</summary>
    [RelayCommand]
    private Task BackToListAsync() => RequestScreenAsync(SuiteScreen.SuiteList);

    /// <summary>Back: returns to <see cref="PreviousScreen"/> (the Test Library tab for a library test) through the leave check.</summary>
    [RelayCommand]
    private Task GoBackAsync()
    {
        if (IsLibraryEdit) return BackToLibraryAsync();
        return RequestScreenAsync(PreviousScreen ?? (Draft is null ? SuiteScreen.SuiteList : SuiteScreen.Home));
    }

    /// <summary>Opens the screen or page tab of a breadcrumb through the leave check.</summary>
    [RelayCommand]
    private Task NavigateToCrumbAsync(BreadcrumbItem crumb)
    {
        if (crumb.PageTab is not null) return BackToLibraryAsync();
        return crumb.Target is { } target ? ShowScreenAsync(target) : Task.CompletedTask;
    }

    /// <summary>Opens a test of the draft on the Edit Test screen through the leave check.</summary>
    [RelayCommand]
    private async Task OpenTestAsync(SuiteTest test)
    {
        if (Draft is null) return;
        var id = test.Id;
        await RequestScreenAsync(SuiteScreen.EditTest, () =>
        {
            // After Discard the definition was rebuilt, so the test is found again by its id.
            if (Draft is not { } draft || draft.Definition.Find(id) is not { } found) return false;
            if (!ReferenceEquals(draft.SelectedTest, found)) draft.SelectedTest = found;
            EditSource = SuiteEditSource.Suite;
            EditingLayerName = null;
            if (Screen is not (SuiteScreen.EditTest or SuiteScreen.Preview)) PreviousScreen = Screen;
            return true;
        });
    }

    private async Task MoveTestAsync(int delta)
    {
        if (Draft is not { SelectedTest: { } current } draft || EditSource != SuiteEditSource.Suite || Screen != SuiteScreen.EditTest) return;
        var order = draft.OutlineOrder().ToList();
        var to = order.IndexOf(current) + delta;
        if (to < 0 || to >= order.Count) return;
        await OpenTestAsync(order[to]);
    }

    /// <summary>Goes to the previous test in outline order through the leave check.</summary>
    [RelayCommand]
    private Task PreviousTestAsync() => MoveTestAsync(-1);

    /// <summary>Goes to the next test in outline order through the leave check.</summary>
    [RelayCommand]
    private Task NextTestAsync() => MoveTestAsync(1);

    /// <summary>Preview This Test: opens the Preview screen for the test being edited; Back returns to the Edit Test screen.</summary>
    [RelayCommand]
    private async Task PreviewThisTestAsync()
    {
        if (Screen != SuiteScreen.EditTest || !ShowSuiteLinks) return;
        await RequestScreenAsync(SuiteScreen.Preview, () =>
        {
            PreviousScreen = SuiteScreen.EditTest;
            return true;
        });
    }

    /// <summary>Edit In Layer: opens the selected layer test on the Edit Test screen through the leave check.</summary>
    [RelayCommand]
    private async Task EditLayerTestAsync()
    {
        if (Scope is not { SelectedLayer: { } layer, SelectedTest: { } selected, Editor: not null } scope) return;
        var layerIndex = scope.Layers.IndexOf(layer);
        var testId = selected.Test.Id;
        var layerName = string.IsNullOrWhiteSpace(layer.Model) ? layer.Make : $"{layer.Make} {layer.Model}";
        await RequestScreenAsync(SuiteScreen.EditTest, () =>
        {
            // After Discard the scope editor was rebuilt, so the layer and test are selected again.
            if (Scope is not { } current || layerIndex < 0 || layerIndex >= current.Layers.Count) return false;
            if (!ReferenceEquals(current.SelectedLayer, current.Layers[layerIndex])) current.SelectedLayer = current.Layers[layerIndex];
            if (current.Tests.FirstOrDefault(t => t.Test.Id == testId) is not { } resolved) return false;
            if (!ReferenceEquals(current.SelectedTest, resolved)) current.SelectedTest = resolved;
            if (current.Editor is null) return false;
            EditSource = SuiteEditSource.Layer;
            EditingLayerName = layerName;
            PreviousScreen = SuiteScreen.Scope;
            return true;
        });
    }

    /// <summary>Edit Test on the Test Library tab: opens a library entry on the Edit Test screen.</summary>
    [RelayCommand]
    private async Task EditLibraryTestAsync(LibraryEntry entry)
    {
        await RequestScreenAsync(SuiteScreen.EditTest, () =>
        {
            if (!ReferenceEquals(Library.Selected, entry)) Library.Selected = entry;
            if (!ReferenceEquals(Library.Selected, entry) || Library.Editor is null) return false;
            EditSource = SuiteEditSource.Library;
            EditingLayerName = null;
            PreviousScreen ??= SuiteScreen.SuiteList;
            return true;
        }, pageTab: 2, library: true);
    }

    /// <summary>Back To Test Library: returns to the Test Library tab through the leave check.</summary>
    [RelayCommand]
    private Task BackToLibraryAsync() => RequestScreenAsync(SuiteScreen.SuiteList, pageTab: 2);

    /// <summary>Publish: saves the open draft and shows the Publish screen (through the leave check); afterwards both tabs reload.</summary>
    [RelayCommand]
    private async Task PublishAsync()
    {
        if (Draft is null) return;
        await RequestScreenAsync(SuiteScreen.Publish, () =>
        {
            if (Draft is not { } draft || !draft.Flush()) return false;
            try
            {
                Publishing = new PublishSuiteViewModel(OnPublishClosed, draft.VersionId, _suiteManager);
            }
            catch (SuiteLifecycleException e)
            {
                List.Message = e.Message;
                return false;
            }
            return true;
        });
    }

    /// <summary>Cancel or Close on the Publish screen: after a publish both tabs reload, else the screen goes back to the suite home.</summary>
    private void OnPublishClosed(bool published)
    {
        if (published) FinishPublish();
        else
        {
            Publishing = null;
            ApplyScreen(Draft is null ? SuiteScreen.SuiteList : SuiteScreen.Home);
        }
    }

    private void FinishPublish()
    {
        if (Publishing?.PublishedVersionNumber is not { } number) return;
        List.Message = $"Published as version {number}.";
        Publishing = null;
        CloseDraft();
        List.Reload();
        Releases.Refresh();
        ApplyScreen(SuiteScreen.SuiteList);
    }
}
