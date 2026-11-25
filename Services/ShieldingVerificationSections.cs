using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>The result of one barrier section (Thickness, Inspection or Void test) and why.</summary>
public sealed record SectionResult(string Result, string Reason)
{
    public bool IsTested => Result != VerificationResults.NotTested;
}

/// <summary>A barrier's void test: its result, the baseline and threshold in use, and the points read above it.</summary>
public sealed record VoidTestEvaluation(
    string Result,
    string Reason,
    double? Baseline,
    bool BaselineFromPoints,
    double? Threshold,
    string ThresholdBasis,
    IReadOnlyList<ShieldingVerificationPoint> SuggestedPoints)
{
    public SectionResult Section => new(Result, Reason);
}

/// <summary>
/// Pure calculations for the per-barrier sections of a shielding verification (Phase 8; architecture.md D27):
/// the inspection checklist, the void test with its threshold and suggested voids, and the barrier result as the
/// worst of its tested sections.
/// </summary>
public static class ShieldingVerificationSections
{
    public const string Thickness = "Thickness";
    public const string Inspection = "Inspection";
    public const string VoidTest = "Void test";

    /// <summary>A reading above this multiple of the baseline suggests a void (editable per barrier).</summary>
    public const double DefaultThresholdFactor = 2;

    /// <summary>The threshold is never above the expected reading through the specified shielding plus 10 %.</summary>
    public const double SpecificationMargin = 1.1;

    // ------------------------------------------------------------------ inspection

    /// <summary>
    /// Nothing answered → Not tested; any item failed → Fail; some unanswered → Incomplete; otherwise Pass
    /// (N/A counts as answered).
    /// </summary>
    public static SectionResult EvaluateInspection(ShieldingVerificationBarrier barrier, IEnumerable<ShieldingInspectionItem> items)
    {
        var answered = items.Where(i => i.IsAnswered && InspectionItems.Find(i.ItemCode) is not null)
            .GroupBy(i => i.ItemCode).Select(g => g.First()).ToList();
        var stage = string.IsNullOrWhiteSpace(barrier.InspectionStage) ? "" : $" ({barrier.InspectionStage!.ToLower(CultureInfo.CurrentCulture)})";
        if (answered.Count == 0) return new SectionResult(VerificationResults.NotTested, "Not inspected.");

        var failed = answered.Where(i => i.Result == InspectionItemResults.Fail).ToList();
        if (failed.Count > 0)
            return new SectionResult(VerificationResults.Fail,
                $"Inspection{stage} failed: {string.Join(", ", failed.Select(Describe))}.");

        var total = InspectionItems.All.Count;
        if (answered.Count < total)
            return new SectionResult(VerificationResults.Incomplete,
                $"Inspection{stage}: {answered.Count.ToString(CultureInfo.CurrentCulture)} of {total.ToString(CultureInfo.CurrentCulture)} items answered.");

        return new SectionResult(VerificationResults.Pass, $"Inspection{stage} passed (height checked to {barrier.InspectionHeightText}).");
    }

    private static string Describe(ShieldingInspectionItem item) =>
        string.IsNullOrWhiteSpace(item.Notes) ? item.Label.ToLower(CultureInfo.CurrentCulture) : $"{item.Label.ToLower(CultureInfo.CurrentCulture)} ({item.Notes!.Trim()})";

    // ------------------------------------------------------------------ void test

    /// <summary>The median shielded reading (gross, as read) of the points that have one, or null.</summary>
    public static double? MedianShieldedReading(IEnumerable<ShieldingVerificationPoint> points)
    {
        var readings = points.Select(p => p.ShieldedReading).OfType<double>().OrderBy(r => r).ToList();
        if (readings.Count == 0) return null;
        var mid = readings.Count / 2;
        return readings.Count % 2 == 1 ? readings[mid] : (readings[mid - 1] + readings[mid]) / 2;
    }

    /// <summary>
    /// The net reading expected through exactly the specified shielding at <paramref name="distance"/> metres from the
    /// check source (or focal spot): expected open reading × transmission of the specification at the check energy.
    /// Null when the energy, specification or reference reading isn't known, or when a lead specification on a non-lead
    /// barrier can't be converted from the design energy (<paramref name="designEnergies"/>, <see cref="LeadSpecification"/>).
    /// </summary>
    public static double? ExpectedShieldedForSpecification(ShieldingVerification v, ShieldingVerificationBarrier barrier, double distance,
        VerificationEnergy? energy, double? tubeOutput, IReadOnlyList<VerificationEnergy>? designEnergies = null)
    {
        if (energy is null || distance <= 0) return null;
        if (!ThicknessParser.TryParse(barrier.SpecifiedThickness, out var mm, out var isLead)) return null;
        if (LeadSpecification.Resolve(barrier.Material, mm, isLead, designEnergies, out _) is not { } spec) return null;
        var transmission = energy.Transmission(spec.Material, spec.Millimetres);
        if (transmission is not { } b) return null;
        return ShieldingVerificationCalculator.ExpectedOpenReading(v, distance, tubeOutput) is { } open ? open * b : null;
    }

    /// <summary>
    /// Any recorded void → Fail. Otherwise the result as entered (Pass, Fail, or Not tested). The threshold is the lower
    /// of factor × baseline (baseline = <see cref="ShieldingVerificationBarrier.VoidBaseline"/>, else the median
    /// shielded reading of the points) and the expected reading through the specification + 10 % plus background;
    /// points read above it are suggested as voids.
    /// </summary>
    public static VoidTestEvaluation EvaluateVoidTest(ShieldingVerification v, ShieldingVerificationBarrier barrier,
        IReadOnlyList<ShieldingVerificationPoint> points, IReadOnlyList<ShieldingVoid> voids, VerificationEnergy? energy,
        double? tubeOutput, double defaultDistance = SurveyPlanner.DefaultSourceDistance + SurveyPlanner.DefaultDetectorDistance,
        IReadOnlyList<VerificationEnergy>? designEnergies = null)
    {
        var fromPoints = barrier.VoidBaseline is null;
        var baseline = barrier.VoidBaseline ?? MedianShieldedReading(points);
        var factor = barrier.VoidThresholdFactor is { } f && f > 0 ? f : DefaultThresholdFactor;

        double? byBaseline = baseline is { } bl && bl > 0 ? bl * factor : null;
        var distances = points.Select(p => p.ShieldedDistance).OfType<double>().Where(d => d > 0).OrderBy(d => d).ToList();
        var distance = distances.Count > 0 ? distances[distances.Count / 2] : defaultDistance;
        double? bySpecification = ExpectedShieldedForSpecification(v, barrier, distance, energy, tubeOutput, designEnergies) is { } net
            ? net * SpecificationMargin + (v.Background ?? 0)
            : null;

        double? threshold;
        string basis;
        var unit = v.ReadingUnit;
        if (byBaseline is { } a && bySpecification is { } s)
        {
            threshold = Math.Min(a, s);
            basis = a <= s
                ? $"{Fmt(factor)} × baseline (lower than the expected reading for the specification + 10 %, {Fmt(s)} {unit})"
                : $"expected reading for the specification + 10 % (lower than {Fmt(factor)} × baseline, {Fmt(a)} {unit})";
        }
        else if (byBaseline is { } onlyA)
        {
            threshold = onlyA;
            basis = $"{Fmt(factor)} × baseline (no expected reading for the specification)";
        }
        else if (bySpecification is { } onlyS)
        {
            threshold = onlyS;
            basis = "expected reading for the specification + 10 % (no baseline yet)";
        }
        else
        {
            threshold = null;
            basis = "Enter a baseline reading, or shielded readings at the points, to set a threshold.";
        }

        var suggested = threshold is { } t
            ? points.Where(p => p.ShieldedReading is { } r && r > t).ToList()
            : new List<ShieldingVerificationPoint>();

        string result;
        string reason;
        if (voids.Count > 0)
        {
            result = VerificationResults.Fail;
            var names = voids.Select((x, i) => string.IsNullOrWhiteSpace(x.Description) ? x.DisplayName(i) : $"{x.DisplayName(i)} ({x.Description!.Trim()})");
            reason = $"{voids.Count.ToString(CultureInfo.CurrentCulture)} void{(voids.Count == 1 ? "" : "s")} found: {string.Join(", ", names)}.";
        }
        else if (barrier.VoidTestResult == VerificationResults.Pass)
        {
            result = VerificationResults.Pass;
            reason = "Void test found no voids" + Detail(barrier) + ".";
        }
        else if (barrier.VoidTestResult == VerificationResults.Fail)
        {
            result = VerificationResults.Fail;
            reason = "Void test failed" + Detail(barrier) + ".";
        }
        else
        {
            result = VerificationResults.NotTested;
            reason = "No void test.";
        }

        return new VoidTestEvaluation(result, reason, baseline, fromPoints && baseline is not null, threshold, basis, suggested);
    }

    private static string Detail(ShieldingVerificationBarrier b)
    {
        var parts = new[] { b.VoidTestMethod, b.VoidTestCoverage is { } c ? $"{c.ToLower(CultureInfo.CurrentCulture)} coverage" : null }
            .Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        return parts.Count == 0 ? "" : $" ({string.Join(", ", parts.Select(p => p!.ToLower(CultureInfo.CurrentCulture)))})";
    }

    // ------------------------------------------------------------------ barrier

    /// <summary>
    /// The barrier result: the worst of its tested sections (none tested → Not tested). The reason is the governing
    /// section's, prefixed with the section name when more than one section was tested.
    /// </summary>
    public static SectionResult Combine(SectionResult thickness, SectionResult inspection, SectionResult voidTest)
    {
        var sections = new[] { (Name: Thickness, S: thickness), (Name: Inspection, S: inspection), (Name: VoidTest, S: voidTest) };
        var tested = sections.Where(x => x.S.IsTested).ToList();
        if (tested.Count == 0) return new SectionResult(VerificationResults.NotTested, "No points measured, not inspected and no void test.");

        var worst = tested.OrderBy(x => VerificationResults.Rank(x.S.Result)).First();
        if (tested.Count == 1) return worst.S;
        if (worst.S.Result == VerificationResults.Pass)
            return new SectionResult(VerificationResults.Pass,
                $"{string.Join(", ", tested.Select(x => x.Name.ToLower(CultureInfo.CurrentCulture)))} pass. {thickness.Reason}".Trim());
        return new SectionResult(worst.S.Result, $"{worst.Name}: {worst.S.Reason}");
    }

    private static string Fmt(double d) => VerificationTextFormat.Show(d);
}

/// <summary>Three significant figures for messages (no UI dependency).</summary>
internal static class VerificationTextFormat
{
    public static string Show(double v) =>
        v == 0 ? "0"
        : Math.Abs(v) >= 100 ? v.ToString("0", CultureInfo.CurrentCulture)
        : Math.Abs(v) >= 10 ? v.ToString("0.#", CultureInfo.CurrentCulture)
        : Math.Abs(v) >= 0.01 ? v.ToString("0.###", CultureInfo.CurrentCulture)
        : v.ToString("0.###E+0", CultureInfo.CurrentCulture);
}
