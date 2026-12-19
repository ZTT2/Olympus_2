using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.PhantomQa;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels.PhantomAnalysis;

// Result history on the analysis tiles (DCM.07): each line shows a sparkline of the same reading from the unit's earlier analyses of
// the same scan setting, with the drift flag of shared block #6.
public sealed partial class PhantomAnalysisViewModel
{
    private IReadOnlyList<PhantomHistoryPoint>? _history;

    /// <summary>Reads a saved series' earlier analyses (tests set their own).</summary>
    public Func<ImageSeries, string, IReadOnlyList<PhantomHistoryPoint>> ReadHistory { get; set; } = PhantomAnalysisHistory.Read;

    /// <summary>Show history: the results show a sparkline of earlier analyses (on by default; remembered for the account).</summary>
    [ObservableProperty] private bool _showHistory = PhantomAnalysisChoicesStore.LoadShowHistory();

    partial void OnShowHistoryChanged(bool value)
    {
        PhantomAnalysisChoicesStore.SaveShowHistory(value);
        Rejudge();
    }

    /// <summary>Reads the earlier analyses of the saved series shown, off the UI thread, then shows them on the lines.</summary>
    private async Task LoadHistoryAsync(ImportedSeries series, IPhantomAnalyzer analyzer, CancellationToken token)
    {
        _history = null;
        if (_pane?.SavedSeries is not { } saved) return;
        var history = await Task.Run(() => ReadHistory(saved, analyzer.Id), token);
        if (token.IsCancellationRequested || !ReferenceEquals(series, _series)) return;
        _history = history;
        Rejudge();
    }

    /// <summary>The line with its history, when there is one and Show history is on.</summary>
    private PhantomAnalysisLine WithHistory(PhantomAnalysisLine line)
    {
        line = WithPeers(line);
        if (!ShowHistory || _history is not { Count: > 0 } all || _result is null) return line;
        // an analyzer that trends only at the same scan values (d′ at the same CTDIvol, B4.04) keeps only the comparable analyses
        var history = _analyzer is { SameForTrend.Count: > 0 } a
            ? PhantomAnalysisHistory.Comparable(all, MeasuredNow(), a.SameForTrend, a.SameForTrendPercent)
            : all;
        if (history.Count == 0) return line;
        double? current = _confirmed.TryGetValue(line.Test, out var confirmed) ? confirmed
            : _result.Metrics.FirstOrDefault(m => m.Test == line.Test) is { Missing: null, Manual: false } m ? m.Measured : null;
        if (PhantomResultHistory.For(history, line.Test, current) is not { } h) return line;
        return line with { History = h.Values, HistoryText = h.Text, HistoryDrifts = h.Drift is not null };
    }
}
