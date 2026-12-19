using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lucide.Avalonia;
using Olympus.PhantomQa;
using Olympus.Simulation.Criteria;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.ViewModels.PhantomAnalysis;

/// <summary>
/// The baseline tolerances of the tests with no ACR limit (glossary: Baseline tolerance): noise within ± <see cref="NoisePercent"/> % of
/// the baseline's, limiting resolution no worse than the baseline's minus <see cref="ResolutionLpPerCm"/>. Defaults to confirm against
/// the practice's own procedures.
/// </summary>
public sealed record BaselineTolerances(double NoisePercent = 25, double ResolutionLpPerCm = 1)
{
    public static BaselineTolerances Default { get; } = new();
}

/// <summary>
/// One line of the Phantom analysis tab: label, measured text, the criteria limit (or baseline rule) with its source, the baseline and the
/// change from it, a detail line, the verdict chip, the ROI it selects and the window it applies. A manual line (read by eye) shows the
/// app's suggestion until the user confirms a value.
/// </summary>
public sealed record PhantomAnalysisLine(string Test, string Label, string MeasuredText, string LimitText, string BaselineText, string Detail,
    string? RoiId, QaWindow Window, StudyStateChip? Verdict)
{
    public string Group { get; init; } = string.Empty;
    public bool StartsGroup { get; init; }
    public bool IsManual { get; init; }
    public bool HasVerdict => Verdict is not null;
    public bool HasLimit => LimitText.Length > 0;
    public bool HasBaseline => BaselineText.Length > 0;
    public bool HasDetail => Detail.Length > 0;

    /// <summary>The same reading from the unit's earlier analyses, oldest first, the value shown last (DCM.07); null when there is none.</summary>
    public IReadOnlyList<double>? History { get; init; }

    /// <summary>"6 analyses · drifting up" beside the sparkline.</summary>
    public string HistoryText { get; init; } = string.Empty;

    /// <summary>The history drifts (shared block #6): the sparkline takes the warning colour.</summary>
    public bool HistoryDrifts { get; init; }

    public bool HasHistory => History is { Count: >= 2 };

    /// <summary>"Same model, 3 other units: median 8.1 (6.9–9.4)" (B4.02); empty when no unit of the same model has this analysis.</summary>
    public string PeerText { get; init; } = string.Empty;

    public bool HasPeers => PeerText.Length > 0;

    /// <summary>The sparkline's colour tone (<see cref="Olympus_2.Controls.MiniBar.BrushKey"/>).</summary>
    public string HistoryTone => HistoryDrifts ? "Warn" : "ChartSeries1";
    public string AccessibleName => $"{Label}: {MeasuredText}" + (Verdict is { } v ? $", {v.Label}" : string.Empty);
}

/// <summary>A group of lines (CT number, Uniformity, …).</summary>
public sealed record PhantomAnalysisGroup(string Name, IReadOnlyList<PhantomAnalysisLine> Lines);

/// <summary>Builds the Phantom analysis tab's lines (pure): criteria verdicts, baseline comparison and confirmed manual values.</summary>
public static class PhantomAnalysisLines
{
    public const string NotMeasured = "Not measured", Dash = "—";
    public const string NoLimitNoBaseline = "No ACR limit: judged against the unit's baseline once one is marked";
    public const string ConfirmText = "Confirm";

    /// <summary>A manual line with no suggestion from the app (the fluoroscopy mesh, the ultrasound cyst): the user reads the value.</summary>
    public const string ToReadText = "To read by eye";

    /// <summary>The chip of a manual line waiting for the user's value.</summary>
    public static StudyStateChip ConfirmChip { get; } = new("To confirm", LucideIconKind.Eye, StudyStates.Info);

    /// <summary>The tests judged against the baseline when the criteria table has no limit for them.</summary>
    public static bool HasBaselineRule(string test) => test is "noise" or "resolution";

    /// <summary>
    /// The groups, in the metrics' order. <paramref name="baseline"/> maps a test to the baseline series' measured value;
    /// <paramref name="confirmed"/> maps a manual test to the user's value. A null <paramref name="table"/> (no criteria table for the
    /// phantom) gives lines with no limit and no verdict.
    /// </summary>
    public static IReadOnlyList<PhantomAnalysisGroup> Build(IReadOnlyList<QaMetric> metrics, IReadOnlyDictionary<string, double>? baseline,
        IReadOnlyDictionary<string, double> confirmed, CriteriaTable? table, ProtocolFamily family, BaselineTolerances tolerances)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        var groups = new List<PhantomAnalysisGroup>();
        foreach (var group in metrics.GroupBy(m => m.Group))
        {
            var lines = group.Select(m => Line(m, baseline, confirmed, table, family, tolerances)).ToList();
            groups.Add(new PhantomAnalysisGroup(group.Key, lines.Select((l, i) => l with { Group = group.Key, StartsGroup = i == 0 }).ToList()));
        }
        return groups;
    }

    /// <summary>The value judged for a confirmed manual metric: the slice width's distance from nominal, else the value itself.</summary>
    public static double JudgedManual(QaMetric m, double value) => m.Test == "slice-width" && m.Expected is { } nominal ? Math.Abs(value - nominal) : value;

    private static PhantomAnalysisLine Line(QaMetric m, IReadOnlyDictionary<string, double>? baseline, IReadOnlyDictionary<string, double> confirmed,
        CriteriaTable? table, ProtocolFamily family, BaselineTolerances tolerances)
    {
        if (m.Missing is { } why)
            return new PhantomAnalysisLine(m.Test, m.Label, NotMeasured, string.Empty, string.Empty, why, m.RoiId, m.Window,
                new StudyStateChip(NotMeasured, LucideIconKind.Ban, StudyStates.Neutral));
        double? measured = m.Measured, judged = m.Judged;
        string detail = m.Detail;
        if (m.Manual)
        {
            if (!confirmed.TryGetValue(m.Test, out double value))
                return new PhantomAnalysisLine(m.Test, m.Label, measured is null ? ToReadText : "Suggested " + Number(measured, m.Unit), string.Empty,
                    string.Empty, detail, m.RoiId, m.Window, ConfirmChip) { IsManual = true };
            (measured, judged) = (value, JudgedManual(m, value));
        }
        double? b = baseline is not null && baseline.TryGetValue(m.Test, out double bv) ? bv : null;
        string baselineText = b is { } bb ? Number(bb, m.Unit) + (measured is { } mm ? " (Δ " + Signed(mm - bb, m.Unit) + ")" : string.Empty) : string.Empty;
        if (table is null)   // no criteria table judges this phantom (fluoroscopy, ultrasound): the test pages do
            return new PhantomAnalysisLine(m.Test, m.Label, Number(measured, m.Unit), string.Empty, baselineText, detail, m.RoiId, m.Window, null)
                { IsManual = m.Manual };
        var verdict = table.Evaluate(m.Test, family, judged ?? double.NaN);
        string limit;
        StudyStateChip chip;
        if (verdict.Outcome != CriteriaOutcome.NoLimit)
        {
            limit = $"{verdict.LimitText}{(m.Test is "uniformity" ? " HU (largest |edge − centre|)" : m.Test is "slice-width" ? " mm from nominal" : string.Empty)} · {verdict.Source}";
            chip = GroundTruthLines.Chip(verdict.Outcome);
        }
        else if (HasBaselineRule(m.Test) && measured is { } value && b is { } baseValue)
        {
            bool pass = m.Test == "noise"
                ? Math.Abs(value - baseValue) <= tolerances.NoisePercent / 100 * baseValue
                : value >= baseValue - tolerances.ResolutionLpPerCm;
            limit = m.Test == "noise"
                ? string.Create(CultureInfo.CurrentCulture, $"Within ±{tolerances.NoisePercent:0.#} % of the baseline")
                : string.Create(CultureInfo.CurrentCulture, $"At least the baseline − {tolerances.ResolutionLpPerCm:0.#} lp/cm");
            chip = GroundTruthLines.Chip(pass ? CriteriaOutcome.Pass : CriteriaOutcome.Fail);
        }
        else
        {
            limit = HasBaselineRule(m.Test) ? NoLimitNoBaseline : "No limit in " + table.Name;
            chip = GroundTruthLines.Chip(CriteriaOutcome.NoLimit);
        }
        return new PhantomAnalysisLine(m.Test, m.Label, Number(measured, m.Unit), limit, baselineText, detail, m.RoiId, m.Window, chip) { IsManual = m.Manual };
    }

    /// <summary>A value with its unit: HU to one decimal, other values (CNR, mm, lp/cm) to two at most.</summary>
    public static string Number(double? v, string unit) => v is { } x && double.IsFinite(x)
        ? x.ToString(unit == "HU" ? "0.0" : "0.0#", CultureInfo.CurrentCulture) + (unit.Length > 0 ? " " + unit : string.Empty) : Dash;

    private static string Signed(double v, string unit) =>
        v.ToString(unit == "HU" ? "+0.0;−0.0;0.0" : "+0.0#;−0.0#;0.0", CultureInfo.CurrentCulture) + (unit.Length > 0 ? " " + unit : string.Empty);

    /// <summary>The protocol family a series' description or body part suggests (Adult Abdomen when it names none).</summary>
    public static ProtocolFamilyChoice GuessFamily(string? text) => ProtocolFamilyChoice.Of(Olympus.PhantomQa.Ct.AcrCt464Analyzer.GuessFamily(text));
}
