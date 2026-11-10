using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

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
        set { var v = Trimmed(value); if (Constant.Unit == v) return; Constant.Unit = v; OnPropertyChanged(); _changed(); }
    }

    /// <summary>The label, or empty.</summary>
    public string Label
    {
        get => Constant.Label ?? string.Empty;
        set { var v = Trimmed(value); if (Constant.Label == v) return; Constant.Label = v; OnPropertyChanged(); _changed(); }
    }

    /// <summary>The symbol the typeset formula shows for this constant (Typst math); empty means the id.</summary>
    public string Symbol
    {
        get => Constant.Symbol ?? string.Empty;
        set { var v = Trimmed(value); if (Constant.Symbol == v) return; Constant.Symbol = v; OnPropertyChanged(); _changed(); }
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// The draft suite version editor: header (equipment and general notes), the tests list with add, remove and move, the
/// test form for the selected test and a live problems list from <see cref="SuiteValidator"/>. Edits stay in memory
/// until <see cref="SaveCommand"/> calls <see cref="SuiteManager.SaveDraft"/> (which requires an administrator;
/// draft edits are not audited).
/// </summary>
public sealed partial class SuiteDraftViewModel : ViewModelBase
{
    private readonly SuiteManager _manager;
    private readonly SuiteDefinition? _basedOn;
    private readonly IReadOnlyCollection<SuiteDefinition>? _history;
    private string? _modality;
    private SuiteDefinition? _lastPublished;
    private readonly HashSet<string> _publishedIds = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>The definition being edited.</summary>
    public SuiteDefinition Definition { get; }

    /// <summary>The tests, in suite order.</summary>
    public ObservableCollection<SuiteTest> Tests { get; } = new();

    /// <summary>The current problems of the draft (errors first).</summary>
    public ObservableCollection<SuiteProblem> Problems { get; } = new();

    /// <summary>The test selected in the list.</summary>
    [ObservableProperty] private SuiteTest? _selectedTest;

    /// <summary>The form for <see cref="SelectedTest"/>; null when none is selected.</summary>
    [ObservableProperty] private TestEditorViewModel? _editor;

    /// <summary>True when the draft has edits not yet saved.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveCommand))] private bool _isDirty;

    /// <summary>Shown when saving failed; empty otherwise.</summary>
    [ObservableProperty] private string _saveError = string.Empty;

    /// <summary>Creates the editor for a draft; <paramref name="basedOn"/> and <paramref name="history"/> feed the validator's warnings.</summary>
    public SuiteDraftViewModel(SuiteManager manager, int versionId, SuiteDefinition definition,
        SuiteDefinition? basedOn = null, IReadOnlyCollection<SuiteDefinition>? history = null)
    {
        _manager = manager;
        VersionId = versionId;
        Definition = definition;
        _basedOn = basedOn;
        _history = history;
        foreach (var t in definition.Tests) Tests.Add(t);
        foreach (var c in definition.Constants) Constants.Add(new ConstantRowViewModel(c, MarkChanged));
        LoadPublishedIds();
        Revalidate();
        SelectedTest = Tests.FirstOrDefault();
    }

    /// <summary>The equipment lines, one per line.</summary>
    public string EquipmentText
    {
        get => string.Join(Environment.NewLine, Definition.Equipment);
        set { Definition.Equipment = Lines(value); OnPropertyChanged(); MarkChanged(); }
    }

    /// <summary>The general notes, one per line.</summary>
    public string GeneralNotesText
    {
        get => string.Join(Environment.NewLine, Definition.GeneralNotes);
        set { Definition.GeneralNotes = Lines(value); OnPropertyChanged(); MarkChanged(); }
    }

    /// <summary>The number of errors in <see cref="Problems"/>.</summary>
    public int ErrorCount => Problems.Count(p => p.IsError);

    /// <summary>True when there are no problems.</summary>
    public bool HasNoProblems => Problems.Count == 0;

    private static List<string> Lines(string? text) =>
        (text ?? string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    /// <summary>Reads the suite's modality and the ids of every test in a published or retired suite version of it.</summary>
    private void LoadPublishedIds()
    {
        try
        {
            var version = _manager.GetVersion(VersionId);
            if (version == null) return;
            _modality = _manager.GetSuites().FirstOrDefault(s => s.Id == version.SuiteId)?.Modality;
            _lastPublished = _manager.GetLatestPublished(version.SuiteId) is { } latest ? SuiteDefinition.FromJson(latest.Definition) : null;
            foreach (var v in _manager.GetVersions(version.SuiteId).Where(v => v.State != SuiteStates.Draft))
                foreach (var t in SuiteDefinition.FromJson(v.Definition).Tests)
                    _publishedIds.Add(t.Id);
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
        Editor = value == null ? null : new TestEditorViewModel(value, MarkChanged, null, new TestEditorContext
        {
            Definition = Definition,
            Modality = _modality,
            IsPublished = IsPublished,
            CountResults = Count
        });
        RemoveTestCommand.NotifyCanExecuteChanged();
        MoveTestUpCommand.NotifyCanExecuteChanged();
        MoveTestDownCommand.NotifyCanExecuteChanged();
    }

    public void MarkChanged()
    {
        IsDirty = true;
        SaveError = string.Empty;
        Revalidate();
    }

    /// <summary>Re-runs the validator over the in-memory definition and refills <see cref="Problems"/>.</summary>
    public void Revalidate()
    {
        var found = SuiteValidator.Validate(Definition, _basedOn, _history, _modality, _lastPublished)
            .OrderBy(p => p.IsError ? 0 : p.Severity == ProblemSeverity.Warning ? 1 : 2).ToList();
        Problems.Clear();
        foreach (var p in found) Problems.Add(p);
        OnPropertyChanged(nameof(ErrorCount));
        OnPropertyChanged(nameof(HasNoProblems));
    }

    /// <summary>Adds a new numeric test after the selected one (or at the end) and selects it.</summary>
    [RelayCommand]
    private void AddTest()
    {
        var n = 1;
        while (Definition.Find("test" + n) != null) n++;
        var test = new SuiteTest { Id = "test" + n, Name = "New test " + n, Section = SelectedTest?.Section ?? "General" };
        var at = SelectedTest == null ? Definition.Tests.Count : Definition.Tests.IndexOf(SelectedTest) + 1;
        Definition.Tests.Insert(at, test);
        Tests.Insert(at, test);
        SelectedTest = test;
        MarkChanged();
    }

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
        if (results > 0)
        {
            RemoveConfirmText = $"{results} result{(results == 1 ? "" : "s")} across {units} unit{(units == 1 ? "" : "s")} will be listed under 'No longer in suite'.";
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
        var row = new ConstantRowViewModel(constant, MarkChanged);
        Constants.Add(row);
        SelectedConstant = row;
        MarkChanged();
    }

    /// <summary>Removes the selected suite constant.</summary>
    [RelayCommand(CanExecute = nameof(HasConstantSelection))]
    private void RemoveConstant()
    {
        if (SelectedConstant is not { } row) return;
        Definition.Constants.Remove(row.Constant);
        Constants.Remove(row);
        SelectedConstant = Constants.FirstOrDefault();
        MarkChanged();
    }

    private bool HasConstantSelection() => SelectedConstant != null;

    private void RemoveNow(SuiteTest test)
    {
        var at = Definition.Tests.IndexOf(test);
        Definition.Tests.Remove(test);
        Tests.Remove(test);
        SelectedTest = Tests.Count == 0 ? null : Tests[Math.Min(at, Tests.Count - 1)];
        MarkChanged();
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
        SelectedTest = test;
        MarkChanged();
    }

    private bool CanSave() => IsDirty;

    /// <summary>Saves the draft through <see cref="SuiteManager.SaveDraft"/>; a refusal is shown in <see cref="SaveError"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (Attempt(() => _manager.SaveDraft(VersionId, Definition), "The draft could not be saved.") is { } message)
        {
            SaveError = message;
            return;
        }
        IsDirty = false;
        SaveError = string.Empty;
    }
}
