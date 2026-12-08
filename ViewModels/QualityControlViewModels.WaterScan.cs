using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

// Daily QC: fill a CT unit's checks from a water phantom scan (glossary: Water scan fill).
public partial class QualityControlViewModel
{
    public const string WaterScanNotFoundMessage = "The water phantom was not found in that series, so no values were filled.";

    /// <summary>Analyses a saved water scan; tests replace it.</summary>
    public Func<ImageSeries, Task<StoredPhantomAnalysis?>> WaterScanAnalysisOf { get; set; } =
        s => PhantomAnalysisRunner.StoredOrRunAsync(s, PhantomAnalyzers.All.First(a => a.Id == WaterCtAnalyzer.AnalyzerId));

    // The values the last water scan brought (check id → value box text), the unit and the series they came from, and whether that
    // series is linked to a record yet (it goes with the first check recorded from it).
    private readonly Dictionary<int, string> _scanValues = new();
    private int? _scanUnitId;
    private int? _scanSeriesId;
    private bool _scanLinked;

    /// <summary>A CT unit with at least one check a water scan answers (mean CT number, noise, uniformity, artifacts).</summary>
    public bool CanFillFromWaterScan => CanEdit && SelectedUnit?.Unit is { } unit && Modalities.Is(unit.Modality, Modalities.CT)
                                        && Checks.Any(c => QcWaterScan.MeasureFor(c.Name) is not null);

    [RelayCommand]
    private Task FillFromWaterScanFiles() => PickWaterScan(folder: false);

    [RelayCommand]
    private Task FillFromWaterScanFolder() => PickWaterScan(folder: true);

    private Task PickWaterScan(bool folder)
    {
        if (!CanFillFromWaterScan || SelectedUnit?.Unit.id is not { } unitId) return Task.CompletedTask;
        var context = new SaveSeriesContext(unitId, null, SeriesKinds.Test);
        return ImageSeriesPicker.AddAsync(Dialog, context, folder,
            ids => _ = ids.Count > 0 && ImageSeriesManager.Get(ids[0]) is { } series ? FillFromWaterScanAsync(series) : Task.CompletedTask,
            (_, message, success) => NotifyUser("QC", message, success));
    }

    /// <summary>
    /// Analyses <paramref name="series"/> (a water scan saved for the selected unit) and puts its values in the value boxes of the checks it
    /// answers, leaving a box the user typed in alone. Nothing is recorded: the user checks each value and presses Record, and the series is
    /// linked to the first record made from it.
    /// </summary>
    public async Task FillFromWaterScanAsync(ImageSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!CanEdit || SelectedUnit?.Unit.id is not { } unitId || series.UnitId != unitId) return;
        StoredPhantomAnalysis? analysis = null;
        var failure = await AttemptAsync(async () => analysis = await WaterScanAnalysisOf(series), "the details are in the log.");
        if (failure is not null)
        {
            NotifyUser("QC", $"The water scan was not analysed ({failure})", false);
            return;
        }
        if (analysis is null || analysis.AnalyzerId != WaterCtAnalyzer.AnalyzerId)
        {
            NotifyUser("QC", WaterScanNotFoundMessage, false);
            return;
        }
        _scanValues.Clear();
        _scanUnitId = unitId;
        _scanSeriesId = series.Id;
        _scanLinked = false;
        var filled = new List<string>();
        // a box the user already typed in is theirs: the scan neither fills it now nor after the checklist reloads
        foreach (var row in Checks.Where(c => !c.IsDone && c.Check.Id is not null && string.IsNullOrWhiteSpace(c.Value)))
            if (QcWaterScan.Value(row.Name, analysis) is { } value)
            {
                _scanValues[row.Check.Id!.Value] = value;
                filled.Add($"{row.Name} {value}");
            }
        ApplyWaterScanValues();
        bool artifactsWaiting = Checks.Any(c => !c.IsDone && QcWaterScan.MeasureFor(c.Name) == QcScanMeasure.Artifacts && !_scanValues.ContainsKey(c.Check.Id ?? -1));
        NotifyUser("QC", filled.Count == 0
            ? "The water scan answers none of today's open checks."
            : $"Filled from the water scan: {string.Join(" · ", filled)}. Check each value and press Record." +
              (artifactsWaiting ? " Artifacts: open the scan in the viewer's QA tab and confirm them." : string.Empty), filled.Count > 0);
    }

    /// <summary>Puts the water scan's values in the empty value boxes of the selected unit's open checks (after every checklist load).</summary>
    private void ApplyWaterScanValues()
    {
        if (_scanUnitId is null || SelectedUnit?.Unit.id != _scanUnitId) return;
        foreach (var row in Checks)
            if (!row.IsDone && row.Check.Id is { } id && _scanValues.TryGetValue(id, out var value) && string.IsNullOrWhiteSpace(row.Value))
                row.Value = value;
    }

    /// <summary>After a record: links the water scan to the first record made from it, and forgets that check's value.</summary>
    private void LinkWaterScan(int checkId, int recordId)
    {
        if (!_scanValues.Remove(checkId) || _scanSeriesId is not { } seriesId || _scanLinked) return;
        _scanLinked = true;
        Try("QC", () => ImageSeriesManager.LinkQcRecord(seriesId, recordId), failure: "Could not link the water scan to the record.");
    }
}
