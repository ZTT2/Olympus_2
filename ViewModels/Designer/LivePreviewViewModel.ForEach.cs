using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

// The sample component and sample hybrid model of a for-each test (the live preview works one instance, testId@sample).
public sealed partial class LivePreviewViewModel
{
    private string? _componentKind;

    /// <summary>The fields of the one sample component (make, model, serial, label and the catalogue fields) a for-each test reads as <c>{probe.key}</c>; empty for a test that is not for-each.</summary>
    public ObservableCollection<UnitSampleRow> ComponentSamples { get; } = new();

    /// <summary>The fields of the hybrid model this test reads as <c>{hybrid.key}</c>; empty when it reads none.</summary>
    public ObservableCollection<UnitSampleRow> HybridSamples { get; } = new();

    /// <summary>True when the sample component is shown.</summary>
    public bool HasComponentSamples => ComponentSamples.Count > 0;

    /// <summary>True when the sample hybrid model is shown.</summary>
    public bool HasHybridSamples => HybridSamples.Count > 0;

    /// <summary>The kind of the test being edited when it is a known for-each kind, else null.</summary>
    private string? ForEachKind => ForEachKinds.IsKnown(_test.ForEach) ? _test.ForEach : null;

    /// <summary>Rebuilds the sample component rows when the kind changed and the hybrid rows to the keys the test reads now.</summary>
    private void SyncForEachSamples()
    {
        var kind = ForEachKind;
        _suspend++;
        try
        {
            if (!string.Equals(kind, _componentKind, StringComparison.Ordinal))
            {
                _componentKind = kind;
                ComponentSamples.Clear();
                if (kind is not null)
                    foreach (var (key, info) in ForEachExpander.ComponentKeys(kind))
                    {
                        var row = new UnitSampleRow(key, info.Label, info.Kind, OnSampleChanged);
                        row.Value = key switch
                        {
                            "make" => "Sample",
                            "model" => kind switch { ForEachKinds.Transducer => "Probe", ForEachKinds.Detector => "Detector", _ => "Collimator" },
                            _ => string.Empty
                        };
                        ComponentSamples.Add(row);
                    }
            }

            var wanted = new List<string>();
            if (ForEachExpander.HybridKeys(_modality) is { } hybridKeys)
                wanted = ForEachExpander.UsedHybridKeys(new SuiteDefinition { Tests = { _test } }).Where(hybridKeys.ContainsKey).OrderBy(k => k, StringComparer.Ordinal).ToList();
            for (var i = HybridSamples.Count - 1; i >= 0; i--)
                if (!wanted.Contains(HybridSamples[i].Key, StringComparer.Ordinal)) HybridSamples.RemoveAt(i);
            if (wanted.Count > 0)
            {
                var keys = ForEachExpander.HybridKeys(_modality)!;
                foreach (var key in wanted)
                    if (!HybridSamples.Any(r => r.Key == key))
                        HybridSamples.Add(new UnitSampleRow(key, keys[key].Label, keys[key].Kind, OnSampleChanged) { IsUsed = true });
            }
        }
        finally
        {
            _suspend--;
        }

        OnPropertyChanged(nameof(HasComponentSamples));
        OnPropertyChanged(nameof(HasHybridSamples));
    }

    private static Dictionary<string, FormulaValue?> ValuesOf(IEnumerable<UnitSampleRow> rows)
    {
        var values = new Dictionary<string, FormulaValue?>(StringComparer.Ordinal);
        foreach (var row in rows) values[row.Key] = ValueOf(row);
        return values;
    }

    /// <summary>The preview's resolved suite with a for-each test replaced by its one sample instance; returns the snapshot to put in the session.</summary>
    private string? ExpandSample(ResolvedSuite resolved, string? snapshot, out ResolvedSuite expanded)
    {
        var kind = ForEachKind;
        if (kind is null && HybridSamples.Count == 0) { expanded = resolved; return snapshot; }
        var withSample = ForEachExpander.SampleSnapshot(snapshot, kind, ValuesOf(ComponentSamples), ValuesOf(HybridSamples));
        expanded = ForEachExpander.Expand(resolved, withSample);
        return withSample;
    }
}
