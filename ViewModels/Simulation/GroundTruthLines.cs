using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Lucide.Avalonia;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Truth;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A protocol family of the Ground truth tab's picker.</summary>
public sealed record ProtocolFamilyChoice(ProtocolFamily Family, string Label)
{
    /// <summary>The five families of the ACR criteria (the lead's digest A), as the scan presets name them.</summary>
    public static IReadOnlyList<ProtocolFamilyChoice> All { get; } =
    [
        new(ProtocolFamily.AdultHead, "Adult Head"), new(ProtocolFamily.AdultAbdomen, "Adult Abdomen"), new(ProtocolFamily.PediatricHead, "Pediatric Head"),
        new(ProtocolFamily.PediatricAbdomen, "Pediatric Abdomen"), new(ProtocolFamily.HighResolutionChest, "High-Resolution Chest"),
    ];

    /// <summary>The MRI families (the ACR MRI limits differ at 3 T).</summary>
    public static IReadOnlyList<ProtocolFamilyChoice> Mr { get; } =
        [new(ProtocolFamily.MrBelowThreeTesla, "Below 3 T"), new(ProtocolFamily.MrThreeTesla, "3 T")];

    /// <summary>The X-ray families of the flat-field and mammography phantom analyses: the detector's bucky, or mammography.</summary>
    public static IReadOnlyList<ProtocolFamilyChoice> XRay { get; } =
        [new(ProtocolFamily.RadiographyTable, "Table bucky"), new(ProtocolFamily.RadiographyWall, "Wall bucky"), new(ProtocolFamily.Mammography, "Mammography")];

    /// <summary>The choice of <paramref name="family"/>.</summary>
    public static ProtocolFamilyChoice Of(ProtocolFamily family) => All.Concat(Mr).Concat(XRay).First(c => c.Family == family);

    /// <summary>The families a choice of <paramref name="family"/> picks among: the CT, MRI or X-ray ones.</summary>
    public static IReadOnlyList<ProtocolFamilyChoice> GroupOf(ProtocolFamily family) =>
        Mr.Any(c => c.Family == family) ? Mr : XRay.Any(c => c.Family == family) ? XRay : All;

    /// <summary>The family a scan preset's name stands for (Adult Abdomen when it names none).</summary>
    public static ProtocolFamilyChoice ForPreset(string? presetName) =>
        All.FirstOrDefault(f => presetName is not null && presetName.StartsWith(f.Label, System.StringComparison.OrdinalIgnoreCase)) ?? All[1];

    public override string ToString() => Label;
}

/// <summary>An ROI preset of the Ground truth tab's picker.</summary>
public sealed record RoiPresetChoice(RoiPreset Preset, string Label)
{
    public static IReadOnlyList<RoiPresetChoice> All { get; } =
        [new(RoiPreset.Acr2017, "ACR 2017"), new(RoiPreset.SeventyPercentOfDiameter, "70 % of diameter")];

    public override string ToString() => Label;
}

/// <summary>
/// One line of the Ground truth tab: a metric judged against the selected criteria table (with a Pass/Fail chip, icon + word) or one ROI's
/// reading (no chip); the measured, true and difference texts; the limit and its source; the ROI it selects and the window it applies.
/// </summary>
public sealed record GroundTruthLine(string Label, string MeasuredText, string TrueText, string DifferenceText, string LimitText, string Detail,
    string? RoiId, AcrWindow Window, StudyStateChip? Verdict)
{
    /// <summary>The group the line belongs to (CT number, Uniformity, …).</summary>
    public string Group { get; init; } = string.Empty;

    /// <summary>The first line of its group: the list shows the group's name above it.</summary>
    public bool StartsGroup { get; init; }

    public bool HasVerdict => Verdict is not null;

    public bool HasLimit => LimitText.Length > 0;

    public bool HasDetail => Detail.Length > 0;

    /// <summary>What a screen reader hears for the line.</summary>
    public string AccessibleName =>
        $"{Label}: measured {MeasuredText}, true {TrueText}" + (Verdict is { } v ? $", {v.Label}" : string.Empty);
}

/// <summary>A group of the Ground truth tab (CT number, Uniformity, Noise, Low contrast, Resolution, Slice width).</summary>
public sealed record GroundTruthGroup(string Name, IReadOnlyList<GroundTruthLine> Lines);

/// <summary>Builds the Ground truth tab's lines from the measurements and a criteria table (pure).</summary>
public static class GroundTruthLines
{
    public const string NotMeasured = "Not measured", Dash = "—";

    /// <summary>The low-contrast d′ rows' hint (Siemens-kernels addendum §3).</summary>
    public const string DPrimeHint = "How visible the rod is to a model observer; unlike CNR it counts noise grain and blur";

    /// <summary>The chip of a row that is reported only (low-contrast d′).</summary>
    public static StudyStateChip ReportedChip { get; } = new("Reported · no ACR limit", LucideIconKind.Info, StudyStates.Neutral);

    /// <summary>What a test without an ACR limit says (noise: the physicist sets it from a baseline).</summary>
    public const string NoLimitText = "No ACR limit";

    private static readonly IReadOnlyList<(TruthTest Test, string Name)> Order =
    [
        (TruthTest.CtNumber, "CT number"), (TruthTest.Uniformity, "Uniformity"), (TruthTest.Noise, "Noise"), (TruthTest.LowContrast, "Low contrast"),
        (TruthTest.Resolution, "Resolution"), (TruthTest.SliceWidth, "Slice width"),
    ];

    /// <summary>The groups: each metric with its verdict, then the ROI readings of its test (inserts merged into their metric).</summary>
    public static IReadOnlyList<GroundTruthGroup> Build(IReadOnlyList<AcrMetric> metrics, IReadOnlyList<TruthRow> rows, CriteriaTable table, ProtocolFamily family)
    {
        var byRoi = rows.ToDictionary(r => r.Roi.Id);
        var groups = new List<GroundTruthGroup>();
        // One row per measurement: an ROI that a CT number metric reads (the inserts, the module-3 centre's water) is that metric's row.
        var merged = metrics.Where(m => m.Group == TruthTest.CtNumber).Select(m => m.RoiId).ToHashSet();
        foreach ((TruthTest test, string name) in Order)
        {
            var lines = new List<GroundTruthLine>();
            foreach (AcrMetric metric in metrics.Where(m => m.Group == test)) lines.Add(Line(metric, byRoi, table, family));
            foreach (TruthRow row in rows.Where(r => r.Roi.Test == test && !merged.Contains(r.Roi.Id))) lines.Add(Line(row));
            if (lines.Count > 0) groups.Add(new GroundTruthGroup(name, lines.Select((l, i) => l with { Group = name, StartsGroup = i == 0 }).ToList()));
        }
        return groups;
    }

    private static GroundTruthLine Line(AcrMetric m, IReadOnlyDictionary<string, TruthRow> rows, CriteriaTable table, ProtocolFamily family)
    {
        if (m.Missing == AcrCtMetrics.NotMeasurableNoNoise)
            return new GroundTruthLine(m.Label, m.Missing, Dash, Dash, string.Empty, string.Empty, m.RoiId, m.Window, null);
        if (m.Missing is { } why)
            return new GroundTruthLine(m.Label, NotMeasured, Dash, Dash, string.Empty, why, m.RoiId, m.Window,
                new StudyStateChip(NotMeasured, LucideIconKind.Ban, StudyStates.Neutral));
        if (m.Test.StartsWith(LowContrastDetectability.TestPrefix, System.StringComparison.Ordinal))
            return new GroundTruthLine(m.Label, Number(m.Measured, m.Unit), Number(m.True, m.Unit), Difference(m.Measured, m.True, m.Unit), DPrimeHint, m.Detail,
                m.RoiId, m.Window, ReportedChip);
        var verdict = table.Evaluate(m.Test, family, m.Judged ?? double.NaN);
        string measured = Number(m.Measured, m.Unit);
        if (m.Test.StartsWith("ct-number:", System.StringComparison.Ordinal) && m.RoiId is { } id && rows.TryGetValue(id, out var row) && row.Measured is { Pixels: > 1 } r)
            measured = string.Create(CultureInfo.CurrentCulture, $"{r.MeanHu:0.0} ± {r.SdHu:0.0} HU");
        string limit = verdict.Outcome == CriteriaOutcome.NoLimit ? (m.Test == "noise" ? NoLimitText + ": set by your physicist from a baseline" : NoLimitText + " in " + table.Name)
            : $"{verdict.LimitText}{(m.Test is "uniformity" ? " HU (largest |edge − centre|)" : m.Test is "slice-width" ? " mm from nominal" : string.Empty)} · {verdict.Source}";
        return new GroundTruthLine(m.Label, measured, Number(m.True, m.Unit), Difference(m.Measured, m.True, m.Unit), limit, m.Detail, m.RoiId, m.Window,
            Chip(verdict.Outcome));
    }

    private static GroundTruthLine Line(TruthRow row)
    {
        string measured = row.Measured is { Pixels: > 1 } r ? string.Create(CultureInfo.CurrentCulture, $"{r.MeanHu:0.0} ± {r.SdHu:0.0} HU") : NotMeasured;
        string truth = row.ExpectedHu is { } e ? string.Create(CultureInfo.CurrentCulture, $"{e:0.0} HU") + (row.ExpectedFromReference ? string.Empty : " (estimate)") : Dash;
        string detail = string.Create(CultureInfo.CurrentCulture, $"ROI {System.Math.PI * row.Roi.RadiusMm * row.Roi.RadiusMm:0} mm² at z {row.Roi.ZMm:0.#} mm");
        return new GroundTruthLine(row.Roi.Label, measured, truth, Difference(row.Measured?.MeanHu, row.ExpectedHu, "HU"), string.Empty, detail, row.Roi.Id,
            WindowFor(row.Roi.Test), null);
    }

    /// <summary>The verdict chip: Pass (check), Pass within the "must" only (warning), Fail (x), No limit (neutral).</summary>
    public static StudyStateChip Chip(CriteriaOutcome outcome) => outcome switch
    {
        CriteriaOutcome.Pass => new("Pass", LucideIconKind.CircleCheck, StudyStates.Pass),
        CriteriaOutcome.PassOutsideShould => new("Pass (must only)", LucideIconKind.TriangleExclamationPoint, StudyStates.Warning),
        CriteriaOutcome.Fail => new("Fail", LucideIconKind.CircleX, StudyStates.Fail),
        _ => new("No limit", LucideIconKind.Minus, StudyStates.Neutral),
    };

    private static AcrWindow WindowFor(TruthTest test) => test switch
    {
        TruthTest.CtNumber => AcrWindows.CtNumber,
        TruthTest.LowContrast => AcrWindows.LowContrast,
        TruthTest.Resolution => AcrWindows.Resolution,
        TruthTest.SliceWidth => AcrWindows.Alignment,
        _ => AcrWindows.Uniformity,
    };

    private static string Number(double? v, string unit) => v is { } x && double.IsFinite(x)
        ? string.Create(CultureInfo.CurrentCulture, $"{x:0.0#}") + (unit.Length > 0 ? " " + unit : string.Empty) : Dash;

    private static string Difference(double? measured, double? truth, string unit) => measured is { } m && truth is { } t && double.IsFinite(m) && double.IsFinite(t)
        ? string.Create(CultureInfo.CurrentCulture, $"{m - t:+0.0#;−0.0#;0.0}") + (unit.Length > 0 ? " " + unit : string.Empty) : Dash;
}
