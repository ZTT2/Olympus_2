using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Saved results on opening (WP-01c, architecture.md D123): a Complete or Signed verification shows the results stored
/// with it, never re-evaluated by a later rule; a Draft recalculates and says so when the lead-specification rule
/// changed a result.
/// </summary>
public partial class ShieldingVerificationEditorViewModel
{
    /// <summary>The notice on a Draft whose results the lead-specification rule changed when it was opened.</summary>
    public const string LeadSpecificationRecalculatedNotice =
        "Results recalculated: a lead specification on a non-lead barrier is now converted to the check energy.";

    /// <summary>
    /// The notice on an opened Complete or Signed verification whose stored results the rule would change on the next save
    /// (a deep copy is evaluated, <see cref="LeadSpecificationReview.Review"/>); null when nothing would change.
    /// </summary>
    private string? ReevaluationNotice()
    {
        var changes = LeadSpecificationReview.Review(_v, _design);
        if (changes.Count == 0) return null;
        var list = string.Join("; ", changes.Select(c =>
            $"{(string.IsNullOrWhiteSpace(c.BarrierName) ? c.BarrierKey : c.BarrierName)}: {c.StoredResult ?? "no result"} → {c.NewResult ?? "no result"}"));
        return "Saving or amending this verification re-evaluates it: a lead specification on a non-lead barrier is now converted " +
               $"to the check energy ({list}).";
    }

    /// <summary>A point's stored result as the point rows show it (its warnings are already in the stored reason).</summary>
    private PointEvaluation StoredEvaluation(ShieldingVerificationPoint p)
    {
        var openDistance = p.OpenDistance ?? p.ShieldedDistance;
        var expected = openDistance is { } d && d > 0 ? ShieldingVerificationCalculator.ExpectedOpenReading(_v, d, _design.TubeOutput) : null;
        return new PointEvaluation(p.Result ?? VerificationResults.Incomplete, p.ResultReason ?? "", p.Transmission, p.InferredLeadEquivalent,
            p.SpecifiedLeadEquivalent, p.BelowDetection, p.MeetsRequired, expected, Array.Empty<string>());
    }

    /// <summary>The void test with the threshold stored with the verification, when the current calculation gives another.</summary>
    private static VoidTestEvaluation StoredVoidTest(VoidTestEvaluation now, ShieldingVerificationBarrier barrier,
        IReadOnlyList<ShieldingVerificationPoint> points)
    {
        if (barrier.VoidThreshold is not { } stored || now.Threshold is { } t && Math.Abs(t - stored) <= 1e-9 * Math.Max(1, Math.Abs(stored)))
            return now;
        return now with
        {
            Threshold = stored,
            ThresholdBasis = "the threshold stored with this verification",
            SuggestedPoints = points.Where(p => p.ShieldedReading is { } r && r > stored).ToList()
        };
    }

    /// <summary>The stored results of the barriers the lead-specification rule concerns (a Draft, before it recalculates).</summary>
    private static Dictionary<string, (string? Result, double? Specified, bool? Meets)> LeadSpecificationResults(ShieldingVerification v)
    {
        var results = new Dictionary<string, (string?, double?, bool?)>(StringComparer.Ordinal);
        foreach (var barrier in v.Barriers.Where(LeadSpecification.Applies))
        {
            results[$"barrier:{barrier.BarrierKey}"] = (barrier.Result, null, null);
            foreach (var p in v.PointsFor(barrier))
                results[$"point:{p.PointKey}"] = (p.Result, p.SpecifiedLeadEquivalent, p.MeetsRequired);
        }

        return results;
    }

    /// <summary>True when a stored result of <paramref name="before"/> (never evaluated = no result) differs from the results now.</summary>
    private bool LeadSpecificationChanged(Dictionary<string, (string? Result, double? Specified, bool? Meets)> before)
    {
        if (before.Count == 0) return false;
        var now = LeadSpecificationResults(_v);
        return before.Any(x => x.Value.Result is not null && now.TryGetValue(x.Key, out var n) &&
                               (!string.Equals(n.Result, x.Value.Result, StringComparison.Ordinal) || n.Meets != x.Value.Meets ||
                                !Same(n.Specified, x.Value.Specified)));
    }

    private static bool Same(double? a, double? b) =>
        a is null ? b is null : b is not null && Math.Abs(a.Value - b.Value) <= 1e-9 * Math.Max(1, Math.Abs(a.Value));
}
