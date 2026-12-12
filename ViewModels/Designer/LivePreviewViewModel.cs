using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The live preview of the test designer: the testing dialog's own test card for the test being edited, fed by sample
/// readings through <see cref="SuiteTestEvaluator"/> (by way of a throwaway testing dialog view model that is never shown or
/// saved). A table of other results stands in for the tests a formula reads as <c>{test.…}</c>, and the unit attributes
/// stand in for <c>{unit.…}</c>; a unit picker fills them from a real unit. Nothing here throws to the page: a problem shows as
/// the card's own status.
/// </summary>
public sealed partial class LivePreviewViewModel : ViewModelBase
{
    /// <summary>How many readings an "n" input (or an input with an unreadable rule) gets as a sample.</summary>
    private const int SampleOpenReadings = 3;

    /// <summary>The unit modality that is used for the unit attributes when the suite has none.</summary>
    private readonly string? _modality;

    private readonly SuiteTest _test;
    private readonly SuiteDefinition? _definition;

    /// <summary>The throwaway testing dialog view model behind the card (kept alive here; the card only holds it as its owner).</summary>
    private TestSessionEditorViewModel? _owner;

    /// <summary>The sample reading each reading box was given by this view model the last time, by flat key (<c>id</c> or <c>id#n</c>): a box still showing it has not been typed over.</summary>
    private Dictionary<string, string> _defaults = new(StringComparer.OrdinalIgnoreCase);

    private MakeModelChoices _choices = new(Array.Empty<(string, string)>());
    private UnitSampleRow? _makeRow;
    private UnitSampleRow? _modelRow;
    private string _lastMake = string.Empty;
    private int _suspend;
    private string? _error;
    private TestEntryViewModel? _card;
    private IReadOnlyList<UnitChoice>? _unitChoices;

    /// <summary>Creates the preview for one test of a suite definition.</summary>
    /// <param name="test">The test being edited (read live; call <see cref="Refresh"/> after every edit).</param>
    /// <param name="definition">The suite definition the test belongs to, for its suite constants and the other tests; null when there is none.</param>
    /// <param name="modality">The suite's unit modality, which decides the unit attributes; null when unknown.</param>
    public LivePreviewViewModel(SuiteTest test, SuiteDefinition? definition, string? modality)
    {
        _test = test;
        _definition = definition;
        _modality = modality;
        foreach (var (key, info) in UnitAttributeReader.KeysFor(modality))
            UnitSamples.Add(new UnitSampleRow(key, info.Label, info.Kind, OnSampleChanged));
        Attempt(() => _choices = MakeModelChoices.ForModality(modality), "The makes and models could not be listed for the live preview.");
        _makeRow = UnitSamples.FirstOrDefault(r => r.Key == "make");
        _modelRow = UnitSamples.FirstOrDefault(r => r.Key == "model");
        if (_choices.Makes.Count == 0) _makeRow = _modelRow = null;
        SyncChoiceOptions(clearStaleModel: false);
        Refresh();
    }

    /// <summary>The test card bound by the pane; null when the card cannot be built.</summary>
    public TestEntryViewModel? Card
    {
        get => _card;
        private set
        {
            if (ReferenceEquals(_card, value)) return;
            if (_card is not null) _card.PropertyChanged -= OnCardPropertyChanged;
            _card = value;
            if (_card is not null) _card.PropertyChanged += OnCardPropertyChanged;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasCard));
            OnPropertyChanged(nameof(SummaryText));
            OnPropertyChanged(nameof(Trace));
            OnPropertyChanged(nameof(HasTrace));
        }
    }

    /// <summary>True when there is a card to show.</summary>
    public bool HasCard => _card is not null;

    /// <summary>One row for each other test of the definition that this test's formula or limits read as <c>{test.id…}</c>: its sample result, which defaults to 1.</summary>
    public ObservableCollection<OtherResultRow> OtherResults { get; } = new();

    /// <summary>True when the test reads the result of another test, so the table of other results is shown.</summary>
    public bool HasOtherResults => OtherResults.Count > 0;

    /// <summary>The unit attributes of the suite's modality, each with a sample value that formulas read as <c>{unit.key}</c>.</summary>
    public ObservableCollection<UnitSampleRow> UnitSamples { get; } = new();

    /// <summary>True when there are unit attributes to give a sample value.</summary>
    public bool HasUnitSamples => UnitSamples.Count > 0;

    /// <summary>The real units of the suite's modality, for the unit picker; loaded the first time it is read, empty when there are none or they cannot be read.</summary>
    public IReadOnlyList<UnitChoice> UnitChoices => _unitChoices ??= LoadUnitChoices();

    /// <summary>True when there is a real unit to pick, so the unit picker is shown.</summary>
    public bool HasUnitChoices => UnitChoices.Count > 0;

    /// <summary>The unit picked in the unit picker; choosing one fills <see cref="UnitSamples"/> from that unit's real attributes.</summary>
    [ObservableProperty] private UnitChoice? _selectedUnit;

    /// <summary>A one-line summary for the pane header, for example "Result 3.50 mm — Pass".</summary>
    public string SummaryText
    {
        get
        {
            if (_card is null) return string.IsNullOrEmpty(_error) ? "Preview not available" : "Preview not available: " + _error;
            var evaluation = _card.Evaluation;
            if (evaluation.Value is not null && !_card.IsChecklist) return $"Result {_card.ResultText} — {_card.Status}";
            return string.IsNullOrWhiteSpace(evaluation.Detail) ? _card.Status : $"{_card.Status}: {evaluation.Detail}";
        }
    }

    /// <summary>
    /// Rebuilds the card for the current inputs, formula and limits and works it out again with the other results and unit
    /// attributes. Readings typed over the samples are kept for inputs that still exist. Never throws.
    /// </summary>
    public void Refresh()
    {
        _error = Attempt(Rebuild, "The live preview could not be built.");
        if (_error is not null)
        {
            Card = null;
            _owner = null;
        }

        OnPropertyChanged(nameof(SummaryText));
    }

    partial void OnSelectedUnitChanged(UnitChoice? value)
    {
        if (value is null) return;
        IReadOnlyDictionary<string, UnitAttributeValue>? attributes = null;
        Attempt(() => attributes = UnitAttributeReader.ValuesFor(value.Unit), "The unit's attributes could not be read.");

        _suspend++;
        try
        {
            foreach (var row in UnitSamples)
                row.Value = attributes is not null && attributes.TryGetValue(row.Key, out var attribute) ? TextOf(attribute.Value) : string.Empty;
        }
        finally
        {
            _suspend--;
        }

        SyncChoiceOptions(clearStaleModel: false);

        Refresh();
    }

    private void OnSampleChanged()
    {
        if (_suspend != 0) return;
        _suspend++;
        try
        {
            SyncChoiceOptions(clearStaleModel: true);
        }
        finally
        {
            _suspend--;
        }

        Refresh();
    }

    /// <summary>
    /// Fills the Make and Model dropdowns from the reference models of the suite's modality: every make, and the models of the
    /// chosen make. A value that is not a reference model (for example from a real unit) stays in its list so it still shows.
    /// After the person picks another make, a model that does not belong to it is cleared.
    /// </summary>
    private void SyncChoiceOptions(bool clearStaleModel)
    {
        if (_makeRow is null || _modelRow is null) return;
        var make = _makeRow.Value?.Trim() ?? string.Empty;
        var models = _choices.ModelsOf(make);
        if (clearStaleModel && !string.Equals(make, _lastMake, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(_modelRow.Value) && models.Count > 0
            && !models.Contains(_modelRow.Value.Trim(), StringComparer.OrdinalIgnoreCase))
            _modelRow.Value = string.Empty;
        _lastMake = make;
        _makeRow.SetOptions(_choices.Makes);
        _modelRow.SetOptions(models);
    }

    private void OnCardPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TestEntryViewModel.Status) or nameof(TestEntryViewModel.ResultText) or nameof(TestEntryViewModel.Evaluation))
        {
            OnPropertyChanged(nameof(SummaryText));
            OnPropertyChanged(nameof(Trace));
            OnPropertyChanged(nameof(HasTrace));
        }
    }

    /// <summary>
    /// The formula evaluation trace of the sample result (SUI.07, shared block 22): each sub-expression with its value, the result and the
    /// verdict; null for a checklist or when the card cannot be worked out.
    /// </summary>
    public FormulaExplanation? Trace
    {
        get
        {
            if (_owner is null || _card is null || _card.IsChecklist) return null;
            FormulaExplanation? explanation = null;
            Attempt(() => explanation = _owner.Explain(_card), "The formula trace could not be worked out.");
            return explanation;
        }
    }

    /// <summary>True when there is a trace with at least one step or value to show.</summary>
    public bool HasTrace => Trace is { } t && (t.Steps.Count > 0 || t.Values.Count > 0);

    // ------------------------------------------------------------------ building the card

    private void Rebuild()
    {
        var typed = CaptureReadings();
        SyncOtherResults();
        SyncUnitSamples();
        SyncForEachSamples();

        var samples = SampleReadings(typed, out var defaults);
        var others = OtherResults.ToList();

        // The test, then a plain stand-in for each other test a formula reads: carried results give the stand-ins their sample value.
        var tests = new List<ResolvedTest> { new(_test, ResolvedOrigin.Base) };
        foreach (var row in others)
        {
            var real = _definition?.Find(row.Id);
            tests.Add(new ResolvedTest(new SuiteTest
            {
                Id = row.Id, Name = row.Name, Section = real?.Section ?? _test.Section, Kind = SuiteTest.Informational,
                ResultUnit = real?.ResultUnit, Decimals = real?.Decimals ?? 2
            }, ResolvedOrigin.Base));
        }

        var resolved = new ResolvedSuite
        {
            Scope = ResolvedOrigin.Base,
            Constants = _definition?.Constants ?? new List<SuiteConstant>(),
            Pages = _definition?.Pages ?? new List<SuitePage>(),
            Tests = tests
        };

        var unitValues = UnitValues();
        var snapshot = ExpandSample(resolved, UnitAttributeReader.ToSnapshot(unitValues, unitValues.Keys), out resolved);
        var resultTest = ForEachKind is null ? _test
            : resolved.Tests.Select(t => t.Test).FirstOrDefault(t => t.ComponentKey == ForEachExpander.SampleKey && ForEachKinds.BaseId(t.Id) == _test.Id) ?? _test;
        var session = new TestSession
        {
            UnitType = _modality ?? string.Empty,
            ProtocolName = "Live preview",
            FormulaRules = FormulaRuleSets.NewestStored,
            // A retest holds only the tests it has a stored result for, and reads the others from carried results: that is how the other results get in.
            RetestOfSessionId = 1,
            UnitAttributes = snapshot,
            Results = { new TestResult { TestId = resultTest.Id, TestName = resultTest.Name, Inputs = samples } }
        };
        foreach (var row in others)
        {
            var number = NumberOf(row.Value);
            session.CarriedResults.Add(new TestResult
            {
                TestId = row.Id, TestName = row.Name, ResultValue = number,
                Status = number is null ? TestStatus.Incomplete : TestStatus.Pass
            });
        }

        foreach (var page in resolved.Pages)
            foreach (var (key, value) in PageDemoData.Fill(page)) samples[key] = value;
        var owner = new TestSessionEditorViewModel(new DialogManager(), new Sites(), new Units { Modality = _modality }, resolved, session, mode: SessionMode.Trial);
        owner.MakePreviewPagesReadOnly();
        // The throwaway dialog is never saved: it must not be what the crash handler saves as a draft.
        CrashHandler.UnregisterDraftSaver(owner);

        _owner = owner;
        _defaults = defaults;
        Card = owner.Tests.FirstOrDefault();
        OnPropertyChanged(nameof(HasOtherResults));
        OnPropertyChanged(nameof(HasUnitSamples));
    }

    /// <summary>The text now in each reading box of the current card, by flat key (<c>id</c> or <c>id#n</c>).</summary>
    private Dictionary<string, string?> CaptureReadings()
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (_card is null) return result;
        foreach (var input in _card.Inputs)
            for (var i = 0; i < input.Readings.Count; i++)
                result[input.IsMultiReading ? ReadingKeys.Key(input.Input.Id, i + 1) : input.Input.Id] = input.Readings[i].Value;
        return result;
    }

    /// <summary>
    /// The sample readings of the test: what was typed over a sample is kept, anything else gets the input's target when it
    /// has one, else 1 (every reading of a multi-reading input); a checklist item gets Pass.
    /// </summary>
    private Dictionary<string, string?> SampleReadings(IReadOnlyDictionary<string, string?> typed, out Dictionary<string, string> defaults)
    {
        var samples = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in _test.Inputs)
        {
            if (string.IsNullOrWhiteSpace(input.Id)) continue;
            var count = _test.IsChecklist || !input.IsMultiReading ? 1 : Math.Clamp(input.FixedReadingCount ?? SampleOpenReadings, 1, ReadingKeys.MaxOpenReadings);
            var sample = _test.IsChecklist ? TestStatus.ItemPass : (input.Nominal ?? 1).ToString(CultureInfo.CurrentCulture);
            for (var i = 1; i <= count; i++)
            {
                var key = !_test.IsChecklist && input.IsMultiReading ? ReadingKeys.Key(input.Id, i) : input.Id;
                var kept = typed.TryGetValue(key, out var text) && (!_defaults.TryGetValue(key, out var was) || text != was);
                defaults[key] = sample;
                samples[key] = kept ? text : sample;
            }
        }

        return samples;
    }

    // ------------------------------------------------------------------ other results

    /// <summary>The ids of the other tests this test reads, in the order they first appear in its formula and limits and in the definition.</summary>
    private List<string> ReadTestIds()
    {
        var ids = new List<string>();
        foreach (var text in new[] { _test.Formula, _test.Limits?.Min, _test.Limits?.Max, _test.Limits?.Pass })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            var parsed = FormulaParser.Parse(text);
            if (parsed.Root is null) continue;
            foreach (var id in FormulaWalker.TestIds(parsed.Root))
            {
                if (string.Equals(id, _test.Id, StringComparison.Ordinal) || _definition?.Find(id) is null) continue;
                if (!ids.Contains(id, StringComparer.Ordinal)) ids.Add(id);
            }
        }

        return ids;
    }

    private void SyncOtherResults()
    {
        var wanted = ReadTestIds();
        for (var i = OtherResults.Count - 1; i >= 0; i--)
            if (!wanted.Contains(OtherResults[i].Id, StringComparer.Ordinal)) OtherResults.RemoveAt(i);
        foreach (var id in wanted)
        {
            var name = _definition?.Find(id)?.Name;
            if (string.IsNullOrWhiteSpace(name)) name = id;
            var existing = OtherResults.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.Ordinal));
            if (existing is null) OtherResults.Add(new OtherResultRow(id, name, "1", OnSampleChanged));
            else existing.Name = name;
        }
    }

    // ------------------------------------------------------------------ unit attributes

    private void SyncUnitSamples()
    {
        var used = UnitAttributeReader.UsedKeys(new SuiteDefinition { Tests = { _test } });
        foreach (var row in UnitSamples) row.IsUsed = used.Contains(row.Key);
    }

    private Dictionary<string, UnitAttributeValue> UnitValues()
    {
        var values = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);
        foreach (var row in UnitSamples) values[row.Key] = new UnitAttributeValue(row.Label, ValueOf(row));
        return values;
    }

    private static FormulaValue? ValueOf(UnitSampleRow row)
    {
        var text = row.Value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        switch (row.Kind)
        {
            case UnitAttributeKind.Number:
                return NumberOf(text) is { } number ? FormulaValue.Of(number) : null;
            case UnitAttributeKind.List:
                return ReferenceModelSchema.NumbersOf(text) is { Count: > 0 } list ? FormulaValue.Of(list) : null;
            case UnitAttributeKind.Boolean:
                return text.ToLowerInvariant() switch
                {
                    "yes" or "true" or "y" => FormulaValue.Of(true),
                    "no" or "false" or "n" => FormulaValue.Of(false),
                    _ => null
                };
            default:
                return FormulaValue.Of(text);
        }
    }

    private static double? NumberOf(string? text) =>
        ReadingKeys.ParseNumber(text) ?? (TestFormat.TryParse(text, out var number) && double.IsFinite(number) ? number : null);

    private static string TextOf(FormulaValue? value) => value switch
    {
        null => string.Empty,
        { IsBoolean: true } v => v.Boolean ? "Yes" : "No",
        { IsText: true } v => v.Text,
        { IsNumber: true } v => v.Number.ToString(CultureInfo.CurrentCulture),
        _ => string.Empty
    };

    private IReadOnlyList<UnitChoice> LoadUnitChoices()
    {
        var modality = Modalities.Normalize(_modality);
        if (modality is null) return Array.Empty<UnitChoice>();
        IReadOnlyList<UnitChoice> choices = Array.Empty<UnitChoice>();
        Attempt(() => choices = EquipmentManager.GetUnits()
            .Where(u => string.Equals(Modalities.Normalize(u.Modality), modality, StringComparison.OrdinalIgnoreCase))
            .Select(u => new UnitChoice(u))
            .OrderBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList(), "The units could not be listed for the live preview.");
        return choices;
    }
}

/// <summary>One sample result of another test that the test being edited reads as <c>{test.id…}</c>.</summary>
public sealed partial class OtherResultRow : ObservableObject
{
    private readonly Action? _changed;

    /// <summary>Creates a row.</summary>
    /// <param name="id">The id of the other test.</param>
    /// <param name="name">The name of the other test.</param>
    /// <param name="value">The sample result as text.</param>
    /// <param name="changed">Runs after the value is edited, so the preview works the test out again.</param>
    public OtherResultRow(string id, string name, string value = "1", Action? changed = null)
    {
        Id = id;
        _name = name;
        _value = value;
        _changed = changed;
    }

    /// <summary>The id of the other test.</summary>
    public string Id { get; }

    /// <summary>The name of the other test.</summary>
    [ObservableProperty] private string _name;

    /// <summary>The sample result of the other test, as text a person can edit; the preview works the test out again after each edit.</summary>
    [ObservableProperty] private string _value;

    partial void OnValueChanged(string value) => _changed?.Invoke();
}

/// <summary>One unit attribute of the suite's modality with a sample value, read by formulas as <c>{unit.key}</c>.</summary>
public sealed partial class UnitSampleRow : ObservableObject
{
    private readonly Action? _changed;

    /// <summary>Creates a row with no value.</summary>
    /// <param name="key">The attribute key a formula uses.</param>
    /// <param name="label">The field label shown to the person.</param>
    /// <param name="kind">Whether the attribute is a number, a yes or no, or text.</param>
    /// <param name="changed">Runs after the value is edited, so the preview works the test out again.</param>
    public UnitSampleRow(string key, string label, UnitAttributeKind kind = UnitAttributeKind.Text, Action? changed = null)
    {
        Key = key;
        Label = label;
        Kind = kind;
        _changed = changed;
    }

    /// <summary>The attribute key a formula uses, as in <c>{unit.make}</c>.</summary>
    public string Key { get; }

    /// <summary>The field label shown to the person.</summary>
    public string Label { get; }

    /// <summary>Whether the attribute is a number, a yes or no, or text.</summary>
    public UnitAttributeKind Kind { get; }

    /// <summary>The values a dropdown offers for this attribute (Make and Model); empty when the attribute is typed in a text box.</summary>
    public ObservableCollection<string> Options { get; } = new();

    /// <summary>True when the attribute is picked from <see cref="Options"/> instead of typed.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsText))] private bool _isChoice;

    /// <summary>True when the attribute is typed in a text box.</summary>
    public bool IsText => !IsChoice;

    /// <summary>The dropdown's selected value. A dropdown clears it while its list is rebuilt; that is ignored here.</summary>
    public string? SelectedOption
    {
        get => Value;
        set
        {
            if (value is not null) Value = value;
        }
    }

    /// <summary>Makes the attribute a dropdown of <paramref name="options"/>, plus the current value when it is not one of them.</summary>
    public void SetOptions(IEnumerable<string> options)
    {
        var wanted = options.ToList();
        var current = Value?.Trim();
        if (!string.IsNullOrEmpty(current) && !wanted.Contains(current, StringComparer.OrdinalIgnoreCase)) wanted.Insert(0, current);
        IsChoice = true;
        if (!Options.SequenceEqual(wanted))
        {
            Options.Clear();
            foreach (var option in wanted) Options.Add(option);
        }

        OnPropertyChanged(nameof(SelectedOption));
    }

    /// <summary>The hint in an empty box: what kind of value the attribute takes.</summary>
    public string Placeholder => Kind switch
    {
        UnitAttributeKind.Number => "Number",
        UnitAttributeKind.Boolean => "Yes or No",
        UnitAttributeKind.List => "Numbers separated by ;",
        _ => IsChoice ? "Pick one" : "Text"
    };

    /// <summary>True when the test being edited reads this attribute.</summary>
    [ObservableProperty] private bool _isUsed;

    /// <summary>The sample value as text a person can edit; empty means the unit has no value (a formula that reads it is Incomplete).</summary>
    [ObservableProperty] private string? _value;

    partial void OnValueChanged(string? value)
    {
        OnPropertyChanged(nameof(SelectedOption));
        _changed?.Invoke();
    }
}

/// <summary>A real unit in the unit picker of the live preview.</summary>
public sealed class UnitChoice
{
    /// <summary>Creates a choice for a unit.</summary>
    /// <param name="unit">The unit.</param>
    public UnitChoice(Units unit)
    {
        Unit = unit;
        var parts = new[] { unit.Make, unit.Model }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList();
        if (!string.IsNullOrWhiteSpace(unit.SerialNumber)) parts.Add("S/N " + unit.SerialNumber.Trim());
        Label = parts.Count > 0 ? string.Join(" ", parts) : $"Unit {unit.id}";
    }

    /// <summary>The unit.</summary>
    public Units Unit { get; }

    /// <summary>The make, model and serial number, for the picker.</summary>
    public string Label { get; }

    /// <inheritdoc />
    public override string ToString() => Label;
}
