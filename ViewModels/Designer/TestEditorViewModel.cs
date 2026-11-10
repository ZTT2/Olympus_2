using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the test form needs to know about its draft: the definition (suite constants and the other tests), the suite's modality
/// (the unit attributes a condition may read), which tests exist in a published suite version, and how to count stored results.
/// </summary>
public sealed class TestEditorContext
{
    /// <summary>The draft suite definition the test belongs to; null checks a condition against the test alone.</summary>
    public SuiteDefinition? Definition { get; init; }

    /// <summary>The suite's modality, for the unit attribute keys; null allows only make, model and serial.</summary>
    public string? Modality { get; init; }

    /// <summary>True when the test exists in a published (or retired) suite version, so its id is locked and Rename… applies.</summary>
    public Func<SuiteTest, bool> IsPublished { get; init; } = _ => false;

    /// <summary>Counts the stored results and units that carry any id of an id set; defaults to <see cref="TestManager.CountStoredResults"/>.</summary>
    public Func<IReadOnlyCollection<string>, (int Results, int Units)> CountResults { get; init; } = TestManager.CountStoredResults;
}

/// <summary>
/// The test form: edits one <see cref="SuiteTest"/> in place. The same form serves the base draft and, later, a test of a
/// resolved suite edited in an override layer: pass the base values as <see cref="BaseTest"/> and the form shows
/// them beside each field (<see cref="ShowBase"/>, <see cref="IsChanged"/>).
/// </summary>
public sealed partial class TestEditorViewModel : ObservableObject
{
    private static readonly Regex IdPattern = new("^[a-z][A-Za-z0-9]*$", RegexOptions.Compiled);
    private readonly Action _changed;
    private readonly TestEditorContext? _context;

    /// <summary>The suite test being edited (the model object, edited in place).</summary>
    public SuiteTest Test { get; }

    /// <summary>The base values of the same test, or null when there is nothing to compare with.</summary>
    public SuiteTest? BaseTest { get; }

    /// <summary>The inputs grid rows.</summary>
    public ObservableCollection<InputRowViewModel> Inputs { get; } = new();

    /// <summary>The input selected in the grid, for Remove Input.</summary>
    [ObservableProperty] private InputRowViewModel? _selectedInput;

    /// <summary>Creates the form; <paramref name="changed"/> runs after every edit.</summary>
    public TestEditorViewModel(SuiteTest test, Action changed, SuiteTest? baseTest = null, TestEditorContext? context = null)
    {
        Test = test;
        BaseTest = baseTest;
        _changed = changed;
        _context = context;
        foreach (var i in test.Inputs) Inputs.Add(new InputRowViewModel(i, Edited));
    }

    /// <summary>True when base values are shown beside the fields.</summary>
    public bool ShowBase => BaseTest != null;

    private void Edited()
    {
        OnPropertyChanged(string.Empty);
        _changed();
    }

    private void Set<T>(T current, T value, Action<T> apply)
    {
        if (Equals(current, value)) return;
        apply(value);
        Edited();
    }

    private SuiteLimits Limits() => Test.Limits ??= new SuiteLimits();

    private static string? Blank(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;

    /// <summary>The test id (identity across suite versions). Locked once the test is in a published suite version: use Rename….</summary>
    public string Id { get => Test.Id; set { if (!IsIdLocked) Set(Test.Id, value ?? string.Empty, v => Test.Id = v); } }

    /// <summary>True when the test exists in a published suite version, so its id changes only through <see cref="RenameCommand"/>.</summary>
    public bool IsIdLocked => _context?.IsPublished(Test) == true;

    /// <summary>True when the id box is editable (the test was never published).</summary>
    public bool IsIdEditable => !IsIdLocked;

    /// <summary>The test name.</summary>
    public string Name { get => Test.Name; set => Set(Test.Name, value ?? string.Empty, v => Test.Name = v); }

    /// <summary>The section the test is listed under.</summary>
    public string Section { get => Test.Section; set => Set(Test.Section, value ?? string.Empty, v => Test.Section = v); }

    /// <summary>True for a checklist, false for a numeric test.</summary>
    public bool IsChecklist
    {
        get => Test.IsChecklist;
        set => Set(Test.IsChecklist, value, v => Test.Kind = v ? SuiteTest.Checklist : SuiteTest.Numeric);
    }

    /// <summary>The kinds the Kind box offers.</summary>
    public static IReadOnlyList<string> KindChoices { get; } = new[] { "Numeric", "Informational", "Checklist" };

    /// <summary>
    /// The test kind as shown ("Numeric", "Informational", "Checklist"); the stored kind is the lower-case word. Choosing
    /// Informational clears the limits, because an informational test has none.
    /// </summary>
    public string Kind
    {
        get => Test.Kind.Length == 0 ? "Numeric" : char.ToUpperInvariant(Test.Kind[0]) + Test.Kind[1..].ToLowerInvariant();
        set
        {
            var stored = (value ?? string.Empty).Trim().ToLowerInvariant();
            if (stored is not (SuiteTest.Numeric or SuiteTest.Informational or SuiteTest.Checklist)) return;
            if (string.Equals(Test.Kind, stored, StringComparison.OrdinalIgnoreCase)) return;
            Test.Kind = stored;
            if (stored == SuiteTest.Informational) Test.Limits = null;
            Edited();
        }
    }

    /// <summary>True for a numeric or informational test (shows the formula, unit and decimals).</summary>
    public bool IsNumeric => !Test.IsChecklist;

    /// <summary>True for an informational test (inputs and a formula, no limits; its result is Recorded).</summary>
    public bool IsInformational => Test.IsInformational;

    /// <summary>True when the limits fields are shown: a numeric test only.</summary>
    public bool HasLimits => !Test.IsChecklist && !Test.IsInformational;

    /// <summary>The condition (<c>when</c>): a yes or no formula over unit attributes and suite constants; empty means always included.</summary>
    public string Condition { get => Test.When ?? string.Empty; set => Set(Condition, value, v => Test.When = Blank(v)); }

    /// <summary>The first problem of the condition (code and message, such as F216 for an input reference); empty when it is fine or empty.</summary>
    public string ConditionProblem
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Test.When)) return string.Empty;
            var tests = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var t in _context?.Definition?.Tests ?? new List<SuiteTest>()) tests[t.Id] = t.IsChecklist;
            tests[Test.Id] = Test.IsChecklist;
            var readings = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var i in Test.Inputs) readings[i.Id] = i.ReadingRule;
            var context = new ValidationContext(FormulaPart.When, Test.Id, Test.Inputs.Select(i => i.Id),
                (_context?.Definition?.Constants ?? new List<SuiteConstant>()).Select(c => c.Id), tests)
            {
                InputReadings = readings,
                UnitAttributes = UnitAttributeReader.KeysFor(_context?.Modality)
            };
            return FormulaValidator.Validate(Test.When, context).Errors.FirstOrDefault() is { } e ? $"{e.Code} {e.Message}" : string.Empty;
        }
    }

    /// <summary>The reference text (standard or protocol).</summary>
    public string Reference { get => Test.Reference ?? string.Empty; set => Set(Reference, value, v => Test.Reference = Blank(v)); }

    /// <summary>The criteria text.</summary>
    public string Criteria { get => Test.Criteria ?? string.Empty; set => Set(Criteria, value, v => Test.Criteria = Blank(v)); }

    /// <summary>The result formula text.</summary>
    public string Formula { get => Test.Formula ?? string.Empty; set => Set(Formula, value, v => Test.Formula = Blank(v)); }

    /// <summary>The result unit.</summary>
    public string ResultUnit { get => Test.ResultUnit ?? string.Empty; set => Set(ResultUnit, value, v => Test.ResultUnit = Blank(v)); }

    /// <summary>The decimals of the result, 0 to 6 (the validator reports others).</summary>
    public int Decimals { get => Test.Decimals; set => Set(Test.Decimals, value, v => Test.Decimals = v); }

    /// <summary>The minimum limit formula.</summary>
    public string LimitMin { get => Test.Limits?.Min ?? string.Empty; set => Set(LimitMin, value, v => Limits().Min = Blank(v)); }

    /// <summary>The maximum limit formula.</summary>
    public string LimitMax { get => Test.Limits?.Max ?? string.Empty; set => Set(LimitMax, value, v => Limits().Max = Blank(v)); }

    /// <summary>The pass condition (a yes or no formula).</summary>
    public string LimitPass { get => Test.Limits?.Pass ?? string.Empty; set => Set(LimitPass, value, v => Limits().Pass = Blank(v)); }

    /// <summary>The base test's formula, for display beside the field; empty without a base.</summary>
    public string BaseFormula => BaseTest?.Formula ?? string.Empty;

    /// <summary>The base minimum limit.</summary>
    public string BaseLimitMin => BaseTest?.Limits?.Min ?? string.Empty;

    /// <summary>The base maximum limit.</summary>
    public string BaseLimitMax => BaseTest?.Limits?.Max ?? string.Empty;

    /// <summary>The base pass condition.</summary>
    public string BaseLimitPass => BaseTest?.Limits?.Pass ?? string.Empty;

    /// <summary>The base test's name; empty without a base.</summary>
    public string BaseName => BaseTest?.Name ?? string.Empty;

    /// <summary>The base result unit.</summary>
    public string BaseResultUnit => BaseTest?.ResultUnit ?? string.Empty;

    /// <summary>The base decimals.</summary>
    public int BaseDecimals => BaseTest?.Decimals ?? 0;

    /// <summary>True when a base exists and the name differs from it.</summary>
    public bool IsNameChanged => BaseTest != null && !string.Equals(Name, BaseName, StringComparison.Ordinal);

    /// <summary>True when a base exists and the result unit differs from it.</summary>
    public bool IsResultUnitChanged => BaseTest != null && !string.Equals(ResultUnit, BaseResultUnit, StringComparison.Ordinal);

    /// <summary>True when a base exists and the decimals differ from it.</summary>
    public bool IsDecimalsChanged => BaseTest != null && Decimals != BaseDecimals;

    /// <summary>True when a base exists and the formula differs from it.</summary>
    public bool IsFormulaChanged => BaseTest != null && !string.Equals(Formula, BaseFormula, StringComparison.Ordinal);

    /// <summary>True when a base exists and any limit differs from it.</summary>
    public bool IsLimitsChanged => BaseTest != null &&
        (LimitMin != BaseLimitMin || LimitMax != BaseLimitMax || LimitPass != BaseLimitPass);

    /// <summary>True when a base exists and any compared field differs from it.</summary>
    public bool IsChanged => BaseTest != null &&
        (IsFormulaChanged || IsLimitsChanged || Name != BaseTest.Name || Section != BaseTest.Section || Decimals != BaseTest.Decimals
         || ResultUnit != (BaseTest.ResultUnit ?? string.Empty) || Criteria != (BaseTest.Criteria ?? string.Empty)
         || Test.Inputs.Count != BaseTest.Inputs.Count);

    /// <summary>Adds an empty input at the end of the grid.</summary>
    [RelayCommand]
    private void AddInput()
    {
        var n = Test.Inputs.Count + 1;
        var input = new SuiteInput { Id = $"input{n}", Label = $"Input {n}" };
        Test.Inputs.Add(input);
        var row = new InputRowViewModel(input, Edited);
        Inputs.Add(row);
        SelectedInput = row;
        Edited();
    }

    /// <summary>Removes the selected input.</summary>
    [RelayCommand]
    private void RemoveInput()
    {
        if (SelectedInput is not { } row) return;
        Test.Inputs.Remove(row.Input);
        Inputs.Remove(row);
        SelectedInput = Inputs.FirstOrDefault();
        Edited();
    }

    /// <summary>True while the rename panel is open.</summary>
    [ObservableProperty] private bool _isRenaming;

    /// <summary>The new id typed in the rename panel.</summary>
    [ObservableProperty] private string _newId = string.Empty;

    /// <summary>Why the rename is refused (the id rule or a duplicate); empty when there is no problem.</summary>
    [ObservableProperty] private string _renameError = string.Empty;

    /// <summary>The count text of the rename panel: "214 results across 31 units stay linked through the previous id".</summary>
    [ObservableProperty] private string _renameCountText = string.Empty;

    /// <summary>True when Rename… is offered: the test exists in a published suite version.</summary>
    public bool CanRename => IsIdLocked;

    /// <summary>Opens the rename panel for a published test, with the count of stored results that stay linked through the previous id.</summary>
    [RelayCommand]
    private void Rename()
    {
        if (!IsIdLocked) return;
        var (results, units) = (_context?.CountResults ?? TestManager.CountStoredResults)(IdSet());
        RenameCountText = $"{results} results across {units} units stay linked through the previous id";
        NewId = Test.Id;
        RenameError = string.Empty;
        IsRenaming = true;
    }

    /// <summary>
    /// Applies the rename: the id becomes <see cref="NewId"/> and the old id is appended to the previous ids. A new id that
    /// breaks the id rule or is already used (as an id or a previous id) is refused with <see cref="RenameError"/>.
    /// </summary>
    [RelayCommand]
    private void ApplyRename()
    {
        var id = (NewId ?? string.Empty).Trim();
        var problem = RenameProblem(id);
        if (problem.Length > 0)
        {
            RenameError = problem;
            return;
        }
        var old = Test.Id;
        var previous = Test.PreviousIds ??= new List<string>();
        if (!previous.Contains(old, StringComparer.OrdinalIgnoreCase)) previous.Add(old);
        Test.Id = id;
        RenameError = string.Empty;
        IsRenaming = false;
        Edited();
    }

    /// <summary>Closes the rename panel without changing anything.</summary>
    [RelayCommand]
    private void CancelRename()
    {
        IsRenaming = false;
        RenameError = string.Empty;
    }

    private string RenameProblem(string id)
    {
        if (id.Length == 0) return "The new id is empty.";
        if (id.Length > 40 || !IdPattern.IsMatch(id))
            return $"The test id '{id}' must start with a lowercase letter, use only letters and digits, and be at most 40 characters.";
        if (string.Equals(id, Test.Id, StringComparison.OrdinalIgnoreCase)) return "The new id is the same as the current id.";
        foreach (var other in _context?.Definition?.Tests ?? new List<SuiteTest>())
        {
            if (ReferenceEquals(other, Test)) continue;
            if (string.Equals(other.Id, id, StringComparison.OrdinalIgnoreCase)) return $"The id '{id}' is already used by another test.";
            if (other.PreviousIds?.Contains(id, StringComparer.OrdinalIgnoreCase) == true)
                return $"The id '{id}' is a previous id of '{other.Id}'.";
        }
        if (Test.PreviousIds?.Contains(id, StringComparer.OrdinalIgnoreCase) == true) return $"The id '{id}' is one of this test's previous ids.";
        return string.Empty;
    }

    private IReadOnlyCollection<string> IdSet()
    {
        var ids = new List<string> { Test.Id };
        if (Test.PreviousIds != null) ids.AddRange(Test.PreviousIds.Where(i => !string.IsNullOrWhiteSpace(i)));
        return ids;
    }
}
