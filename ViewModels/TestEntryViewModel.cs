using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One test in the testing dialog: its inputs, live result and notes.</summary>
public partial class TestEntryViewModel : ObservableObject
{
    private readonly TestSessionEditorViewModel _owner;

    public TestEntryViewModel(TestSessionEditorViewModel owner, TestDefinition definition, int index, TestResult? stored,
        bool isFirstInSection, TestResult? previous = null, SuiteTest? suiteTest = null, bool? notPerformed = null)
    {
        _owner = owner;
        SuiteTest = suiteTest;
        Definition = definition;
        Index = index;
        IsFirstInSection = isFirstInSection;
        _notes = stored?.Notes;
        _notPerformed = notPerformed ?? (stored?.Status == TestStatus.NotPerformed);
        PreviousValue = previous?.ResultValue;
        PreviousResult = previous;
        PreviousStatus = previous?.Status;
        LoadStoredExtras(stored);

        var values = stored?.Inputs ?? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var first = true;
        foreach (var input in definition.Inputs)
        {
            // A suite test has a target wherever an input has a nominal value; a protocol's method decides for the whole test.
            Inputs.Add(new TestInputViewModel(this, definition, input, values, first,
                suiteTest is null ? null : !suiteTest.IsChecklist && input.Nominal is not null,
                suiteTest?.Inputs.FirstOrDefault(i => string.Equals(i.Id, input.Id, StringComparison.OrdinalIgnoreCase))));
            first = false;
        }

        Evaluate();
    }

    /// <summary>This test's result at the previous completed test (null when there was none or it had no value).</summary>
    public double? PreviousValue { get; }

    /// <summary>The previous completed result of this test itself (its readings), or null.</summary>
    internal TestResult? PreviousResult { get; }

    public string? PreviousStatus { get; }

    public bool HasPrevious => PreviousValue is not null || PreviousStatus is not null;

    public string PreviousText => HasPrevious ? $"Previous: {PreviousShortText}" : string.Empty;

    /// <summary>The previous value without its label ("0.40 HU", or the previous status): the card labels it itself.</summary>
    public string PreviousShortText => PreviousValue is { } v
        ? $"{Definition.FormatResult(v)} {Definition.ResultUnit}".Trim()
        : PreviousStatus ?? string.Empty;

    /// <summary>
    /// The test card is one row: a single input with one reading and no target, so its box sits in the card's row
    /// beside the limits and the result (layout only).
    /// </summary>
    public bool IsSingleRow => Inputs.Count == 1 && !Inputs[0].IsMultiReading && !Inputs[0].HasTarget;

    /// <summary>The card lists its inputs as one compact line each, under the card's row (layout only).</summary>
    public bool HasReadingLines => Inputs.Count > 0 && !IsSingleRow;

    /// <summary>
    /// The result moved more than the test's change flag (10 % unless the suite test sets <see cref="SuiteTest.ChangeFlagPercent"/>)
    /// from the previous test. Still judged against the limits: this only asks for a second look, because a large change within
    /// limits is often drift, a set-up difference or a typo.
    /// </summary>
    public bool IsSharpChange => !IsChecklist &&
        TestSessionFactory.IsSharpChange(PreviousValue, Evaluation.Value, TestSessionFactory.DriftThresholdOf(SuiteTest?.ChangeFlagPercent));

    public string ChangeText => IsSharpChange && PreviousValue is { } p && Evaluation.Value is { } v && Math.Abs(p) > double.Epsilon
        ? $"Changed {(v - p) / Math.Abs(p):+0%;-0%} since the previous test: check the set-up and the reading"
        : string.Empty;

    /// <summary>
    /// Copies the stored readings of an earlier result into the readings that are still empty, matching by input id and
    /// reading index (an "n" input grows as needed). Returns how many were filled.
    /// </summary>
    internal int FillFrom(TestResult earlier)
    {
        var filled = 0;
        foreach (var input in Inputs)
        {
            var copied = 0;
            var slots = input.IsOpenEnded ? ReadingKeys.MaxOpenReadings : input.Readings.Count;
            for (var index = 1; index <= slots; index++)
            {
                var value = input.EarlierReading(earlier, index);
                if (string.IsNullOrWhiteSpace(value)) continue;
                if (input.ReadingAt(index) is not { } reading || !reading.IsEmpty) continue;
                reading.Value = value;
                copied++;
            }

            if (copied > 0 && SuiteTest is not null && input.HasTarget &&
                earlier.Inputs.TryGetValue(TestEvaluator.TargetKey(input.Input.Id), out var target) && !string.IsNullOrWhiteSpace(target))
                input.Target = target;
            filled += copied;
        }

        return filled;
    }

    public TestDefinition Definition { get; }
    public int Index { get; }
    public bool IsFirstInSection { get; }
    public string Section => Definition.Section;
    public string SectionHeader => Definition.Section.ToUpperInvariant();
    public string Name => Definition.Name;
    public string Number => (Index + 1).ToString(CultureInfo.CurrentCulture);
    public string? Criteria => Definition.Criteria;
    public string? Reference => Olympus_2.Models.Documents.DocumentReference.Readable(Definition.Reference);
    public bool HasReference => !string.IsNullOrWhiteSpace(Definition.Reference);

    /// <summary>The limits in words: evaluated ones for a suite test that has them, else the definition's.</summary>
    public string LimitText
    {
        get
        {
            if (SuiteResult is { } result && (result.LimitMin is not null || result.LimitMax is not null))
                return TestFormat.Limits(result.LimitMin, result.LimitMax, Definition.Decimals, Definition.ResultUnit, IsChecklist,
                    result.LimitMinExclusive, result.LimitMaxExclusive);
            if (!string.IsNullOrWhiteSpace(SuiteTest?.Limits?.Pass) && !string.IsNullOrWhiteSpace(Criteria)) return Criteria;
            return IsInformational ? string.Empty : Definition.LimitText;
        }
    }

    /// <summary>True for an Informational test: a value and no limits, shown as Recorded.</summary>
    public bool IsInformational => SuiteTest?.IsInformational == true;

    /// <summary>False for an Informational test, which has no limits to show.</summary>
    public bool HasLimits => !IsInformational;

    /// <summary>The suite test behind this entry; null on the protocol path.</summary>
    public SuiteTest? SuiteTest { get; }

    /// <summary>The latest result from the formula engine; null on the protocol path.</summary>
    public SuiteTestResult? SuiteResult { get; private set; }

    /// <summary>True when the test is Not performed only because a test it needs was not performed. It clears when that test gets a result.</summary>
    public bool IsPropagatedNotPerformed => SuiteResult?.PropagatedFrom is not null || SuiteResult?.NotApplicable == true;

    /// <summary>Why the test is Not performed when it was propagated (the E307 message), or empty.</summary>
    public string NotPerformedReason => IsPropagatedNotPerformed ? Evaluation.Detail : string.Empty;

    /// <summary>Takes the formula engine's result for this test.</summary>
    internal void ApplySuiteResult(SuiteTestResult result)
    {
        var missingBefore = MissingFeature;
        SuiteResult = result;
        Evaluation = result.Evaluation;
        OnPropertyChanged(nameof(LimitText));
        OnPropertyChanged(nameof(IsPropagatedNotPerformed));
        OnPropertyChanged(nameof(NotPerformedReason));
        OnPropertyChanged(nameof(AppliesNotice));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(HasDetail));
        RaiseVerdictsChanged();
        RefreshMissingFeature(missingBefore);
    }

    public bool IsChecklist => Definition.IsChecklist;
    public bool HasTargets => SuiteTest is null ? Definition.HasTargets : Inputs.Any(i => i.HasTarget);
    public bool CanEdit => _owner.CanEdit;
    public bool IsReadOnly => _owner.IsReadOnly;

    public ObservableCollection<TestInputViewModel> Inputs { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNotes), nameof(ShowAddNote))] private string? _notes;
    [ObservableProperty] private bool _notPerformed;

    partial void OnNotPerformedChanged(bool value) { _owner.RefreshAllPageVisibility(); Evaluate(); }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(ResultText), nameof(Detail), nameof(HasDetail), nameof(IsPass),
        nameof(IsFail), nameof(IsRecorded), nameof(IsPending), nameof(IsSharpChange), nameof(ChangeText), nameof(ShowFindingPicker),
        nameof(ShowFailActions), nameof(AttemptsText), nameof(IsMarginal), nameof(MarginText), nameof(ShowRepeatMarginal),
        nameof(SparkPoints), nameof(HistoryText), nameof(WhyText), nameof(HasUncertainty), nameof(UncertaintyText),
        nameof(IsMarginalFail), nameof(MarginalFailText), nameof(ScatterTooWide), nameof(ScatterText), nameof(CanTakeAnotherReading))]
    private TestEvaluation _evaluation = new(null, TestStatus.Incomplete, string.Empty);

    public string Status => Evaluation.Status;
    public bool IsPass => Status == TestStatus.Pass;
    public bool IsFail => Status == TestStatus.Fail;

    /// <summary>The test has a value and no pass/fail judgement (shown with the Recorded badge).</summary>
    public bool IsRecorded => Status == TestStatus.Recorded;

    public bool IsPending => !IsPass && !IsFail && !IsRecorded;

    public string ResultText => Evaluation.Value is { } v
        ? $"{Definition.FormatResult(v)} {Definition.ResultUnit}".Trim()
        : IsFeatureMissing ? "N/A" : IsChecklist ? Evaluation.Detail : "—";

    public string Detail => IsChecklist || IsPropagatedNotPerformed ? string.Empty : Evaluation.Detail;
    public bool HasDetail => Detail.Length > 0;

    internal void Evaluate()
    {
        if (SuiteTest is not null)
        {
            _owner.ReevaluateFrom(this);
            return;
        }

        Evaluation = TestEvaluator.Evaluate(Definition, Values(), NotPerformed);
        _owner.UpdateSummary();
    }

    internal Dictionary<string, string?> Values()
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in Inputs) input.WriteTo(values);
        _owner.AppendPageValues(this, values);
        return values;
    }

    [RelayCommand]
    private void ShowWalkthrough() => _owner.ShowWalkthrough(Index);

    public TestResult ToResult()
    {
        if (SuiteResult is { } suiteResult)
            return WithExtras(new TestResult
            {
                TestId = Definition.Id,
                TestName = Definition.Name,
                Section = Definition.Section,
                Method = Definition.Method,
                ResultValue = suiteResult.StoredValue,
                ResultUnit = Definition.ResultUnit,
                Decimals = Definition.Decimals,
                Status = suiteResult.Evaluation.Status,
                LimitMin = suiteResult.LimitMin,
                LimitMax = suiteResult.LimitMax,
                LimitMinExclusive = suiteResult.LimitMinExclusive,
                LimitMaxExclusive = suiteResult.LimitMaxExclusive,
                Notes = Notes.NullIfBlank(),
                Inputs = Values(),
                Verdicts = suiteResult.StoredValue is null ? new() : suiteResult.Verdicts.ToList()
            });

        var evaluation = TestEvaluator.Evaluate(Definition, Values(), NotPerformed);
        return WithExtras(new TestResult
        {
            TestId = Definition.Id,
            TestName = Definition.Name,
            Section = Definition.Section,
            Method = Definition.Method,
            ResultValue = evaluation.Value is { } v ? Math.Round(v, Math.Clamp(Definition.Decimals + 2, 0, 8)) : null,
            ResultUnit = Definition.ResultUnit,
            Decimals = Definition.Decimals,
            Status = evaluation.Status,
            LimitMin = Definition.Limits?.Min,
            LimitMax = Definition.Limits?.Max,
            Notes = Notes.NullIfBlank(),
            Inputs = Values()
        });
    }
}
