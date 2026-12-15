using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

// Q40: the measurement uncertainty shown beside a result. It needs a ticked test instrument with a calibration uncertainty on record; the
// result, its limits and its status never change because of it.
public partial class TestSessionEditorViewModel
{
    private bool _uncertaintyReady;

    /// <summary>
    /// On an amendment: each test's readings and uncertainty as stored. Only a test whose readings changed since then, or that reads such a
    /// test, gets a new uncertainty; every other one keeps the stored one, also when that is none. Null for a new test or a draft.
    /// </summary>
    private Dictionary<string, (string Readings, ResultUncertainty? Uncertainty)>? _storedUncertainty;

    /// <summary>Called once the dialog is set up.</summary>
    private void InitUncertainty()
    {
        if (KeepsComplete) _storedUncertainty = _suiteEntries.ToDictionary(e => e.Key, e => (ReadingsOf(e.Value), e.Value.Uncertainty), StringComparer.Ordinal);
        _uncertaintyReady = true;
        if (!IsReadOnly && !KeepsComplete) RefreshUncertainty();
    }

    /// <summary>The test's readings, with those of the pages it reads, in one text to compare (no reserved keys and no page revisions).</summary>
    private static string ReadingsOf(TestEntryViewModel entry) =>
        string.Join('\n', entry.Values().Where(v => !string.IsNullOrWhiteSpace(v.Value) && v.Key[0] != ':' && !v.Key.EndsWith("#rev", StringComparison.Ordinal))
            .OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"{v.Key}={v.Value}"));

    /// <summary>The tests an amendment changed: other readings than stored, and the tests that read them.</summary>
    private HashSet<string> AmendedTests() =>
        _suiteEntries.Where(e => _storedUncertainty![e.Key].Readings != ReadingsOf(e.Value)).SelectMany(e => _graph!.AffectedBy(e.Key).Append(e.Key))
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>The ticked instruments with a calibration uncertainty.</summary>
    private List<UncertaintyInstrument> UncertaintyInstruments() =>
        SessionEquipment.Instruments.Where(i => i.IsSelected && i.Instrument is not null)
            .Select(i => new UncertaintyInstrument(i.Instrument!.Name, CalibrationUncertainty.Of(i.Instrument)))
            .Where(i => i.Uncertainty.HasAny).ToList();

    /// <summary>"Results show their uncertainty with Dose 1: kVp 1.5 %, mGy 5 % (k=2)"; empty without one.</summary>
    public string UncertaintySummary => UncertaintyInstruments() is { Count: > 0 } instruments
        ? "Results show their uncertainty with " + string.Join("; ", instruments.Select(i => $"{i.Name}: {i.Uncertainty.Summary}"))
        : string.Empty;

    public bool HasUncertaintySummary => UncertaintySummary.Length > 0;

    /// <summary>Works out the uncertainty of the changed tests (every test when null) again.</summary>
    private void RefreshUncertainty(IReadOnlyCollection<string>? changedTests = null)
    {
        if (!_uncertaintyReady || IsReadOnly || _suite is null || _graph is null) return;
        OnPropertyChanged(nameof(UncertaintySummary));
        OnPropertyChanged(nameof(HasUncertaintySummary));
        var entries = (changedTests ?? _suiteEntries.Keys).Where(_suiteEntries.ContainsKey).ToList();
        if (_storedUncertainty is not null)
        {
            var amended = AmendedTests();
            foreach (var id in entries.Where(id => !amended.Contains(id))) _suiteEntries[id].Uncertainty = _storedUncertainty[id].Uncertainty;
            entries.RemoveAll(id => !amended.Contains(id));
            if (entries.Count == 0) return;
        }
        var instruments = UncertaintyInstruments();
        var found = instruments.Count == 0
            ? new Dictionary<string, ResultUncertainty>()
            : new MeasurementUncertainty
            {
                Graph = _graph, Tests = _suiteEntries.Where(e => e.Value.SuiteTest is not null).ToDictionary(e => e.Key, e => e.Value.SuiteTest!, StringComparer.Ordinal),
                ValuesOf = ValuesOnce(), Results = _suiteResults, Constants = _suite.Constants, Instruments = instruments,
                Unit = _unitAttributes, LeftOut = _suite.LeftOutIds, Rules = Rules,
                Pages = InputPages.Where(p => !_pageRevisions[p.Definition.Id].Conflict).ToDictionary(p => p.Definition.Id, p => (p.Definition, p.Entries()), StringComparer.Ordinal),
                PagesOf = id => _readAnalysis?.PagesByTest.GetValueOrDefault(id) ?? Enumerable.Empty<string>()
            }.Of(entries);
        foreach (var id in entries) _suiteEntries[id].Uncertainty = found.GetValueOrDefault(id);
    }

    /// <summary>The entered values of a test, read once for the many evaluations.</summary>
    private Func<string, IReadOnlyDictionary<string, string?>> ValuesOnce()
    {
        var read = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.Ordinal);
        return id => read.TryGetValue(id, out var values) ? values : read[id] = _suiteEntries[id].Values();
    }
}

public partial class TestEntryViewModel
{
    /// <summary>The result's measurement uncertainty (Q40), or null without one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUncertainty), nameof(UncertaintyText), nameof(UncertaintyTip), nameof(IsMarginalFail), nameof(MarginalFailText))]
    private ResultUncertainty? _uncertainty;

    public bool HasUncertainty => Uncertainty is not null && Evaluation.Value is not null;

    /// <summary>"± 1.2 kV (k=2)".</summary>
    public string UncertaintyText => HasUncertainty ? ResultUncertainty.Format(Uncertainty!.Expanded, Uncertainty.Coverage, Definition.ResultUnit) : string.Empty;

    /// <summary>What the uncertainty is made of, one line each.</summary>
    public string UncertaintyTip => Uncertainty is not { } u
        ? string.Empty
        : string.Join(Environment.NewLine, new[] { "Measurement uncertainty of the result" }
            .Concat(u.Parts.Select(p => $"{p.Source}: {ResultUncertainty.Format(p.Standard * u.Coverage, u.Coverage, Definition.ResultUnit)}")));

    /// <summary>Failed by no more than the uncertainty: marked Marginal beside Fail, which stays.</summary>
    public bool IsMarginalFail => HasUncertainty &&
        ResultUncertainty.IsMarginalFail(Status, Evaluation.Value, CurrentLimits.Min, CurrentLimits.Max, Uncertainty!.Expanded);

    /// <summary>"0.6 kV outside the limit, less than the uncertainty (± 1.2 kV (k=2)). The result stays Fail."</summary>
    public string MarginalFailText => IsMarginalFail && ResultMargin.Distance(Evaluation.Value, CurrentLimits.Min, CurrentLimits.Max) is { } distance
        ? $"{$"{ResultUncertainty.Number(-distance)} {Definition.ResultUnit}".Trim()} outside the limit, inside the uncertainty {UncertaintyText}. The result stays Fail."
        : string.Empty;
}
