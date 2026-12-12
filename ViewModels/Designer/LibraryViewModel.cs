using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Test Library tab of the Test Suites page: the suite tests an administrator saved for reuse (spec stage B section 8.4).
/// A test selected in the list is edited by the same test editor as a draft's test, on a copy; the edit is saved back to the
/// library a moment after the last change, when another entry is selected, and when the tab is left (<see cref="Dispose"/>).
/// <see cref="SaveToLibrary"/> copies a suite test in and <see cref="AddToSuite"/> copies a library test into the open draft;
/// both copies are independent of the original. Library changes are not audited, like draft edits.
/// </summary>
public sealed partial class LibraryViewModel : ViewModelBase, IDisposable
{
    /// <summary>The first choice of the modality filter: every entry.</summary>
    public const string AllModalities = "All modalities";

    /// <summary>How long after the last edit a changed library test is saved.</summary>
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IDraftTimer? _timer;
    private List<LibraryEntry> _all = new();
    private LibraryEntry? _editingEntry;
    private bool _dirty;
    private bool _rebuilding;
    private Action? _confirmAction;
    private Func<SuiteDraftViewModel?>? _currentDraft;

    /// <summary>Creates the tab; the delayed save runs on the timer the app registered for drafts (none in tests and headless runs).</summary>
    public LibraryViewModel() : this(SuiteDraftViewModel.TimerFactory?.Invoke())
    {
    }

    /// <summary>Creates the tab with the given timer for the delayed save of an edited library test; null saves only on <see cref="Flush"/>.</summary>
    /// <param name="timer">The timer, or null.</param>
    public LibraryViewModel(IDraftTimer? timer)
    {
        _timer = timer;
        if (_timer != null) _timer.Tick += OnTimerTick;
        AddToSuiteCommand = new RelayCommand(AddSelectedToSuite, () => CanAddToSuite);
        ModalityOptions = new[] { AllModalities }.Concat(Modalities.All).ToList();
        Refresh();
    }

    /// <summary>The library entries that match the filter, ordered by name.</summary>
    public ObservableCollection<LibraryEntry> Entries { get; } = new();

    /// <summary>The choices of the modality filter: "All modalities" and the canonical modalities.</summary>
    public IReadOnlyList<string> ModalityOptions { get; }

    /// <summary>The entry selected in the list.</summary>
    [ObservableProperty] private LibraryEntry? _selected;

    /// <summary>The test editor over a copy of the selected entry's test; null when no entry is selected.</summary>
    [ObservableProperty] private TestEditorViewModel? _editor;

    /// <summary>The form being replaced is disposed, so its timers stop and its picture bitmaps and reads are let go.</summary>
    partial void OnEditorChanging(TestEditorViewModel? oldValue, TestEditorViewModel? newValue) => oldValue?.Dispose();

    /// <summary>Text the entry name or its test id must contain (not case-sensitive); empty lists every entry.</summary>
    [ObservableProperty] private string _filterText = string.Empty;

    /// <summary>The modality filter: an entry shows when it has this modality or none. "All modalities" shows every entry.</summary>
    [ObservableProperty] private string _modalityFilter = AllModalities;

    /// <summary>Clear Filter (the no-match state's recovery action): empties the filter box and chooses All modalities.</summary>
    [RelayCommand]
    private void ClearFilter()
    {
        FilterText = string.Empty;
        ModalityFilter = AllModalities;
    }

    /// <summary>The new name typed for the selected entry (starts as its current name).</summary>
    [ObservableProperty] private string _renameText = string.Empty;

    /// <summary>The result of the last action, or the reason it was refused (for example "Saved 'CC test' to the library.").</summary>
    [ObservableProperty] private string _notice = string.Empty;

    /// <summary>The question waiting for a Yes or No (empty when none).</summary>
    [ObservableProperty] private string _confirmationText = string.Empty;

    /// <summary>True when the library has no tests at all (not merely none that match the filter).</summary>
    public bool IsLibraryEmpty => _all.Count == 0;

    /// <summary>True when the library has tests but the filter hides all of them.</summary>
    public bool HasNoMatches => _all.Count > 0 && Entries.Count == 0;

    /// <summary>True when an entry is selected.</summary>
    public bool HasSelection => Selected != null;

    /// <summary>True when the selected entry's test can be read, so it can be opened, renamed and added to a suite.</summary>
    public bool CanEditSelected => Selected is { IsUnreadable: false };

    /// <summary>True when the selected entry is the placeholder of a row that can't be read (A08-17): it can only be deleted.</summary>
    public bool IsSelectedUnreadable => Selected is { IsUnreadable: true };

    /// <summary>True when a question is waiting.</summary>
    public bool HasConfirmation => ConfirmationText.Length > 0;

    /// <summary>True when the selected entry's test was edited and not yet saved to the library.</summary>
    public bool HasUnsavedChanges => _dirty;

    /// <summary>
    /// Gives the draft that is open in the Suites tab, or null when none is open; the page sets it. Add To Suite… is enabled only
    /// while it returns a draft. Call <see cref="RefreshDraftState"/> after the open draft changed.
    /// </summary>
    public Func<SuiteDraftViewModel?>? CurrentDraft
    {
        get => _currentDraft;
        set
        {
            _currentDraft = value;
            RefreshDraftState();
        }
    }

    /// <summary>True when a draft is open to add a library test to.</summary>
    public bool HasDraft => _currentDraft?.Invoke() != null;

    /// <summary>True when a readable entry is selected and a draft is open.</summary>
    public bool CanAddToSuite => CanEditSelected && HasDraft;

    /// <summary>Add To Suite…: copies the selected entry into the open draft. Enabled only when an entry is selected and a draft is open.</summary>
    public IRelayCommand AddToSuiteCommand { get; }

    /// <summary>Tells the tab that the open draft was opened, closed or replaced, so <see cref="HasDraft"/> and the Add To Suite… button are current.</summary>
    public void RefreshDraftState()
    {
        OnPropertyChanged(nameof(HasDraft));
        OnPropertyChanged(nameof(CanAddToSuite));
        AddToSuiteCommand.NotifyCanExecuteChanged();
    }

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    partial void OnModalityFilterChanged(string value) => ApplyFilter();

    partial void OnConfirmationTextChanged(string value) => OnPropertyChanged(nameof(HasConfirmation));

    partial void OnSelectedChanged(LibraryEntry? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanEditSelected));
        OnPropertyChanged(nameof(IsSelectedUnreadable));
        RenameSelectedCommand.NotifyCanExecuteChanged();
        DeleteSelectedCommand.NotifyCanExecuteChanged();
        RefreshDraftState();
        if (!_rebuilding) SelectionChanged(value);
    }

    partial void OnRenameTextChanged(string value) => RenameSelectedCommand.NotifyCanExecuteChanged();

    /// <summary>Reloads the library from the database, keeping the selection where its entry still exists.</summary>
    [RelayCommand]
    public void Refresh()
    {
        if (!Flush())
        {
            WarnUnsaved();
            return;   // reloading would replace the editor and lose the edit that could not be saved
        }
        var keep = Selected?.Id;
        var loaded = new List<LibraryEntry>();
        if (Attempt(() => loaded = TestLibrary.List(), "The test library could not be read.") is { } error)
        {
            Notice = error;
            return;
        }
        _all = loaded;
        _editingEntry = null;
        Rebuild(keep);
        OnPropertyChanged(nameof(IsLibraryEmpty));
        OnPropertyChanged(nameof(HasNoMatches));
    }

    private void ApplyFilter()
    {
        if (_rebuilding) return;
        Rebuild(Selected?.Id);
    }

    /// <summary>Refills <see cref="Entries"/> from the loaded entries and the filters, then selects the entry with <paramref name="keepId"/> when it is still shown.</summary>
    private void Rebuild(int? keepId)
    {
        var text = FilterText.Trim();
        var wanted = ModalityFilter == AllModalities || string.IsNullOrWhiteSpace(ModalityFilter) ? null : ModalityFilter;
        var shown = _all.Where(e =>
            (wanted is null || e.Modality is null || string.Equals(e.Modality, wanted, StringComparison.OrdinalIgnoreCase)) &&
            (text.Length == 0 ||
             e.Name.Contains(text, StringComparison.OrdinalIgnoreCase) ||
             e.Test.Id.Contains(text, StringComparison.OrdinalIgnoreCase))).ToList();
        // An entry with an edit that could not be saved stays in the list, whatever the filter says, so the edit is not lost.
        if (_dirty && _editingEntry is { } unsaved && !shown.Contains(unsaved) && _all.Contains(unsaved)) shown.Add(unsaved);

        _rebuilding = true;
        try
        {
            Entries.Clear();
            foreach (var e in shown) Entries.Add(e);
        }
        finally
        {
            _rebuilding = false;
        }
        Selected = keepId is { } id ? shown.FirstOrDefault(e => e.Id == id) : null;
        SelectionChanged(Selected);
        OnPropertyChanged(nameof(HasNoMatches));
    }

    /// <summary>Saves what was edited in the old selection, then opens the new one in the editor.</summary>
    private void SelectionChanged(LibraryEntry? value)
    {
        if (ReferenceEquals(_editingEntry, value) && (value == null || Editor != null)) return;
        if (!Flush())
        {
            // The edit could not be saved: stay on its entry so it is not lost, and tell the user.
            WarnUnsaved();
            if (_editingEntry is { } staying && Entries.Contains(staying) && !ReferenceEquals(Selected, staying)) Selected = staying;
            return;
        }
        ClearConfirmation();
        _editingEntry = value;
        RenameText = value?.Name ?? string.Empty;
        // An unreadable entry has no test to edit: no editor, so Edit Test refuses it.
        Editor = value is null or { IsUnreadable: true }
            ? null
            : new TestEditorViewModel(Clone(value.Test), OnEditorChanged, null, new TestEditorContext { Modality = value.Modality }, SuiteDraftViewModel.TimerFactory?.Invoke());
        RenameSelectedCommand.NotifyCanExecuteChanged();
        DeleteSelectedCommand.NotifyCanExecuteChanged();
        RefreshDraftState();
    }

    private void OnEditorChanged()
    {
        _dirty = true;
        OnPropertyChanged(nameof(HasUnsavedChanges));
        _timer?.Start(SaveDelay);
    }

    private void OnTimerTick()
    {
        _timer?.Stop();
        Flush();
    }

    /// <summary>
    /// Saves the edited library test now when it has unsaved edits. Returns true when nothing is left unsaved; false when the save
    /// was refused (<see cref="Notice"/> says why and the edit stays in the editor).
    /// </summary>
    public bool Flush()
    {
        _timer?.Stop();
        if (!_dirty || _editingEntry is not { } entry || Editor is not { } editor) return true;
        var edited = Clone(editor.Test);
        if (Attempt(() => TestLibrary.Update(entry.Id, entry.Name, entry.Modality, edited, entry.Pages), "The library test could not be saved.") is { } error)
        {
            Notice = $"'{entry.Name}' could not be saved: {error}";
            return false;
        }
        entry.Test = edited;
        _dirty = false;
        OnPropertyChanged(nameof(HasUnsavedChanges));
        return true;
    }

    private string? _editBaseline;

    private string? EditorJson() => Editor is { } editor ? JsonSerializer.Serialize(editor.Test, Json) : null;

    /// <summary>Takes the leave check baseline: the edited test as it is now (the Edit Test screen calls it on entry and after an explicit save).</summary>
    public void MarkEditBaseline() => _editBaseline = EditorJson();

    /// <summary>True when the edited test differs from the baseline (edits not saved explicitly; the delayed save does not clear it).</summary>
    public bool HasPendingEdits => _editBaseline is not null && EditorJson() is { } now && now != _editBaseline;

    /// <summary>Save Test: saves the edited test now and takes a new baseline. False when the save was refused (<see cref="Notice"/> says why).</summary>
    public bool SaveEditor()
    {
        if (!Flush()) return false;
        MarkEditBaseline();
        return true;
    }

    /// <summary>Discard: writes the baseline test back to the library (the delayed save may have stored the edits) and reloads the entry in the editor. False when that failed.</summary>
    public bool DiscardEditor()
    {
        if (_editingEntry is not { } entry || _editBaseline is null) return true;
        var restored = JsonSerializer.Deserialize<SuiteTest>(_editBaseline, Json) ?? new SuiteTest();
        _timer?.Stop();
        if (Attempt(() => TestLibrary.Update(entry.Id, entry.Name, entry.Modality, restored), "The library test could not be restored.") is { } error)
        {
            Notice = $"'{entry.Name}' could not be restored: {error}";
            return false;
        }
        entry.Test = restored;
        _dirty = false;
        OnPropertyChanged(nameof(HasUnsavedChanges));
        _editingEntry = null;
        SelectionChanged(Selected);
        MarkEditBaseline();
        return true;
    }

    /// <summary>Tells the user, in a notice that outlives the page, that a library edit could not be saved (<see cref="Notice"/> says why).</summary>
    private void WarnUnsaved() => UserNotices.Warn("Test Library", string.IsNullOrWhiteSpace(Notice) ? "A library edit could not be saved." : Notice);

    /// <summary>Saves a pending edit and lets go of the timer; the page calls it when the user leaves the page.</summary>
    public void Dispose()
    {
        // The page is being left, so a toast on this page can no longer be seen: raise the notice for the main window.
        if (!Flush()) WarnUnsaved();
        if (_timer != null) _timer.Tick -= OnTimerTick;
        // The open entry's editor has its own timers and picture reads (A22-02).
        Editor?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Save To Library: copies a suite test into the library as a new entry named after the test, selects the entry and says so in
    /// <see cref="Notice"/>. The copy shares nothing with <paramref name="test"/>. Returns null when the save was refused (an
    /// administrator is required, or a pending edit of the open entry could not be saved first and stays unsaved; <see cref="Notice"/> says why).
    /// </summary>
    /// <param name="test">The suite test to copy in.</param>
    /// <param name="modality">The modality the entry fits, or null for any.</param>
    public LibraryEntry? SaveToLibrary(SuiteTest test, string? modality, SuiteDefinition? definition = null)
    {
        ArgumentNullException.ThrowIfNull(test);
        Notice = string.Empty;
        // A pending edit that cannot be saved stays where it is: saving a new entry would replace the editor and lose it.
        if (!Flush())
        {
            WarnUnsaved();
            return null;
        }
        var name = string.IsNullOrWhiteSpace(test.Name) ? test.Id : test.Name;
        var id = 0;
        // The entry carries the test's owned pages and an independent owned copy of each shared page the test reads (E§4.3).
        var def = definition ?? new SuiteDefinition();
        var owned = PageGuard.OwnedBy(def, test.Id);
        var shared = PageGuard.SharedPages(def);
        var pages = TestPageCopier.Copy(test, owned, new SuiteDefinition(), shared).Pages;
        if (Attempt(() => id = TestLibrary.Save(name, modality, test, pages), "The test could not be saved to the library.") is { } error)
        {
            Notice = error;
            return null;
        }

        // The new entry must be in the list to be selected, so a filter that would hide it is cleared.
        FilterText = string.Empty;
        ModalityFilter = AllModalities;
        var loaded = new List<LibraryEntry>();
        if (Attempt(() => loaded = TestLibrary.List(), "The test library could not be read.") is { } readError)
        {
            Notice = readError;
            return null;
        }
        _all = loaded;
        _editingEntry = null;
        Rebuild(id);
        OnPropertyChanged(nameof(IsLibraryEmpty));
        Notice = $"Saved '{name}' to the library.";
        return Selected;
    }

    /// <summary>
    /// Add To Suite…: copies a library test into the draft's suite definition with an id that is free there (<see cref="SuiteIds.FreeTestId(string?, SuiteDefinition)"/>: a repeated id gets
    /// 2, 3, ... appended), places it after the last test of its section, selects it in the outline, and marks the draft changed.
    /// The copy is independent of the library entry. Returns the added suite test, or null when the entry no longer exists.
    /// </summary>
    /// <param name="entry">The library entry to copy.</param>
    /// <param name="draft">The open draft to add to.</param>
    public SuiteTest? AddToSuite(LibraryEntry entry, SuiteDraftViewModel draft)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(draft);
        if (entry.IsUnreadable)
        {
            Notice = $"'{entry.Name}' can't be read, so it can't be added to a suite.";
            return null;
        }
        // Same as SaveToLibrary: a pending edit that cannot be saved stops here, so the edit is kept and nothing older is added in its place.
        if (!Flush())
        {
            WarnUnsaved();
            return null;
        }
        LibraryCopy? made = null;
        if (Attempt(() => made = TestLibrary.CopyIntoWithPages(entry.Id, draft.Definition), "The test could not be copied from the library.") is { } error)
        {
            Notice = error;
            return null;
        }

        var copy = made!.Test;
        LibraryCopyCheck.MarkCopied(copy, entry);   // SUI.12: so a later change on either side shows as a change
        var pages = made.Pages;
        draft.Definition.Pages.AddRange(pages);
        copy.Section = copy.Section.TextOr("General");
        var tests = draft.Definition.Tests;
        var last = tests.FindLastIndex(t => string.Equals(t.Section, copy.Section, StringComparison.Ordinal));
        var at = last < 0 ? tests.Count : last + 1;
        tests.Insert(at, copy);
        draft.Tests.Insert(Math.Min(at, draft.Tests.Count), copy);
        if (draft.Outline.Filter.Length > 0) draft.Outline.Filter = string.Empty;
        draft.Outline.Rebuild();
        draft.Outline.SelectedTest = copy;
        draft.MarkChanged();
        Notice = pages.Count == 0
            ? $"Added '{copy.Name}' to the suite as {copy.Id}."
            : $"Added '{copy.Name}' to the suite as {copy.Id}, with {(pages.Count == 1 ? "input page" : pages.Count + " input pages")} {string.Join(", ", pages.Select(p => p.Id))}.";
        return copy;
    }

    private void AddSelectedToSuite()
    {
        if (Selected is { } entry && _currentDraft?.Invoke() is { } draft) AddToSuite(entry, draft);
    }

    private bool CanRename() => CanEditSelected && !string.IsNullOrWhiteSpace(RenameText);

    /// <summary>Renames the selected entry to <see cref="RenameText"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanRename))]
    private void RenameSelected()
    {
        if (Selected is not { } entry) return;
        var name = RenameText.Trim();
        Flush();
        if (Attempt(() => TestLibrary.Rename(entry.Id, name), "The test could not be renamed.") is { } error)
        {
            Notice = error;
            return;
        }
        Notice = $"Renamed '{entry.Name}' to '{name}'.";
        Refresh();
    }

    private bool HasSelected() => Selected != null;

    /// <summary>Delete: asks first; Yes removes the selected entry from the library (suites that copied it keep their copy).</summary>
    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void DeleteSelected()
    {
        if (Selected is not { } entry) return;
        ConfirmationText = $"Delete '{entry.Name}' from the library? Suites that copied it keep their copy.";
        _confirmAction = () =>
        {
            // Nothing is left to save for an entry that goes away.
            _dirty = false;
            OnPropertyChanged(nameof(HasUnsavedChanges));
            if (Attempt(() => TestLibrary.Delete(entry.Id), "The test could not be deleted.") is { } error)
            {
                Notice = error;
                return;
            }
            Notice = $"Deleted '{entry.Name}' from the library.";
            Selected = null;
            Refresh();
        };
    }

    /// <summary>Answers the waiting question with Yes.</summary>
    [RelayCommand]
    private void Confirm()
    {
        var action = _confirmAction;
        ClearConfirmation();
        action?.Invoke();
    }

    /// <summary>Answers the waiting question with No.</summary>
    [RelayCommand]
    private void CancelConfirmation()
    {
        ClearConfirmation();
        Notice = "Nothing was changed.";
    }

    private void ClearConfirmation()
    {
        _confirmAction = null;
        ConfirmationText = string.Empty;
    }

    private static SuiteTest Clone(SuiteTest test) =>
        JsonSerializer.Deserialize<SuiteTest>(JsonSerializer.Serialize(test, Json), Json) ?? new SuiteTest();
}
