using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>
/// One barrier of a Complete or Signed verification that the lead-specification rule concerns (D123): its stored result
/// beside the result the rule gives. <see cref="WrongPass"/>: stored Pass, now Fail, Inconclusive or Incomplete.
/// </summary>
public sealed record LeadSpecificationReviewEntry(
    int DesignId,
    int VerificationId,
    DateTime Date,
    string Status,
    string BarrierKey,
    string? BarrierName,
    string? Material,
    string? Specification,
    string? StoredResult,
    string? NewResult,
    string? NewReason)
{
    public bool WrongPass => StoredResult == VerificationResults.Pass && NewResult != VerificationResults.Pass;
}

/// <summary>
/// The review of saved verifications for the lead-specification rule (WP-01c, M07-1; architecture.md D123): every Complete
/// or Signed verification with a non-lead barrier whose specification reads as mm Pb and that has measured points,
/// evaluated again on a deep copy in memory, listed when the rule changes a barrier's result (an amended or unaffected
/// record drops out). Read-only: a saved verification is never re-evaluated or written here; a
/// person amends it through the normal path.
/// </summary>
public static class LeadSpecificationReview
{
    /// <summary>The review list's section and reason.</summary>
    public const string Reason = "Lead specification on a non-lead barrier";

    private static readonly JsonSerializerOptions CopyOptions = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    /// <summary>A barrier the rule concerns: a lead specification on a non-lead barrier, with a point that has both readings.</summary>
    public static bool IsCandidate(ShieldingVerification v, ShieldingVerificationBarrier barrier) =>
        LeadSpecification.Applies(barrier) && v.PointsFor(barrier).Any(p => p.OpenReading is not null && p.ShieldedReading is not null);

    /// <summary>
    /// The barriers of one saved verification whose result the rule changes (none unless it is Complete or Signed);
    /// <paramref name="stored"/> is not changed.
    /// </summary>
    public static List<LeadSpecificationReviewEntry> Review(ShieldingVerification stored, ShieldingDesign? design)
    {
        var list = new List<LeadSpecificationReviewEntry>();
        if (!stored.IsComplete || stored.Id is not { } id || !stored.Barriers.Any(b => IsCandidate(stored, b))) return list;

        var copy = DeepCopy(stored);
        ShieldingVerificationCalculator.Evaluate(copy, design);
        foreach (var barrier in stored.Barriers.Where(b => IsCandidate(stored, b)))
        {
            var now = copy.Barriers.First(b => b.BarrierKey == barrier.BarrierKey);
            if (string.Equals(now.Result, barrier.Result, StringComparison.Ordinal)) continue;
            list.Add(new LeadSpecificationReviewEntry(stored.DesignId, id, stored.Date, stored.Status, barrier.BarrierKey, barrier.BarrierName,
                barrier.Material, barrier.SpecifiedThickness, barrier.Result, now.Result, now.ResultReason));
        }

        return list;
    }

    /// <summary>Wrong passes first; otherwise the order is kept.</summary>
    public static List<LeadSpecificationReviewEntry> Rank(IEnumerable<LeadSpecificationReviewEntry> entries) =>
        entries.OrderByDescending(e => e.WrongPass).ToList();

    /// <summary>The review list over every saved design's verifications, ranked. Verifications are only read.</summary>
    public static List<LeadSpecificationReviewEntry> ScanVerifications()
    {
        var entries = new List<LeadSpecificationReviewEntry>();
        var designs = ShieldingManager.GetDesignCountsByUnit().Keys.Order()
            .SelectMany(unitId => ShieldingManager.GetDesignsForUnit(unitId))
            .Where(d => d.DesignID is not null)
            .OrderBy(d => d.DesignID);
        foreach (var summary in designs)
        {
            var verifications = ShieldingVerificationManager.GetForDesign(summary.DesignID!.Value).Where(v => v.IsComplete).ToList();
            if (verifications.Count == 0) continue;
            var design = ShieldingManager.GetDesign(summary.DesignID.Value);
            foreach (var row in verifications)
                if (row.Id is { } vid && ShieldingVerificationManager.Get(vid) is { } v)
                    entries.AddRange(Review(v, design));
        }

        return Rank(entries);
    }

    /// <summary>A deep copy of a verification, to evaluate without touching the loaded one.</summary>
    internal static ShieldingVerification DeepCopy(ShieldingVerification v) =>
        JsonSerializer.Deserialize<ShieldingVerification>(JsonSerializer.Serialize(v, CopyOptions), CopyOptions)!;
}
