using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// The draft's sample results: the chip beside each test of the outline (redesign C1, stage 1). TST-05: an edit on the test form
/// works out again only that test and the tests that read it (<see cref="SuiteFormulaGraph"/>), and their chips say "Checking…"
/// until then; any other edit (structure, pages, constants, Undo) works out every test. Validation still covers the whole suite
/// after the pause and before every screen change, save and publish (<see cref="EnsureValidated"/>, D129).
/// </summary>
public partial class SuiteDraftViewModel
{
    /// <summary>
    /// True when drafts work out their sample results (the app turns it on with the designer timers; tests leave it off, or turn it
    /// on for the tests about the chips, because each pass builds a whole trial testing dialog).
    /// </summary>
    public static bool SampleResultsEnabled { get; set; }

    private bool _samplesStale = true;
    private bool _showsSamples = true;

    /// <summary>The next pass works out every test (true at first and after any edit that is not one test's).</summary>
    private bool _samplesForAll = true;

    /// <summary>The tests edited on the test form since the last pass (TST-05).</summary>
    private readonly HashSet<string> _touchedTests = new(StringComparer.Ordinal);

    /// <summary>The touched tests and their readers, as last worked out from the formula graph; null when due again.</summary>
    private HashSet<string>? _affected;

    /// <summary>The sample result of each test by id, as of the last pass; empty before the first.</summary>
    public IReadOnlyDictionary<string, SampleResult> SampleResults { get; private set; } = new Dictionary<string, SampleResult>();

    /// <summary>How many tests the last pass worked out (for tests: a partial pass is smaller than the suite).</summary>
    internal int LastSamplePassSize { get; private set; }

    /// <summary>
    /// True while the outline with its chips is on screen (the page sets it from the screen shown). While false a pass is only marked
    /// due, so typing on Edit Test or Input Pages never pays for chips nobody sees; it runs when the outline shows again.
    /// </summary>
    public bool ShowsSamples
    {
        get => _showsSamples;
        set
        {
            _showsSamples = value;
            if (value && _samplesStale) RefreshSampleResults();
        }
    }

    /// <summary>
    /// The test form's edit of <paramref name="test"/>: as <see cref="MarkChanged"/>, but the next sample pass works out only this
    /// test and its readers, unless the edit changed the id, the test's own page or its for-each (they reach other tests).
    /// </summary>
    private void MarkTestChanged(SuiteTest test)
    {
        var field = Editor?.LastEditedField;
        if (field is null or "Id" or "OwnedPage" or "ForEach")
        {
            _samplesForAll = true;
            _fullAtPause = true;
        }
        else
        {
            if (_touchedTests.Add(test.Id)) _affected = null;
            _testsToCheck.Add(test.Id);
        }
        MarkEditedCore(field);
        Outline.RebuildIfChanged();
        ShowChecking();
    }

    /// <summary>While the pause runs, the chips of the touched tests and their readers say "Checking…".</summary>
    private void ShowChecking()
    {
        if (!SampleResultsEnabled || _stopped || !_showsSamples || !_validationStale || _samplesForAll || SampleResults.Count == 0) return;
        var checking = new Dictionary<string, SampleResult>(SampleResults, StringComparer.Ordinal);
        foreach (var id in Affected()) checking[id] = SampleResult.Checking;
        Outline.SetSamples(checking);
    }

    private HashSet<string> Affected()
    {
        if (_affected is not null) return _affected;
        var graph = SuiteFormulaGraph.Build(Definition);
        var affected = new HashSet<string>(_touchedTests, StringComparer.Ordinal);
        foreach (var id in _touchedTests) affected.UnionWith(graph.TestsReading(id));
        affected.RemoveWhere(id => Definition.Find(id) is null);
        return _affected = affected;
    }

    /// <summary>Called whenever the suite was validated again (every edit reaches it, early or at the pause): the chips are due too.</summary>
    private void OnRevalidated()
    {
        _samplesStale = true;
        if (_showsSamples) RefreshSampleResults();
    }

    /// <summary>
    /// Works the sample results out again (every test, or only the touched tests and their readers) and shows them on the outline;
    /// does nothing while <see cref="SampleResultsEnabled"/> is off.
    /// </summary>
    public void RefreshSampleResults()
    {
        if (!SampleResultsEnabled || _stopped) return;
        _samplesStale = false;
        var only = _samplesForAll || SampleResults.Count == 0 ? null : Affected();
        if (only is { Count: 0 })
        {
            Outline.SetSamples(SampleResults);   // nothing to work out; drops any Checking chip
            return;
        }

        IReadOnlyDictionary<string, SampleResult>? results = null;
        // A suite the engine cannot work out is logged and keeps the chips of the last good pass.
        if (Attempt(() => results = SuiteSampleResults.Compute(Definition, _modality, only), "The sample results of the suite draft could not be worked out.") is not null
            || results is null)
        {
            Outline.SetSamples(SampleResults);
            return;
        }

        LastSamplePassSize = only?.Count ?? results.Count;
        if (only is null) SampleResults = results;
        else
        {
            var merged = new Dictionary<string, SampleResult>(SampleResults, StringComparer.Ordinal);
            foreach (var (id, result) in results) merged[id] = result;
            SampleResults = merged;
        }

        _samplesForAll = false;
        _touchedTests.Clear();
        _affected = null;
        Outline.SetSamples(SampleResults);
        OnPropertyChanged(nameof(SampleResults));
    }
}
