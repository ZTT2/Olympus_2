using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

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

    partial void OnSelectedTestChanged(SuiteTest? value)
    {
        Editor = value == null ? null : new TestEditorViewModel(value, MarkChanged);
        RemoveTestCommand.NotifyCanExecuteChanged();
        MoveTestUpCommand.NotifyCanExecuteChanged();
        MoveTestDownCommand.NotifyCanExecuteChanged();
    }

    private void MarkChanged()
    {
        IsDirty = true;
        SaveError = string.Empty;
        Revalidate();
    }

    /// <summary>Re-runs the validator over the in-memory definition and refills <see cref="Problems"/>.</summary>
    public void Revalidate()
    {
        var found = SuiteValidator.Validate(Definition, _basedOn, _history)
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

    /// <summary>Removes the selected test and selects its neighbour.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void RemoveTest()
    {
        if (SelectedTest is not { } test) return;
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
