using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Lucide.Avalonia;
using Olympus.PhantomQa;
using Olympus.Simulation.Criteria;
using Olympus_2.Services.Dicom;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.ViewModels.PhantomAnalysis;

/// <summary>
/// Analyse all imported series at once (DCM.09): which series look like a QA phantom, and the result chip of one analysis run with the
/// default choices (first ROI sizes, the analyzer's usual criteria table, the protocol family the description suggests).
/// </summary>
public static class PhantomTriage
{
    public static StudyStateChip QueuedChip { get; } = new("Queued", LucideIconKind.Clock, StudyStates.Neutral);
    public static StudyStateChip RunningChip { get; } = new("Running…", LucideIconKind.LoaderCircle, StudyStates.Info);
    public static StudyStateChip SkippedChip { get; } = new("Skipped", LucideIconKind.Minus, StudyStates.Neutral);
    public static StudyStateChip NotFoundChip { get; } = new("Phantom not found", LucideIconKind.SearchX, StudyStates.Warning);
    public static StudyStateChip PassedChip { get; } = new("Passed", LucideIconKind.CircleCheck, StudyStates.Pass);
    public static StudyStateChip AnalysedChip { get; } = new("Analysed", LucideIconKind.Check, StudyStates.Info);
    public static StudyStateChip FailedToRunChip { get; } = new("Not analysed", LucideIconKind.TriangleExclamationPoint, StudyStates.Warning);

    /// <summary>The header words that name a QA phantom or QC scan.</summary>
    private static readonly HashSet<string> PhantomWords = new(StringComparer.Ordinal)
        { "ACR", "464", "ACR464", "PHANTOM", "QA", "QC", "DQA", "DQC", "WATER", "DAILY", "CATPHAN", "FLAT", "FLATFIELD", "UNIFORMITY" };

    /// <summary>True when the series' descriptions name a phantom and an analysis exists for its modality.</summary>
    public static bool LooksLikePhantom(string? modality, string? description, string? study)
    {
        if (PhantomAnalyzers.ForModality(modality).Count == 0) return false;
        var words = System.Text.RegularExpressions.Regex.Split($"{description} {study}".ToUpperInvariant(), "[^A-Z0-9]+");
        return words.Any(PhantomWords.Contains);
    }

    /// <summary>The chip of a finished analysis: fails first, then near-limit results, then Passed (Analysed when nothing judges them).</summary>
    public static StudyStateChip Summary(IEnumerable<PhantomAnalysisLine> lines)
    {
        var list = lines.ToList();
        int failed = list.Count(l => l.Verdict?.IsFail == true);
        if (failed > 0) return new StudyStateChip(failed == 1 ? "1 failed" : $"{failed} failed", LucideIconKind.CircleX, StudyStates.Fail);
        int near = list.Count(l => l.Verdict?.IsWarning == true);
        if (near > 0) return new StudyStateChip($"{near} near limit", LucideIconKind.TriangleExclamationPoint, StudyStates.Warning);
        return list.Any(l => l.Verdict?.IsPass == true) ? PassedChip : AnalysedChip;
    }

    /// <summary>Analyses <paramref name="series"/> (read as <paramref name="input"/>) with the default choices; runs on the calling thread.</summary>
    public static StudyStateChip Analyse(ImportedSeries series, QaSeries input, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(input);
        var text = series.Description + " " + series.StudyDescription;
        if (PhantomAnalyzers.Choose(series.Modality, text) is not { } analyzer || analyzer.CanAnalyse(input) is not null) return SkippedChip;
        var result = analyzer.Analyse(PhantomAnalysisInputs.Of(analyzer.Inputs[0].Id, input),
            PhantomAnalysisSettings.For(analyzer.RoiPresets.FirstOrDefault()?.Id ?? string.Empty), token);
        if (result.Metrics.Count == 0) return NotFoundChip;
        CriteriaTable? table = null;
        ProtocolFamily family = ProtocolFamily.AdultAbdomen;
        if (analyzer.Families.Count > 0)
        {
            var tables = CriteriaTables.ForModality(analyzer.Modality);
            string? key = result.Readings.TryGetValue(Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.PhantomDiameterReading, out var diameter)
                ? CriteriaTables.ForPhantomDiameter(diameter) : null;
            table = tables.FirstOrDefault(t => t.KeyAtVersion == key) ?? tables.FirstOrDefault(t => t.KeyAtVersion == CriteriaTables.AcrCt2017)
                    ?? tables.FirstOrDefault(t => t.KeyAtVersion == CriteriaTables.AcrMri2005) ?? tables.FirstOrDefault();
            family = analyzer.Modality == "CT" ? PhantomAnalysisLines.GuessFamily(text).Family : analyzer.GuessFamily(input);
        }
        var groups = PhantomAnalysisLines.Build(result.Metrics, null, new Dictionary<string, double>(), table, family, BaselineTolerances.Default);
        return Summary(groups.SelectMany(g => g.Lines));
    }
}
