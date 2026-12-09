using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.PhantomQa;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Runs a phantom analysis on a saved series without a viewer (glossary: Phantom analysis), for the testing dialog's phantom reading fill:
/// the stored result is used when it already holds the raw readings, otherwise the series is read from its folder, analysed with the
/// stored ROI sizes, pins and confirmed values, and the result kept beside it.
/// </summary>
public static class PhantomAnalysisRunner
{
    /// <summary>The analyzer for a series' modality (CT: the ACR CT phantom; MR: the ACR large phantom), or null.</summary>
    public static IPhantomAnalyzer? AnalyzerFor(string? modality) => PhantomAnalyzers.ForModality(modality).FirstOrDefault();

    /// <summary>
    /// The analyzer for a saved series (<see cref="PhantomAnalyzers.Choose"/>): the one its kept analysis used, else the water phantom for a
    /// daily QC series or one described as water or daily QC, else its modality's usual one.
    /// </summary>
    public static IPhantomAnalyzer? AnalyzerFor(ImageSeries series, StoredPhantomAnalysis? stored)
    {
        ArgumentNullException.ThrowIfNull(series);
        return PhantomAnalyzers.Choose(series.Modality, $"{series.SeriesDescription} {series.ScanSetting}", stored?.AnalyzerId, series.QcRecordId is not null);
    }

    /// <summary>
    /// The analysis of <paramref name="series"/> as kept beside it, analysing it first when none is kept or the kept one predates the
    /// raw readings. Null when there is no analyzer for its modality, its images are not on this computer, or the phantom was not found
    /// (and nothing was kept before). <paramref name="keep"/> false saves nothing beside the series (the admin validation of signed tests).
    /// <paramref name="analyzer"/> overrides the choice (<see cref="AnalyzerFor(ImageSeries, StoredPhantomAnalysis?)"/>).
    /// Reads and analyses off the UI thread.
    /// </summary>
    public static async Task<StoredPhantomAnalysis?> StoredOrRunAsync(ImageSeries series, IPhantomAnalyzer? analyzer = null, bool keep = true,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(series);
        var stored = PhantomAnalysisStore.Load(series);
        analyzer ??= AnalyzerFor(series, stored);
        if (analyzer is null) return null;
        if (stored is not null && stored.AnalyzerId != analyzer.Id) stored = null;
        if (stored?.Readings is not null) return stored;
        if (ImageSeriesManager.SeriesFolder(series) is not { } folder) return stored;
        var scan = await DicomSeriesLoader.ScanAsync([folder], null, token);
        // the largest series of that modality (as opening a saved series does): never a topogram
        var images = scan.Series.Where(s => string.Equals(s.Modality, series.Modality, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => s.FrameCount).FirstOrDefault();
        if (images is null) return stored;
        var preset = stored?.RoiPresetId is { Length: > 0 } p ? p : analyzer.RoiPresets.FirstOrDefault()?.Id ?? string.Empty;
        var pins = stored?.Pins ?? new Dictionary<string, int>();
        var result = await Task.Run(() => analyzer.Analyse(
            PhantomAnalysisInputs.Of(analyzer.Inputs[0].Id, PhantomQaSeries.From(images, cancellationToken: token)),
            new PhantomAnalysisSettings(preset, pins), token), token);
        var fresh = ToStored(analyzer.Id, preset, pins, result, stored?.Confirmed ?? new Dictionary<string, double>()) with { Family = stored?.Family };
        if (fresh.Measured.Count == 0) return stored;
        if (keep && PhantomAnalysisStore.CanKeepWith(series)) PhantomAnalysisStore.Save(series, fresh);
        return fresh;
    }

    /// <summary>A kept analysis as a fill source: the family it was judged as, else the one its scan setting and description suggest.</summary>
    public static Olympus_2.Models.Testing.Suites.PhantomFillSource FillSource(ImageSeries s, string name, StoredPhantomAnalysis stored)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(stored);
        var family = Enum.TryParse<Olympus.Simulation.Criteria.ProtocolFamily>(stored.Family, out var f) ? f
            : stored.AnalyzerId == Olympus.PhantomQa.Ct.AcrCt464Analyzer.AnalyzerId ? Olympus.PhantomQa.Ct.AcrCt464Analyzer.GuessFamily($"{s.ScanSetting} {s.SeriesDescription}")
            : stored.AnalyzerId == Olympus.PhantomQa.Ct.WaterCtAnalyzer.AnalyzerId ? Olympus.Simulation.Criteria.ProtocolFamily.AdultHead
            : stored.AnalyzerId == Olympus.PhantomQa.Xray.FlatFieldAnalyzer.AnalyzerId ? Olympus.PhantomQa.Xray.FlatFieldAnalyzer.FamilyOf(s.Modality, $"{s.ScanSetting} {s.SeriesDescription}")
            : stored.AnalyzerId == Olympus.PhantomQa.Xray.AcrMammoAnalyzer.AnalyzerId ? Olympus.Simulation.Criteria.ProtocolFamily.Mammography
            : Olympus.Simulation.Criteria.ProtocolFamily.MrBelowThreeTesla;
        return new Olympus_2.Models.Testing.Suites.PhantomFillSource(name, stored.AnalyzerId, family, stored.Measured, stored.Confirmed,
            stored.Readings ?? new Dictionary<string, double>(), s.SeriesDescription ?? s.ScanSetting);
    }

    /// <summary>The name a fill or a validation gives a series: its scan setting, else its description, else its number.</summary>
    public static string SeriesName(ImageSeries s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s.ScanSetting is { Length: > 0 } setting ? setting : s.SeriesDescription is { Length: > 0 } d ? d : $"Series {s.Id}";
    }

    /// <summary>A result as it is kept beside its series: every finite measured value (manual ones only once confirmed) and the raw readings.</summary>
    public static StoredPhantomAnalysis ToStored(string analyzerId, string? presetId, IReadOnlyDictionary<string, int> pins, PhantomAnalysisResult result,
        IReadOnlyDictionary<string, double> confirmed)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(confirmed);
        return new StoredPhantomAnalysis(analyzerId, presetId ?? string.Empty, pins.ToDictionary(p => p.Key, p => p.Value),
            result.Metrics.Where(m => m.Measured is { } v && double.IsFinite(v) && !m.Manual).ToDictionary(m => m.Test, m => m.Measured!.Value),
            confirmed.ToDictionary(p => p.Key, p => p.Value), DateTime.UtcNow,
            result.Readings.Where(p => double.IsFinite(p.Value)).ToDictionary(p => p.Key, p => p.Value));
    }
}
