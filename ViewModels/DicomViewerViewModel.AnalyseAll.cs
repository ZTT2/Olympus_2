using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.PhantomQa;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels.PhantomAnalysis;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.ViewModels;

public sealed partial class ImportedSeriesItem
{
    /// <summary>The result chip of Analyse all (DCM.09): Queued, Running…, Passed, "2 failed", Skipped …; null for a series not analysed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnalysisChip))]
    private StudyStateChip? _analysisChip;

    public bool HasAnalysisChip => AnalysisChip is not null;
}

// Analyse all imported series at once (DCM.09): after an import, every series that looks like a phantom is analysed in turn with
// the default choices, and its row on the Series tab shows a result chip. Analyse phantoms after import turns it off.
public sealed partial class DicomViewerViewModel
{
    /// <summary>Analyse phantoms after import (on by default; remembered for the account).</summary>
    [ObservableProperty] private bool _analyseAfterImport = PhantomAnalysisChoicesStore.LoadAnalyseAfterImport();

    partial void OnAnalyseAfterImportChanged(bool value) => PhantomAnalysisChoicesStore.SaveAnalyseAfterImport(value);

    /// <summary>The analyses queued by the last import or Analyse all (tests await it).</summary>
    public Task AnalyseAllTask { get; private set; } = Task.CompletedTask;

    /// <summary>Builds the analysis input of a series (tests set their own).</summary>
    public Func<ImportedSeries, CancellationToken, QaSeries> ReadPhantomSeries { get; set; } = (s, ct) => PhantomQaSeries.From(s, cancellationToken: ct);

    /// <summary>Called by the import with the series it added.</summary>
    private void AnalyseImported(IReadOnlyList<ImportedSeriesItem> added)
    {
        if (AnalyseAfterImport && !IsHosted) AnalyseAllTask = QueueAnalysesAsync(added);
    }

    /// <summary>Analyse All: every series in the list that looks like a phantom.</summary>
    [RelayCommand]
    private Task AnalyseAll() => AnalyseAllTask = QueueAnalysesAsync(Series.ToList());

    private async Task QueueAnalysesAsync(IReadOnlyList<ImportedSeriesItem> items)
    {
        await AnalyseAllTask;   // one queue: the previous one finishes first
        var queue = items.Where(i => PhantomTriage.LooksLikePhantom(i.Series.Modality, i.Series.Description, i.Series.StudyDescription)).ToList();
        foreach (var item in queue) item.AnalysisChip = PhantomTriage.QueuedChip;
        var token = _preloadCts.Token;
        foreach (var item in queue)
        {
            if (token.IsCancellationRequested || IsDisposed) return;
            if (!Series.Contains(item)) continue;   // removed from the list meanwhile
            item.AnalysisChip = PhantomTriage.RunningChip;
            try
            {
                var series = item.Series;
                item.AnalysisChip = await Task.Run(() => PhantomTriage.Analyse(series, ReadPhantomSeries(series, token), token), token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SystemException e) when (e is InvalidOperationException or ArgumentException or System.IO.IOException or IndexOutOfRangeException)
            {
                LogService.Warn("Analyse all: a phantom analysis did not finish.", e);
                item.AnalysisChip = PhantomTriage.FailedToRunChip;
            }
        }
    }
}
