using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels.PastResults;

/// <summary>A test a report line can be; a null test is none yet.</summary>
public sealed record ReportTestOption(SuiteTest Test)
{
    public string Label => string.IsNullOrWhiteSpace(Test.ResultUnit) ? Test.Name : $"{Test.Name} ({Test.ResultUnit})";

    public override string ToString() => Label;
}

/// <summary>One result line of a provider's report (Q38): its text with the page, what was read from it, and the person's corrections and confirmation.</summary>
public sealed partial class ReportLineRow : ObservableObject
{
    private readonly Action _confirmChanged;
    private readonly (string? Test, string Value, string Unit, string? Status, string Min, string Max) _read;

    public ReportLineRow(int number, ReportResult? read, IReadOnlyList<ReportTestOption> tests, Action confirmChanged)
    {
        Number = number;
        Read = read;
        Tests = tests;
        _confirmChanged = confirmChanged;
        _selectedTest = read?.TestId is { } id ? tests.FirstOrDefault(t => string.Equals(t.Test.Id, id, StringComparison.OrdinalIgnoreCase)) : null;
        _value = read?.Value ?? string.Empty;
        _unitText = read?.ResultUnit ?? string.Empty;
        _status = read?.Status;
        _limitMin = read?.LimitMin ?? string.Empty;
        _limitMax = read?.LimitMax ?? string.Empty;
        _read = Entered;
    }

    public int Number { get; }

    /// <summary>What was read from the report; null for a line the person added.</summary>
    public ReportResult? Read { get; }

    public IReadOnlyList<ReportTestOption> Tests { get; }

    public static IReadOnlyList<string> Statuses { get; } = new[] { TestStatus.Pass, TestStatus.Fail, TestStatus.Recorded, TestStatus.NotPerformed };

    public bool IsMatched => Read is { IsMatched: true };

    public bool IsCheck => Read is { IsMatched: false };

    public string StateText => Read is null ? "Added" : IsMatched ? "Matched" : "Check";

    public string SourceText => Read is { } r ? $"Page {r.Page}: {r.Source}" : "Added by hand";

    public string ChecksText => Read is { } r ? string.Join(" ", r.Checks) : string.Empty;

    public bool HasChecks => ChecksText.Length > 0;

    [ObservableProperty] private ReportTestOption? _selectedTest;
    [ObservableProperty] private string _value;
    [ObservableProperty] private string _unitText;
    [ObservableProperty] private string? _status;
    [ObservableProperty] private string _limitMin;
    [ObservableProperty] private string _limitMax;

    /// <summary>The person looked at the line and says it is right. Only confirmed lines are imported.</summary>
    [ObservableProperty] private bool _isConfirmed;

    partial void OnIsConfirmedChanged(bool value) => _confirmChanged();

    private (string?, string, string, string?, string, string) Entered => (SelectedTest?.Test.Id, Value.Trim(), UnitText.Trim(), Status, LimitMin.Trim(), LimitMax.Trim());

    private bool IsCorrected => Entered != _read;

    /// <summary>The line as the preview checks it. Its note keeps the report's own text, so a person can always compare.</summary>
    internal PastResultLine ToLine(ReportSectionRow section) => new(Number)
    {
        UnitId = section.SelectedUnit?.Id, Unit = section.SelectedUnit?.Label, Date = section.DateText.NullIfBlank(), Physicist = section.Physicist.NullIfBlank(), Overall = section.Overall.NullIfBlank(),
        Test = Read?.TestText ?? SelectedTest?.Test.Name, TestId = SelectedTest?.Test.Id, Value = Value.NullIfBlank(), ResultUnit = UnitText.NullIfBlank(), Status = Status,
        LimitMin = LimitMin.NullIfBlank(), LimitMax = LimitMax.NullIfBlank(),
        Note = Read is { } r ? $"Report page {r.Page}: \"{(r.Source.Length > 200 ? r.Source[..200] + "…" : r.Source)}\".{(IsCorrected ? " Corrected by hand." : string.Empty)}" : "Typed by hand from the report."
    };
}

/// <summary>One unit on one test day of the report: the facts to confirm and its result lines.</summary>
public sealed partial class ReportSectionRow : ObservableObject
{
    /// <summary>The lines shown at first, and added by Show More.</summary>
    public const int PageSize = 40;

    private readonly Func<int, PastSuite> _suiteOf;
    private readonly Func<int> _nextNumber;
    private readonly Action _changed;
    private readonly List<ReportLineRow> _lines = new();
    private int _shown = PageSize;

    public ReportSectionRow(ReportSection section, IReadOnlyList<PastUnit> units, Func<int, PastSuite> suiteOf, Func<int> nextNumber, Action changed)
    {
        Section = section;
        Units = units;
        _suiteOf = suiteOf;
        _nextNumber = nextNumber;
        _changed = changed;
        _selectedUnit = section.Unit is { } unit ? units.FirstOrDefault(u => u.Id == unit.Id) : null;
        _dateText = section.DateText ?? string.Empty;
        _physicist = section.Physicist ?? string.Empty;
        _overall = section.Overall ?? string.Empty;
        ReadLines();
    }

    public ReportSection Section { get; }

    public IReadOnlyList<PastUnit> Units { get; }

    public bool IsMatched => Section.IsMatched;

    public bool IsCheck => !Section.IsMatched;

    public string StateText => IsMatched ? "Matched" : "Check";

    public string ChecksText => string.Join(" ", Section.Checks);

    public bool HasChecks => Section.Checks.Count > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Title))] private PastUnit? _selectedUnit;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Title))] private string _dateText;
    [ObservableProperty] private string _physicist;
    [ObservableProperty] private string _overall;

    /// <summary>The person says that the unit, the date and the names are right.</summary>
    [ObservableProperty] private bool _isConfirmed;

    /// <summary>"Siemens Ysio (S/N SN-1) · 2021-03-04", or the serial number of the report while no unit is chosen.</summary>
    public string Title => $"{SelectedUnit?.Label ?? Section.SerialText ?? "Unit not known"} · {(DateText.NullIfBlank() ?? "no date")}";

    public string LinesText => _lines.Count == 0 ? "No result lines" : $"{_lines.Count.Plural("result line")} · {_lines.Count(l => l.IsConfirmed)} confirmed";

    /// <summary>"14 more lines have numbers but name no test of this unit."</summary>
    [ObservableProperty] private string? _otherText;

    /// <summary>Why the unit's lines can't be matched (no unit chosen, no suite), or null.</summary>
    [ObservableProperty] private string? _problem;

    public IReadOnlyList<ReportLineRow> Lines => _lines;

    public ObservableCollection<ReportLineRow> ShownLines { get; } = new();

    public bool HasMore => _lines.Count > _shown;

    public string MoreText => $"Show {Math.Min(PageSize, _lines.Count - _shown).Plural("more line")}";

    partial void OnIsConfirmedChanged(bool value) => _changed();

    /// <summary>Another unit can have other tests: the report's lines are read again, and have to be confirmed again.</summary>
    partial void OnSelectedUnitChanged(PastUnit? value)
    {
        IsConfirmed = false;
        ReadLines();
        _changed();
    }

    partial void OnDateTextChanged(string value) => IsConfirmed = false;

    partial void OnPhysicistChanged(string value) => IsConfirmed = false;

    partial void OnOverallChanged(string value) => IsConfirmed = false;

    private void ReadLines()
    {
        _lines.Clear();
        Problem = SelectedUnit is null ? "Choose the unit. Its results are then matched to the tests of its suite." : null;
        OtherText = null;
        if (SelectedUnit is { } unit)
        {
            var suite = _suiteOf(unit.Id);
            if (suite.Tests.Count == 0) Problem = suite.Problem ?? $"No test suite is released for {unit.Modality}.";
            else
            {
                var found = ProviderReportLines.Match(Section.Body, suite.Tests);
                var tests = OptionsOf(suite);
                _lines.AddRange(found.Results.Select(r => new ReportLineRow(r.Line, r, tests, LineConfirmed)));
                if (found.OtherLines > 0) OtherText = $"{found.OtherLines.Plural("more line")} {found.OtherLines.PluralWord("has", "have")} numbers but {found.OtherLines.PluralWord("names", "name")} no test of this unit. Compare with the report, and add what is missing.";
            }
        }

        ShowLines();
    }

    private static IReadOnlyList<ReportTestOption> OptionsOf(PastSuite suite) => suite.Tests.Select(t => new ReportTestOption(t)).ToList();

    private void LineConfirmed()
    {
        OnPropertyChanged(nameof(LinesText));
        _changed();
    }

    private void ShowLines()
    {
        ShownLines.Clear();
        foreach (var line in _lines.Take(_shown)) ShownLines.Add(line);
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(MoreText));
        OnPropertyChanged(nameof(LinesText));
    }

    [RelayCommand]
    private void ShowMore()
    {
        _shown += PageSize;
        ShowLines();
    }

    /// <summary>Add Line: a result the reader did not find, typed from the report.</summary>
    [RelayCommand]
    private void AddLine()
    {
        if (SelectedUnit is not { } unit || _suiteOf(unit.Id) is not { Tests.Count: > 0 } suite) return;
        _lines.Add(new ReportLineRow(_nextNumber(), null, OptionsOf(suite), LineConfirmed));
        _shown = Math.Max(_shown, _lines.Count);
        ShowLines();
    }

    /// <summary>Confirm All Matched: the unit and date when they are Matched, and every Matched line. A Check is confirmed one by one.</summary>
    [RelayCommand]
    private void ConfirmMatched()
    {
        if (IsMatched) IsConfirmed = true;
        foreach (var line in _lines.Where(l => l.IsMatched)) line.IsConfirmed = true;
    }
}
