using System;
using System.ComponentModel;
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

    /// <summary>The Test Library tab's content.</summary>
    public LibraryViewModel Library { get; }

    /// <summary>The Suggest From Pattern dialog that was opened last (null before the first); kept so tests can reach it.</summary>
    public NewTestPatternViewModel? PatternDialog { get; private set; }

    private Dictionary<string, string>? _appliedOrigins;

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
        _list =new SuiteListViewModel(suites) { Confirm = ConfirmAsync };
        _releases = new ReleasesViewModel(releases, suites);
        _list.PropertyChanged += OnListChanged;
        Library = new LibraryViewModel { CurrentDraft = () => Draft };
        _openPage = new WeakReference<TestSuitesViewModel>(this);
        LoadDraft();
    }

    /// <summary>True when a draft suite version is open in the editor.</summary>
    public bool HasDraft => Draft is not null;

    /// <summary>Saves the open draft, stops its autosave and lets go of the page; called when the user leaves the page.</summary>
    public void Dispose()
    {
        List.PropertyChanged -= OnListChanged;
        Draft?.Flush();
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
        var draftSaved = page.Draft?.Flush() ?? true;
        var librarySaved = page.Library.Flush();
        return draftSaved && librarySaved;
    }

    partial void OnDraftChanged(SuiteDraftViewModel? value) => Library?.RefreshDraftState();

    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SuiteListViewModel.SelectedVersion)) LoadDraft();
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
    /// administrator may edit in it, and the draft's outline is tinted by the origin of each test of the selected layer.
    /// </summary>
    private ScopeViewModel NewScope(SuiteDraftViewModel draft)
    {
        var scope = new ScopeViewModel(draft.Definition, () => draft.MarkEdited(null), GlobalConfig.currentUser is not { } user || user.IsAdministrator);
        _appliedOrigins = null;
        scope.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ScopeViewModel.SelectedLayer) or nameof(ScopeViewModel.SelectedTest)) ApplyOrigins(draft, scope);
        };
        scope.Tests.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Replace) ApplyOrigins(draft, scope);
        };
        ApplyOrigins(draft, scope);
        return scope;
    }

    /// <summary>Tints the draft's outline by the origins of the scope's selected layer, or clears the tint when no layer is selected.</summary>
    private void ApplyOrigins(SuiteDraftViewModel draft, ScopeViewModel scope)
    {
        if (scope.SelectedLayer == null)
        {
            _appliedOrigins = null;
            draft.Outline.SetOrigins(null);
            return;
        }
        var origins = new Dictionary<string, string>(scope.OriginsById(), StringComparer.OrdinalIgnoreCase);
        if (_appliedOrigins != null && _appliedOrigins.Count == origins.Count && origins.All(o => _appliedOrigins.TryGetValue(o.Key, out var v) && v == o.Value)) return;
        _appliedOrigins = origins;
        draft.Outline.SetOrigins(origins);
    }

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

    /// <summary>Publish: saves the open draft and opens the Publish dialog; afterwards both tabs reload.</summary>
    [RelayCommand]
    private void Publish()
    {
        if (Draft is not { } draft) return;
        if (!draft.Flush()) return;
        PublishSuiteViewModel dialog;
        try
        {
            dialog = new PublishSuiteViewModel(Dialog, draft.VersionId, _suiteManager);
        }
        catch (SuiteLifecycleException e)
        {
            List.Message = e.Message;
            return;
        }
        var finished = false;
        void Finish()
        {
            // The dialog stays open after a publish (Add To Release…), so this runs whenever it ends: Close, Cancel, outside click or Escape.
            if (finished || dialog.PublishedVersionNumber is null) return;
            finished = true;
            List.Message = $"Published as version {dialog.PublishedVersionNumber}.";
            CloseDraft();
            List.Reload();
            Releases.Refresh();
        }
        Dialog.CreateDialog(dialog)
            .Dismissible()
            .WithSuccessCallback(_ => Finish())
            .WithCancelCallback(Finish)
            .Show();
    }
}
