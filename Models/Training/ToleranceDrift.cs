using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Training;

/// <summary>
/// A QC criterion for "What drift looks like" (SPH.05): its limit, the value at no error, and the training image that shows the error
/// (null for a reading with no image, such as kV accuracy).
/// </summary>
public sealed record DriftCriterion(string Key, string Name, string Unit, double Baseline, double Limit, ArtifactKind? Artifact, string LimitText)
{
    /// <summary>The value at <paramref name="fraction"/> of the limit's allowed error (0.5, 1, 1.5).</summary>
    public double ValueAt(double fraction) => Baseline + fraction * (Limit - Baseline);
}

/// <summary>One step of a criterion: the value at a share of the limit and its verdict.</summary>
public sealed record DriftStep(double Fraction, double Value, string Verdict, string ValueText);

/// <summary>A weekly series that drifts past the limit, and where the trend statistics flag it first.</summary>
public sealed record DriftSeries(IReadOnlyList<double> Values, int? FlaggedWeek, int? FailedWeek)
{
    /// <summary>"Drift flagged in week 7, 3 weeks before it failed in week 10."</summary>
    public string Text => (FlaggedWeek, FailedWeek) switch
    {
        ({ } f, { } x) when f < x => $"Drift flagged in week {f}, {x - f} {(x - f == 1 ? "week" : "weeks")} before it failed in week {x}.",
        (_, { } x) => $"No early warning: it failed in week {x}.",
        _ => "It stayed within the limit."
    };
}

/// <summary>
/// "What drift looks like" (SPH.05, pure): per QC criterion, the value and image at 50 %, 100 % and 150 % of the limit, so tolerances make
/// sense; and a weekly series drifting toward the limit, with the week the shared trend statistics (<see cref="TrendStatistics.Drift"/>,
/// block #6) flag it before it fails.
/// </summary>
public static class ToleranceDrift
{
    public static IReadOnlyList<double> Fractions { get; } = [0.5, 1.0, 1.5];

    /// <summary>The weeks of a drift series: eight steady, then a slow climb past the limit.</summary>
    public const int Weeks = 18;

    public static IReadOnlyList<DriftCriterion> All { get; } =
    [
        new("ct-uniformity", "CT uniformity (edge − centre)", "HU", 0, 5, ArtifactKind.Cupping, "≤ 5 HU"),
        new("ct-water", "CT number of water", "HU", 0, 5, ArtifactKind.Offset, "within ±5 HU"),
        new("ct-noise", "CT noise", "HU", 4, 4.8, ArtifactKind.Noise, "baseline 4.0 HU + 20 %"),
        new("kv", "kV accuracy at 80 kV", "kV", 80, 84, null, "within ±5 %"),
        new("reproducibility", "Output reproducibility (CV)", "%", 0, 5, null, "CV ≤ 5 %"),
        new("light-field", "Light field to X-ray field (100 cm)", "cm", 0, 2, null, "≤ 2 % of SID")
    ];

    /// <summary>The three steps of <paramref name="criterion"/>: Pass at half the limit, At limit, Fail at one and a half.</summary>
    public static IReadOnlyList<DriftStep> Steps(DriftCriterion criterion)
    {
        ArgumentNullException.ThrowIfNull(criterion);
        return Fractions.Select(f =>
        {
            var v = criterion.ValueAt(f);
            var verdict = f < 1 ? "Pass" : f > 1 ? "Fail" : "At limit";
            return new DriftStep(f, v, verdict, v.ToString("0.#", CultureInfo.CurrentCulture) + " " + criterion.Unit);
        }).ToList();
    }

    /// <summary>The training image strength for a step: the error itself (noise images take the SD).</summary>
    public static double ImageStrength(DriftCriterion criterion, DriftStep step)
    {
        ArgumentNullException.ThrowIfNull(criterion);
        ArgumentNullException.ThrowIfNull(step);
        return criterion.Artifact == ArtifactKind.Noise ? step.Value : step.Value - criterion.Baseline;
    }

    /// <summary>
    /// <see cref="Weeks"/> weekly values for <paramref name="criterion"/>: eight steady weeks near the baseline, then a slow climb that passes the limit;
    /// with the first week <see cref="TrendStatistics.Drift"/> flags and the first week out of limit (both counted from 1).
    /// </summary>
    public static DriftSeries Series(DriftCriterion criterion, int seed = 3)
    {
        ArgumentNullException.ThrowIfNull(criterion);
        var random = new Random(seed);
        var span = criterion.Limit - criterion.Baseline;
        var values = new List<double>();
        for (var week = 0; week < Weeks; week++)
        {
            var trend = week < 8 ? 0 : (week - 7) * span * 0.13;
            values.Add(criterion.Baseline + trend + (random.NextDouble() - 0.5) * span * 0.08);
        }

        bool Out(double v) => criterion.Limit >= criterion.Baseline ? v > criterion.Limit : v < criterion.Limit;
        double? high = criterion.Limit >= criterion.Baseline ? criterion.Limit : null;
        double? low = criterion.Limit < criterion.Baseline ? criterion.Limit : null;
        int? failed = null, flagged = null;
        for (var i = 0; i < values.Count; i++)
        {
            if (failed is null && Out(values[i])) failed = i + 1;
            if (flagged is null && TrendStatistics.Drift(values.Take(i + 1).ToList(), low, high, Out(values[i])) is not null) flagged = i + 1;
        }

        return new DriftSeries(values, flagged, failed);
    }
}
