using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One row of the suite constants grid in the suite header editor: an editable view of a <see cref="SuiteConstant"/>.</summary>
public sealed class ConstantRowViewModel : ObservableObject
{
    private readonly Action _changed;

    /// <summary>The suite constant this row edits.</summary>
    public SuiteConstant Constant { get; }

    /// <summary>Creates a row; <paramref name="changed"/> runs after every edit.</summary>
    public ConstantRowViewModel(SuiteConstant constant, Action changed)
    {
        Constant = constant;
        _changed = changed;
    }

    /// <summary>The constant id, the name a formula variable uses (<c>{const.id}</c>).</summary>
    public string Id
    {
        get => Constant.Id;
        set { if (Constant.Id == value) return; Constant.Id = value ?? string.Empty; OnPropertyChanged(); _changed(); }
    }

    /// <summary>The value as text (invariant culture).</summary>
    public string Value
    {
        get => Constant.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            if (!double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) return;
            if (Constant.Value == d) return;
            Constant.Value = d;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>The unit, or empty.</summary>
    public string Unit
    {
        get => Constant.Unit ?? string.Empty;
        set { var v = value.NullIfBlank(); if (Constant.Unit == v) return; Constant.Unit = v; OnPropertyChanged(); _changed(); }
    }

    /// <summary>The label, or empty.</summary>
    public string Label
    {
        get => Constant.Label ?? string.Empty;
        set { var v = value.NullIfBlank(); if (Constant.Label == v) return; Constant.Label = v; OnPropertyChanged(); _changed(); }
    }

    /// <summary>The symbol the typeset formula shows for this constant (Typst math); empty means the id.</summary>
    public string Symbol
    {
        get => Constant.Symbol ?? string.Empty;
        set { var v = value.NullIfBlank(); if (Constant.Symbol == v) return; Constant.Symbol = v; OnPropertyChanged(); _changed(); }
    }

}

/// <summary>
/// The draft suite version editor: header (equipment and general notes), the tests list with add, remove and move, the
/// test form for the selected test and a live problems list from <see cref="SuiteValidator"/>. The working copy lives in
/// <see cref="Core"/>, which keeps Undo and Redo and saves it every 2 minutes; an edit stays in memory until the draft is saved
/// (<see cref="SaveCommand"/>, <see cref="Flush"/>, the autosave, or the page being left) through <see cref="SuiteManager.SaveDraft"/>
/// (which requires an administrator; draft edits are not audited).
/// </summary>
public sealed partial class SuiteDraftViewModel : ViewModelBase
{
    private readonly SuiteDefinition? _basedOn;
    private readonly IReadOnlyCollection<SuiteDefinition>? _history;
    private string? _modality;
    private SuiteDefinition? _lastPublished;
    private readonly HashSet<string> _publishedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SuiteDefinition> _publishedDefinitions = new();

    /// <summary>The definitions of the suite's published versions, oldest first: the page editors lock ids and compare choice items against them.</summary>
    internal IReadOnlyList<SuiteDefinition> PublishedDefinitions => _publishedDefinitions;
    private bool _syncingSelection;

    /// <summary>
    /// Makes the timer a draft autosaves on (and its test forms re-validate on). The desktop app sets it at start-up to a
    /// dispatcher-backed timer; null (the default) means no autosave and no delayed validation, so tests never wait.
    /// </summary>
    public static Func<IDraftTimer?>? TimerFactory { get; set; }

    /// <summary>
    /// Makes the timer a draft re-validates on after an edit (<see cref="ValidationDelay"/> after the last one, D129). The desktop app sets
    /// it at start-up to a dispatcher-backed timer; null (the default) validates at once after every edit, so tests see fresh problems.
    /// </summary>
    public static Func<IDraftTimer?>? ValidationTimerFactory { get; set; }

    /// <summary>How long after the last edit the draft re-validates: 300 ms, the pause the test form's and page editor's Problems strips wait.</summary>
    public static TimeSpan ValidationDelay { get; } = TimeSpan.FromMilliseconds(300);

    private readonly IDraftTimer? _validationTimer;
    private bool _validationStale;
    private bool _stopped;

    /// <summary>
    /// Counts the stored results and units that carry any id of an id set. Null counts through <see cref="TestManager.CountStoredResults"/> for the suite's modality;
    /// used by Remove and by Rename… in the test form.
    /// </summary>
    public Func<IReadOnlyCollection<string>, (int Results, int Units)>? CountResults { get; set; }

    private (int Results, int Units) Count(IReadOnlyCollection<string> ids) =>
        CountResults is { } count ? count(ids) : TestManager.CountStoredResults(ids, _modality);

    /// <summary>The suite constants grid rows.</summary>
    public ObservableCollection<ConstantRowViewModel> Constants { get; } = new();

    /// <summary>The constant selected in the grid, for Remove Constant.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(RemoveConstantCommand))] private ConstantRowViewModel? _selectedConstant;

    /// <summary>True while Remove waits for an answer because the selected test has stored results.</summary>
    [ObservableProperty] private bool _isConfirmingRemove;

    /// <summary>The question Remove asks: "214 results across 31 units will be listed under 'No longer in suite'."</summary>
    [ObservableProperty] private string _removeConfirmText = string.Empty;

    /// <summary>The id of the draft suite version being edited.</summary>
    public int VersionId { get; }

    /// <summary>The draft editing core: the working copy, the unsaved-changes flag, Undo and Redo, and the autosave.</summary>
    public DraftEditorViewModel<SuiteDefinition> Core { get; }

    /// <summary>The definition being edited (<see cref="Core"/>'s working copy: a new object after Undo or Redo).</summary>
    public SuiteDefinition Definition => Core.Working;

    /// <summary>The outline of the definition: sections and tests, with add, duplicate, remove, move and filter.</summary>
    public OutlineViewModel Outline { get; }

    /// <summary>Raised after Undo or Redo replaced <see cref="Definition"/> with another object, so a view model that holds the old one can be rebuilt.</summary>
    public event EventHandler? DefinitionReplaced;

    /// <summary>The tests, in suite order.</summary>
    public ObservableCollection<SuiteTest> Tests { get; } = new();

    /// <summary>The current problems of the draft (errors first).</summary>
    public ObservableCollection<SuiteProblem> Problems { get; } = new();

    /// <summary>The test selected in the list.</summary>
    [ObservableProperty] private SuiteTest? _selectedTest;

    /// <summary>The form for <see cref="SelectedTest"/>; null when none is selected.</summary>
    [ObservableProperty] private TestEditorViewModel? _editor;

    /// <summary>The form being replaced is disposed, so its timers stop and its picture bitmaps and reads are let go.</summary>
    partial void OnEditorChanging(TestEditorViewModel? oldValue, TestEditorViewModel? newValue) => oldValue?.Dispose();

    /// <summary>True when the draft has edits not yet saved.</summary>
    public bool IsDirty => Core.IsDirty;

    /// <summary>Shown when saving failed; empty otherwise.</summary>
    public string SaveError => Core.SaveError;

    /// <summary>True when there is an edit to undo.</summary>
    public bool CanUndo => Core.CanUndo;

    /// <summary>True when there is an undone edit to redo.</summary>
    public bool CanRedo => Core.CanRedo;

    /// <summary>Creates the editor for a draft; <paramref name="basedOn"/> and <paramref name="history"/> feed the validator's warnings.</summary>
    /// <param name="validationTimer">The timer of the validation pause; null takes one from <see cref="ValidationTimerFactory"/> (none: validate at once).</param>
    public SuiteDraftViewModel(int versionId, SuiteDefinition definition,
        SuiteDefinition? basedOn = null, IReadOnlyCollection<SuiteDefinition>? history = null, IDraftTimer? validationTimer = null)
    {
        VersionId = versionId;
        _validationTimer = validationTimer ?? ValidationTimerFactory?.Invoke();
        if (_validationTimer != null) _validationTimer.Tick += OnValidationTick;
        _basedOn = basedOn;
        _history = history;
        Core = new DraftEditorViewModel<SuiteDefinition>(definition, d => d.ToJson(), SuiteDefinition.FromJson,
            d => Attempt(() => SuiteManager.SaveDraft(VersionId, d), "The draft could not be saved."), null, TimerFactory?.Invoke());
        Core.PropertyChanged += OnCoreChanged;
        Core.Restored += OnCoreRestored;
        foreach (var t in definition.Tests) Tests.Add(t);
        foreach (var c in definition.Constants) Constants.Add(new ConstantRowViewModel(c, ConstantChanged));
        Outline = new OutlineViewModel(definition, OnOutlineChanged);
        Outline.PropertyChanged += OnOutlinePropertyChanged;
        Outline.RemoveRequested += (_, _) => RemoveTest();
        LoadPublishedIds();
        Revalidate();
        SelectedTest = Tests.FirstOrDefault();
    }

    private string? _editBaseline;
    private bool _editedSinceBaseline;

    /// <summary>
    /// True when the definition differs from the baseline taken by <see cref="MarkEditBaseline"/> (edits not saved explicitly; autosave does not
    /// clear it). Serialises the whole definition, so only the leave check reads it; the pending-edits flag reads <see cref="HasEditsSinceBaseline"/>.
    /// </summary>
    public bool HasPendingEdits => _editBaseline is not null && _editedSinceBaseline && Definition.ToJson() != _editBaseline;

    /// <summary>True when there was an edit (or an Undo or Redo) since <see cref="MarkEditBaseline"/>, even one that put the definition back as it was. Cheap.</summary>
    public bool HasEditsSinceBaseline => _editBaseline is not null && _editedSinceBaseline;

    /// <summary>Takes the leave check baseline: a snapshot of the whole definition, the same kind Undo keeps.</summary>
    public void MarkEditBaseline()
    {
        _editBaseline = Definition.ToJson();
        _editedSinceBaseline = false;
    }

    /// <summary>
    /// Counts the changes to the definition: every edit and every Undo or Redo adds one. A view model that caches something worked out from
    /// the definition (the scope's resolved layer) keys the cache by it.
    /// </summary>
    public int EditCount { get; private set; }

    /// <summary>
    /// Discard: takes the definition back to the baseline by undoing the edits since it, then saves so the draft row also returns to the
    /// baseline (overwriting what an autosave wrote meanwhile). False when the baseline could not be reached (more than
    /// <see cref="DraftEditorViewModel{T}.MaxUndo"/> edits since it) or the save was refused.
    /// </summary>
    public bool DiscardToBaseline() => _editBaseline is null || RevertTo(_editBaseline);

    /// <summary>The leave check baseline (the definition as JSON when the editing screen was entered), or null.</summary>
    public string? EditBaseline => _editBaseline;

    /// <summary>
    /// Takes the definition back to <paramref name="snapshot"/> (a <see cref="SuiteDefinition.ToJson"/> of it) through the undo stack, then
    /// saves. False when the snapshot could not be reached (more than <see cref="DraftEditorViewModel{T}.MaxUndo"/> edits since) or the save
    /// was refused. Discard and the Undo of a save on leaving (TST-10) use it.
    /// </summary>
    public bool RevertTo(string snapshot)
    {
        while (Definition.ToJson() != snapshot && Core.CanUndo) Core.Undo();
        if (Definition.ToJson() != snapshot) return false;
        return Core.Flush();
    }

    /// <summary>The tests in outline order: group by group, groups in order of first appearance, the filter ignored.</summary>
    public IReadOnlyList<SuiteTest> OutlineOrder()
    {
        var groups = new List<(string Name, List<SuiteTest> Tests)>();
        foreach (var t in Definition.Tests)
        {
            var name = string.IsNullOrWhiteSpace(t.Section) ? "General" : t.Section;
            var at = groups.FindIndex(g => g.Name == name);
            if (at < 0) { groups.Add((name, new List<SuiteTest>())); at = groups.Count - 1; }
            groups[at].Tests.Add(t);
        }
        return groups.SelectMany(g => g.Tests).ToList();
    }

    /// <summary>"Test 3 of 12" for the selected test in outline order; empty when no test is selected.</summary>
    public string SelectedTestPosition
    {
        get
        {
            if (SelectedTest is not { } test) return string.Empty;
            var order = OutlineOrder();
            var at = order.ToList().IndexOf(test);
            return at < 0 ? string.Empty : $"Test {at + 1} of {order.Count}";
        }
    }

    /// <summary>Saves the draft when it has unsaved edits; true when it is saved afterwards, false when the save was refused (<see cref="SaveError"/> says why).</summary>
    public bool Flush() => Core.Flush();

    /// <summary>Stops the autosave and validation timers; the page calls it when it closes the draft. A tick that comes later does nothing.</summary>
    public void Stop()
    {
        Core.Stop();
        _stopped = true;
        Editor = null;   // disposes the form, so its timers stop and no late tick reads a closed draft
        if (_validationTimer is { } timer)
        {
            timer.Stop();
            timer.Tick -= OnValidationTick;
        }
    }

    private void OnCoreChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DraftEditorViewModel<SuiteDefinition>.IsDirty):
                OnPropertyChanged(nameof(IsDirty));
                OnDirtyChanged();
                SaveCommand.NotifyCanExecuteChanged();
                break;
            case nameof(DraftEditorViewModel<SuiteDefinition>.SaveError):
                OnPropertyChanged(nameof(SaveError));
                OnPropertyChanged(nameof(SaveStateText));
                break;
            case nameof(DraftEditorViewModel<SuiteDefinition>.CanUndo):
                OnPropertyChanged(nameof(CanUndo));
                UndoCommand.NotifyCanExecuteChanged();
                break;
            case nameof(DraftEditorViewModel<SuiteDefinition>.CanRedo):
                OnPropertyChanged(nameof(CanRedo));
                RedoCommand.NotifyCanExecuteChanged();
                break;
            case nameof(DraftEditorViewModel<SuiteDefinition>.Working):
                OnPropertyChanged(nameof(Definition));
                break;
        }
    }

    /// <summary>After Undo or Redo: rebuilds everything that was made from the old definition and keeps the selected test (by id).</summary>
    private void OnCoreRestored(object? sender, EventArgs e)
    {
        var selectedId = SelectedTest?.Id;
        IsConfirmingRemove = false;
        SelectedConstant = null;
        Constants.Clear();
        foreach (var c in Definition.Constants) Constants.Add(new ConstantRowViewModel(c, ConstantChanged));
        Tests.Clear();
        foreach (var t in Definition.Tests) Tests.Add(t);
        Outline.Reload(Definition);
        Select(selectedId == null ? null : Definition.Find(selectedId));
        EditCount++;
        _editedSinceBaseline = true;
        Revalidate();
        OnPropertyChanged(nameof(Definition));
        OnPropertyChanged(nameof(EquipmentText));
        OnPropertyChanged(nameof(GeneralNotesText));
        DefinitionReplaced?.Invoke(this, EventArgs.Empty);
    }

    private void OnOutlinePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OutlineViewModel.SelectedTest) || _syncingSelection) return;
        _syncingSelection = true;
        try { SelectedTest = Outline.SelectedTest; }
        finally { _syncingSelection = false; }
    }

    /// <summary>After the outline changed the definition (add, duplicate, remove, move): refreshes the flat list, the selection and the problems.</summary>
    private void OnOutlineChanged()
    {
        SyncTests();
        var target = Outline.SelectedTest;
        if (target == null || !Definition.Tests.Contains(target))
            target = SelectedTest != null && Definition.Tests.Contains(SelectedTest) ? SelectedTest : Tests.FirstOrDefault();
        Select(target);
        MarkEdited(null);
    }

    /// <summary>Makes <see cref="Tests"/> match the definition's tests again.</summary>
    private void SyncTests()
    {
        if (Tests.SequenceEqual(Definition.Tests)) return;
        var keep = SelectedTest;
        Tests.Clear();
        foreach (var t in Definition.Tests) Tests.Add(t);
        if (keep != null && Definition.Tests.Contains(keep) && !ReferenceEquals(SelectedTest, keep)) SelectedTest = keep;
    }

    /// <summary>Selects a test in the list and the outline.</summary>
    private void Select(SuiteTest? test)
    {
        SelectedTest = test;
        if (ReferenceEquals(Outline.SelectedTest, test)) return;
        var was = _syncingSelection;
        _syncingSelection = true;
        try { Outline.SelectedTest = test; }
        finally { _syncingSelection = was; }
    }

    private void ConstantChanged() => MarkEdited("Constants");

    /// <summary>The equipment lines, one per line.</summary>
    public string EquipmentText
    {
        get => string.Join(Environment.NewLine, Definition.Equipment);
        set { Definition.Equipment = Lines(value); OnPropertyChanged(); MarkEdited("Equipment"); }
    }

    /// <summary>The general notes, one per line.</summary>
    public string GeneralNotesText
    {
        get => string.Join(Environment.NewLine, Definition.GeneralNotes);
        set { Definition.GeneralNotes = Lines(value); OnPropertyChanged(); MarkEdited("GeneralNotes"); }
    }

    /// <summary>The number of errors in <see cref="Problems"/>.</summary>
    public int ErrorCount => Problems.Count(p => p.IsError);

    /// <summary>The number of warnings in <see cref="Problems"/>.</summary>
    public int WarningCount => Problems.Count(p => !p.IsError && p.Severity == ProblemSeverity.Warning);

    /// <summary>True when there is at least one error.</summary>
    public bool HasErrors => ErrorCount > 0;

    /// <summary>True when there is at least one warning.</summary>
    public bool HasWarnings => WarningCount > 0;

    /// <summary>"N errors" for the header badge of the Tests and Outline screen.</summary>
    public string ErrorsText => ErrorCount.Plural("error");

    /// <summary>"N warnings" for the header badge of the Tests and Outline screen.</summary>
    public string WarningsText => WarningCount.Plural("warning");

    /// <summary>The selected test's kind as a word ("Numeric"); empty when none is selected.</summary>
    public string SelectedTestKindText => OutlineViewModel.KindWord(SelectedTest?.Kind);

    /// <summary>A short read-only summary of the selected test, one fact per line; empty when none is selected.</summary>
    public string SelectedTestSummary
    {
        get
        {
            if (SelectedTest is not { } t) return string.Empty;
            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(t.Reference)) lines.Add("Reference: " + t.Reference);
            if (!string.IsNullOrWhiteSpace(t.Criteria)) lines.Add("Criteria: " + t.Criteria);
            lines.Add("Inputs: " + t.Inputs.Count);
            if (!t.IsChecklist && !t.IsInformational)
                lines.Add(string.IsNullOrWhiteSpace(t.Formula) ? "Formula: none" : "Formula: " + t.Formula);
            if (!string.IsNullOrWhiteSpace(t.ResultUnit)) lines.Add("Result unit: " + t.ResultUnit);
            lines.Add("Walkthrough steps: " + t.Walkthrough.Steps.Count);
            return string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>True when there are no problems.</summary>
    public bool HasNoProblems => Problems.Count == 0;

    private static List<string> Lines(string? text) =>
        (text ?? string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    /// <summary>Reads the suite's modality and the ids of every test in a published or retired suite version of it.</summary>
    private void LoadPublishedIds()
    {
        try
        {
            var version = SuiteManager.GetVersion(VersionId);
            if (version == null) return;
            _modality = SuiteManager.GetSuites().FirstOrDefault(s => s.Id == version.SuiteId)?.Modality;
            _lastPublished = SuiteManager.GetLatestPublished(version.SuiteId) is { } latest ? SuiteDefinition.FromJson(latest.Definition) : null;
            foreach (var v in SuiteManager.GetVersions(version.SuiteId).Where(v => v.State != SuiteStates.Draft))
            {
                var definition = SuiteDefinition.FromJson(v.Definition);
                foreach (var t in definition.Tests) _publishedIds.Add(t.Id);
                if (v.State == SuiteStates.Published) _publishedDefinitions.Add(definition);
            }
            _publishedDefinitions.Reverse(); // the versions come newest first
        }
        catch (System.Text.Json.JsonException e)
        {
            Olympus_2.Services.LogService.Warn("Could not read the published versions of the suite.", e);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            // Without the published versions every test counts as never published: its id stays editable.
            Olympus_2.Services.LogService.Warn("Could not read the published versions of the suite.", e);
        }
    }

    /// <summary>True when the test, under its id or one of its previous ids, exists in a published or retired suite version.</summary>
    private bool IsPublished(SuiteTest test) =>
        _publishedIds.Contains(test.Id) || (test.PreviousIds?.Any(_publishedIds.Contains) ?? false);

    partial void OnSelectedTestChanged(SuiteTest? value)
    {
        IsConfirmingRemove = false;
        OnPropertyChanged(nameof(SelectedTestPosition));
        OnPropertyChanged(nameof(SelectedTestKindText));
        OnPropertyChanged(nameof(SelectedTestSummary));
        if (!_syncingSelection && !ReferenceEquals(Outline.SelectedTest, value))
        {
            _syncingSelection = true;
            try { Outline.SelectedTest = value; }
            finally { _syncingSelection = false; }
        }
        Editor = value == null ? null : new TestEditorViewModel(value, MarkChanged, null, new TestEditorContext
        {
            Definition = Definition,
            Modality = _modality,
            IsPublished = IsPublished,
            Published = _publishedDefinitions,
            CountResults = Count,
            ProblemsTimer = TimerFactory?.Invoke(),
            // The form filters the draft's problems as they stand: the draft pushes them again after every validation (Revalidate),
            // so the form never makes the draft validate early.
            DraftProblems = () => Problems,
            DialogProvider = () => DialogProvider?.Invoke()
        });
        RemoveTestCommand.NotifyCanExecuteChanged();
        MoveTestUpCommand.NotifyCanExecuteChanged();
        MoveTestDownCommand.NotifyCanExecuteChanged();
        DuplicateTestCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Records that the definition changed (the test form or a layer edit calls it): adds an Undo step (edits to the same field of
    /// the test form within a second are one step) and re-validates after the pause (<see cref="ValidationDelay"/>).
    /// </summary>
    public void MarkChanged()
    {
        MarkEdited(Editor?.LastEditedField);
        // An edit of a test's name, id or section changes what the outline shows (the outline's own edits rebuild it themselves).
        Outline.RebuildIfChanged();
    }

    /// <summary>As <see cref="MarkChanged"/> for an edit of the named field; a null field (a structure edit) always starts a new Undo step.</summary>
    /// <param name="field">The name of the field that changed, or null for a structure edit.</param>
    public void MarkEdited(string? field)
    {
        EditCount++;
        _editedSinceBaseline = true;
        Core.Edited(field);
        if (_validationTimer is null) { Revalidate(); return; }
        _validationStale = true;
        _validationTimer.Start(ValidationDelay);
    }

    /// <summary>
    /// Validates now when an edit is waiting for the pause, so <see cref="Problems"/> is fresh. Called on a screen change, before Publish, in the
    /// leave check and by anything that reads the problems right after an edit; does nothing when they are already fresh.
    /// </summary>
    public void EnsureValidated()
    {
        if (_validationStale) Revalidate();
    }

    /// <summary>
    /// <see cref="Problems"/> after <see cref="EnsureValidated"/>: what the test form, the Input Pages card and the page editor filter instead of
    /// validating the suite themselves, so one pause runs one validation (D129).
    /// </summary>
    public IReadOnlyList<SuiteProblem> CurrentProblems()
    {
        EnsureValidated();
        return Problems;
    }

    /// <summary>True when an edit is waiting for the pause and <see cref="Problems"/> does not show it yet (for tests).</summary>
    internal bool IsValidationStale => _validationStale;

    private void OnValidationTick()
    {
        _validationTimer?.Stop();
        if (_stopped) return;
        EnsureValidated();
    }

    /// <summary>Re-runs the validator over the in-memory definition and refills <see cref="Problems"/>; stops a waiting validation pause.</summary>
    public void Revalidate()
    {
        _validationStale = false;
        _validationTimer?.Stop();
        var found = SuiteValidator.Validate(Definition, _basedOn, _history, _modality, _lastPublished, SuiteManager.StepImageExists)
            .OrderBy(p => p.IsError ? 0 : p.Severity == ProblemSeverity.Warning ? 1 : 2).ToList();
        Problems.Clear();
        foreach (var p in found) Problems.Add(p);
        OnPropertyChanged(nameof(ErrorCount));
        OnPropertyChanged(nameof(WarningCount));
        OnPropertyChanged(nameof(HasErrors));
        OnPropertyChanged(nameof(HasWarnings));
        OnPropertyChanged(nameof(ErrorsText));
        OnPropertyChanged(nameof(WarningsText));
        OnPropertyChanged(nameof(HasNoProblems));
        OnProblemsCounted();
        Outline.SetProblems(found);
        Editor?.RefreshProblems();   // the form filters these problems; it never validates the suite itself
        OnRevalidated();
    }

    /// <summary>Adds a new numeric test after the selected one (or at the end) and selects it.</summary>
    [RelayCommand]
    private void AddTest()
    {
        var test = SuiteIds.NewNumberedTest(id => Definition.Find(id) != null, SelectedTest?.Section);
        var at = SelectedTest == null ? Definition.Tests.Count : Definition.Tests.IndexOf(SelectedTest) + 1;
        Definition.Tests.Insert(at, test);
        Tests.Insert(at, test);
        Outline.Rebuild();
        Select(test);
        MarkEdited(null);
    }

    /// <summary>Suite Header: deselects the test so the suite header editor (equipment, general notes, constants) shows.</summary>
    [RelayCommand]
    private void ShowSuiteHeader() => Select(null);

    /// <summary>Duplicates the selected test (the outline's Duplicate) and selects the copy.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void DuplicateTest() => Outline.DuplicateSelected();

    /// <summary>Goes back one edit.</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => Core.Undo();

    /// <summary>Reapplies the edit that Undo took back.</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => Core.Redo();

    private bool HasSelection() => SelectedTest != null;

    /// <summary>
    /// Removes the selected test and selects its neighbour. A test with stored results asks first
    /// (<see cref="RemoveConfirmText"/>, answered with <see cref="ConfirmRemoveCommand"/> or <see cref="CancelRemoveCommand"/>);
    /// one without removes straight away.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void RemoveTest()
    {
        if (SelectedTest is not { } test) return;
        var (results, units) = Count(ResolvedSuite.IdSet(test));
        var pages = PageGuard.OwnedBy(Definition, test.Id);
        if (results > 0 || pages.Count > 0)
        {
            RemoveConfirmText = $"{results.Plural("result")} across {units.Plural("unit")} will be listed under 'No longer in suite'.";
            if (pages.Count > 0) RemoveConfirmText += " " + string.Join(" ", pages.Select(p => $"The input page '{p.Name}' is removed with it."));
            IsConfirmingRemove = true;
            return;
        }
        RemoveNow(test);
    }

    /// <summary>Removes the selected test after the question was answered Yes.</summary>
    [RelayCommand]
    private void ConfirmRemove()
    {
        IsConfirmingRemove = false;
        if (SelectedTest is { } test) RemoveNow(test);
    }

    /// <summary>Closes the Remove question without removing anything.</summary>
    [RelayCommand]
    private void CancelRemove() => IsConfirmingRemove = false;

    /// <summary>Adds a suite constant at the end of the grid.</summary>
    [RelayCommand]
    private void AddConstant()
    {
        var n = Definition.Constants.Count + 1;
        while (Definition.Constants.Any(c => c.Id == "constant" + n)) n++;
        var constant = new SuiteConstant { Id = "constant" + n };
        Definition.Constants.Add(constant);
        var row = new ConstantRowViewModel(constant, ConstantChanged);
        Constants.Add(row);
        SelectedConstant = row;
        MarkEdited(null);
    }

    /// <summary>Removes the selected suite constant.</summary>
    [RelayCommand(CanExecute = nameof(HasConstantSelection))]
    private void RemoveConstant()
    {
        if (SelectedConstant is not { } row) return;
        Definition.Constants.Remove(row.Constant);
        Constants.Remove(row);
        SelectedConstant = Constants.FirstOrDefault();
        MarkEdited(null);
    }

    private bool HasConstantSelection() => SelectedConstant != null;

    private void RemoveNow(SuiteTest test)
    {
        var at = Definition.Tests.IndexOf(test);
        Definition.Tests.Remove(test);
        foreach (var page in PageGuard.OwnedBy(Definition, test.Id)) Definition.Pages.Remove(page);
        Tests.Remove(test);
        Outline.Rebuild();
        Select(Tests.Count == 0 ? null : Tests[Math.Min(at, Tests.Count - 1)]);
        MarkEdited(null);
    }

    /// <summary>Moves the selected test one place up.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MoveTestUp() => Move(-1);

    /// <summary>Moves the selected test one place down.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MoveTestDown() => Move(1);

    private void Move(int delta)
    {
        if (SelectedTest is not { } test) return;
        var from = Definition.Tests.IndexOf(test);
        var to = from + delta;
        if (from < 0 || to < 0 || to >= Definition.Tests.Count) return;
        Definition.Tests.RemoveAt(from);
        Definition.Tests.Insert(to, test);
        Tests.Move(from, to);
        Outline.Rebuild();
        Select(test);
        MarkEdited(null);
    }

    // ------------------------------------------------------------------ Try This Draft On Unit

    /// <summary>
    /// Gives the dialog manager Try This Draft On Unit opens its dialogs on. The Test Suites page sets it; with none (the default)
    /// <see cref="TryOnUnitCommand"/> does nothing.
    /// </summary>
    public Func<ShadUI.DialogManager?>? DialogProvider { get; set; }

    /// <summary>
    /// Builds the testing dialog of a trial run (spec section 8.4) for a unit: the draft's current working definition (<see cref="Definition"/>,
    /// including edits not yet saved, so no save is needed first) resolved for the unit's make, model and unit attributes with the draft's
    /// override layers, on a test session that exists only in memory. Nothing is written to the database: no test session, result or suite version.
    /// </summary>
    /// <param name="dialog">The dialog manager that will show the testing dialog.</param>
    /// <param name="unit">The unit to try the draft on.</param>
    /// <returns>The testing dialog view model in <see cref="SessionMode.Trial"/>.</returns>
    public TestSessionEditorViewModel BuildTrialDialog(ShadUI.DialogManager dialog, Olympus_2.Models.Units unit)
    {
        // A copy, so a later edit of the draft cannot change a dialog that is already open.
        var definition = SuiteDefinition.FromJson(Definition.ToJson());
        var attributes = UnitAttributeReader.ValuesFor(unit);
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, attributes);
        var version = SuiteManager.GetVersion(VersionId) ?? new SuiteVersion { Id = VersionId };
        var suite = SuiteManager.GetSuites().FirstOrDefault(s => s.Id == version.SuiteId);
        // For-each tests (D119) repeat for the trial unit's fitted components, as in a real session.
        var snapshot = ForEachExpander.WithComponents(UnitAttributeReader.ToSnapshot(attributes, UnitAttributeReader.UsedKeys(definition)),
            unit, resolved, definition, attributes);
        resolved = ForEachExpander.Expand(resolved, snapshot);
        var assignment = new SuiteAssignment(version, null, TrialSource, resolved.Make, resolved.Model, null, suite, resolved, snapshot);
        var unitType = Olympus_2.Data.Modalities.Normalize(unit.Modality) ?? unit.Modality ?? string.Empty;
        var session = TestSessionFactory.NewFromSuite(unit.id ?? 0, unitType, TestSession.TestTypes[0], DateTime.Today,
            Olympus_2.Data.GlobalConfig.currentUser?.DisplayName, assignment);
        var site = unit.SiteID is { } siteId ? Olympus_2.Models.EquipmentManager.GetSite(siteId) : null;
        return new TestSessionEditorViewModel(dialog, site ?? new Olympus_2.Models.Sites { Name = string.Empty }, unit, resolved, session,
            false, SessionMode.Trial);
    }

    /// <summary>The assignment source a trial run's in-memory test session carries; it is never stored.</summary>
    private const string TrialSource = "trial";

    /// <summary>
    /// Try This Draft On Unit…: opens the unit picker, then the testing dialog in trial mode on the chosen unit. A draft with problems still
    /// opens (the formula engine never throws); the picker notes how many problems there are.
    /// </summary>
    [RelayCommand]
    private void TryOnUnit()
    {
        if (DialogProvider?.Invoke() is not { } dialog) return;
        EnsureValidated();
        var picker = new TryDraftViewModel(dialog, Definition, _modality ?? string.Empty, Problems);
        RegisterDialogs(dialog);
        dialog.CreateDialog(picker)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (picker.SelectedUnit is not { } unit) return;
                dialog.CreateDialog(BuildTrialDialog(dialog, unit)).Show();
            })
            .Show();
    }

    /// <summary>Registers the unit picker and the testing dialog before they are opened; one the page already registered is left as it is.</summary>
    private static void RegisterDialogs(ShadUI.DialogManager dialog)
    {
        try { dialog.Register<Olympus_2.Views.TryDraftView, TryDraftViewModel>(); }
        catch (ArgumentException) { /* Already registered. */ }
        try { dialog.Register<Olympus_2.Views.TestSessionEditorView, TestSessionEditorViewModel>(); }
        catch (ArgumentException) { /* Already registered. */ }
    }

    private bool CanSave() => IsDirty;

    /// <summary>Saves the draft through <see cref="SuiteManager.SaveDraft"/>; a refusal is shown in <see cref="SaveError"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => Core.Flush();
}
