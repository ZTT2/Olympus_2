using System;
using System.Collections.Generic;
using System.Globalization;
using Olympus.PhantomQa.Ct;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Models.Qc;

/// <summary>What a daily QC check records from a water phantom scan.</summary>
public enum QcScanMeasure
{
    WaterMean,
    Noise,
    Uniformity,
    Artifacts,
}

/// <summary>
/// Daily QC from a water scan (glossary: Water scan fill): which of a CT unit's checks a water phantom analysis can fill, read from the
/// check's name ("Water phantom: mean CT number", "Water phantom: noise (SD)", "Uniformity", "Artifacts seen"), and the values it brings.
/// The physicist still records each one.
/// </summary>
public static class QcWaterScan
{
    /// <summary>The measure a check's name asks for, or null when a water scan does not answer it.</summary>
    public static QcScanMeasure? MeasureFor(string? checkName)
    {
        string n = (checkName ?? string.Empty).ToLowerInvariant();
        if (n.Contains("artifact", StringComparison.Ordinal) || n.Contains("artefact", StringComparison.Ordinal)) return QcScanMeasure.Artifacts;
        if (n.Contains("noise", StringComparison.Ordinal) || n.Contains("(sd)", StringComparison.Ordinal) || n.Contains("standard deviation", StringComparison.Ordinal))
            return QcScanMeasure.Noise;
        if (n.Contains("uniformity", StringComparison.Ordinal)) return QcScanMeasure.Uniformity;
        if (n.Contains("ct number", StringComparison.Ordinal) || n.Contains("water", StringComparison.Ordinal) && n.Contains("mean", StringComparison.Ordinal))
            return QcScanMeasure.WaterMean;
        return null;
    }

    /// <summary>The water phantom analysis' test key for a measure.</summary>
    public static string TestKey(QcScanMeasure measure) => measure switch
    {
        QcScanMeasure.WaterMean => WaterCtAnalyzer.WaterTest,
        QcScanMeasure.Noise => WaterCtAnalyzer.NoiseTest,
        QcScanMeasure.Uniformity => WaterCtAnalyzer.UniformityTest,
        _ => WaterCtAnalyzer.ArtifactsTest,
    };

    /// <summary>
    /// The value <paramref name="analysis"/> gives a check named <paramref name="checkName"/>, as the value box shows it (HU to one decimal;
    /// the artifacts answer only once confirmed by eye), or null.
    /// </summary>
    public static string? Value(string? checkName, StoredPhantomAnalysis analysis, CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        culture ??= CultureInfo.CurrentCulture;
        if (MeasureFor(checkName) is not { } measure) return null;
        string key = TestKey(measure);
        if (measure == QcScanMeasure.Artifacts)
            return analysis.Confirmed.TryGetValue(key, out var seen) && double.IsFinite(seen) ? seen.ToString("0", culture) : null;
        return analysis.Measured.TryGetValue(key, out var v) && double.IsFinite(v) ? v.ToString("0.0", culture) : null;
    }
}
