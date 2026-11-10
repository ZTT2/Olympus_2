using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// The test form: edits one <see cref="SuiteTest"/> in place. The same form serves the base draft and, later, a test of a
/// resolved suite edited in an override layer: pass the base values as <see cref="BaseTest"/> and the form shows
/// them beside each field (<see cref="ShowBase"/>, <see cref="IsChanged"/>).
/// </summary>
public sealed partial class TestEditorViewModel : ObservableObject
{
    private readonly Action _changed;

    /// <summary>The suite test being edited (the model object, edited in place).</summary>
    public SuiteTest Test { get; }

    /// <summary>The base values of the same test, or null when there is nothing to compare with.</summary>
    public SuiteTest? BaseTest { get; }

    /// <summary>The inputs grid rows.</summary>
    public ObservableCollection<InputRowViewModel> Inputs { get; } = new();

    /// <summary>The input selected in the grid, for Remove Input.</summary>
    [ObservableProperty] private InputRowViewModel? _selectedInput;

    /// <summary>Creates the form; <paramref name="changed"/> runs after every edit.</summary>
    public TestEditorViewModel(SuiteTest test, Action changed, SuiteTest? baseTest = null)
    {
        Test = test;
        BaseTest = baseTest;
        _changed = changed;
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

    /// <summary>The test id (identity across suite versions).</summary>
    public string Id { get => Test.Id; set => Set(Test.Id, value ?? string.Empty, v => Test.Id = v); }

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

    /// <summary>True for a numeric test (shows the formula, unit, decimals and limits).</summary>
    public bool IsNumeric => !Test.IsChecklist;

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
}
