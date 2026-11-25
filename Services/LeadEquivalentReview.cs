using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>Where a saved lead equivalent stands against the A14-21 correction.</summary>
public enum LeadEquivalentReviewState
{
    /// <summary>The stored value is the legacy result and the corrected rule gives a different one.</summary>
    Affected,

    /// <summary>The stored value is the legacy result and no correction is available yet.</summary>
    PendingCorrection,

    /// <summary>The stored value matches neither the legacy nor the current calculation.</summary>
    Differs
}

/// <summary>One barrier on the review list. Values are mm Pb; <see cref="BarrierKey"/> is the verification key.</summary>
public sealed record LeadEquivalentReviewEntry(
    int DesignId,
    string BarrierKey,
    string? BarrierName,
    LeadEquivalentReviewState State,
    double Stored,
    double Legacy,
    double Corrected,
    bool PossiblyUnderShielded);

/// <summary>
/// A verification whose snapshot of a barrier's required lead equivalent is the legacy value that the correction changes,
/// beside the corrected value. <see cref="DesignCorrected"/>: the design itself already holds the corrected value.
/// </summary>
public sealed record LeadEquivalentVerificationEntry(
    int DesignId,
    string BarrierKey,
    string? BarrierName,
    int VerificationId,
    DateTime Date,
    double SnapshotRequiredLeadEquivalent,
    double Corrected,
    bool DesignCorrected);

/// <summary>A barrier to show (a copy, never the loaded barrier) and the note to show with it, if any.</summary>
public sealed record LeadEquivalentDisplay(ShieldingBarrier Barrier, string? Note);

/// <summary>
/// Reviews saved lead equivalents for the A14-21 correction: a non-lead primary barrier of a radiographic design with
/// Custom preshielding had the typed mm of its own material subtracted as mm of lead. Each candidate is recalculated
/// exactly as the design report does it, with the rule in force and with the legacy rule, and compared with the stored
/// value. Nothing here writes; <see cref="ShieldingManager.RecalculateLeadEquivalents"/> stores corrections.
/// </summary>
public static class LeadEquivalentReview
{
    /// <summary>Two lead equivalents within this many mm Pb are the same value.</summary>
    public const double Tolerance = 0.005;

    /// <summary>The note on a barrier whose value is understated while the correction is not yet available.</summary>
    public const string PendingNote = "Lead equivalent understated; correction waiting for Q1";

    /// <summary>The review list's text for <see cref="LeadEquivalentReviewState.Differs"/>.</summary>
    public const string DiffersText = "Stored value differs from the current calculation";

    private static CultureInfo C => CultureInfo.CurrentCulture;

    /// <summary>The note on an affected barrier shown with its corrected value.</summary>
    public static string CorrectedNote(DateTime recalculated, double approvedValue) =>
        $"Lead equivalent recalculated {recalculated.ToString("d", C)} (software correction); " +
        $"value when approved: {approvedValue.ToString("0.##", C)} mm Pb";

    /// <summary>A barrier the correction can concern: non-lead, primary, Custom preshielding with an amount, in a radiographic design.</summary>
    public static bool IsCandidate(ShieldingDesign design, ShieldingBarrier barrier) =>
        !design.IsNm && !design.IsCt && !design.IsOutside &&
        !string.Equals(barrier.Material, "Lead", StringComparison.Ordinal) &&
        barrier.BarrierType == "Primary" &&
        barrier.Preshielding == ShieldingConstantsService.PreshieldCustom &&
        barrier.PreshieldingCustom is > 0;

    /// <summary>The listed barriers of one design, in barrier order.</summary>
    public static List<LeadEquivalentReviewEntry> ReviewDesign(ShieldingDesign design) =>
        Reviewed(design).Select(r => r.Entry).ToList();

    /// <summary>Possibly under-shielded barriers first; otherwise the order is kept.</summary>
    public static List<LeadEquivalentReviewEntry> Rank(IEnumerable<LeadEquivalentReviewEntry> entries) =>
        entries.OrderByDescending(e => e.PossiblyUnderShielded).ToList();

    /// <summary>The review list over every saved design, ranked.</summary>
    public static List<LeadEquivalentReviewEntry> ScanAllDesigns() => Rank(RadiographicDesigns().SelectMany(ReviewDesign));

    /// <summary>Every saved radiographic design with its barriers, in design id order.</summary>
    private static IEnumerable<ShieldingDesign> RadiographicDesigns() =>
        ShieldingManager.GetDesignCountsByUnit().Keys.Order()
            .SelectMany(unitId => ShieldingManager.GetDesignsForUnit(unitId))
            .Where(d => d is { IsNm: false, IsCt: false, IsOutside: false })
            .OrderBy(d => d.DesignID)
            .Select(d => ShieldingManager.GetDesign(d.DesignID))
            .OfType<ShieldingDesign>();

    /// <summary>
    /// Every verification, of any saved radiographic design, whose snapshot of a candidate barrier's required lead
    /// equivalent is the legacy value where the corrected rule gives another (joined on design id and barrier key).
    /// Found from the stored data alone, so it does not depend on whether the design was recalculated yet. Empty while
    /// no correction is available. Verifications are only read.
    /// </summary>
    public static List<LeadEquivalentVerificationEntry> ScanVerifications()
    {
        var result = new List<LeadEquivalentVerificationEntry>();
        if (ArcherCalculator.ActiveRuleIsLegacy) return result;
        foreach (var design in RadiographicDesigns())
        {
            if (design.DesignID is not { } designId || !design.Barriers.Any(b => IsCandidate(design, b))) continue;
            var plan = ShieldingReportService.CalculationFloorplan(design);
            var changed = new Dictionary<string, (ShieldingBarrier Barrier, double Now, double Old)>(StringComparer.Ordinal);
            foreach (var barrier in design.Barriers.Where(b => IsCandidate(design, b)))
                if (Values(design, barrier, plan) is { } v && !Same(v.Now, v.Old))
                    changed.TryAdd(ShieldingVerificationBarrier.KeyFor(barrier), (barrier, v.Now, v.Old));
            if (changed.Count == 0) continue;

            foreach (var summary in ShieldingVerificationManager.GetForDesign(designId))
            {
                if (summary.Id is not { } id || ShieldingVerificationManager.Get(id) is not { } verification) continue;
                foreach (var vb in verification.Barriers)
                    if (changed.TryGetValue(vb.BarrierKey, out var c) && vb.RequiredLeadEquivalent is { } snapshot && Same(snapshot, c.Old))
                        result.Add(new LeadEquivalentVerificationEntry(designId, vb.BarrierKey, c.Barrier.Name, id, verification.Date,
                            snapshot, c.Now, c.Barrier.RequiredLeadEquivalent is { } stored && Same(stored, c.Now)));
            }
        }

        return result;
    }

    /// <summary>
    /// The barrier to show: a copy with the corrected lead equivalent and its note when affected, the stored value with
    /// <see cref="PendingNote"/> when pending, else the stored value without a note. <paramref name="today"/> defaults to today.
    /// </summary>
    public static LeadEquivalentDisplay ForDisplay(ShieldingDesign design, ShieldingBarrier barrier, DateTime? today = null)
    {
        var copy = barrier.Clone();
        var entry = IsCandidate(design, barrier) ? Review(design, barrier, ShieldingReportService.CalculationFloorplan(design)) : null;
        switch (entry?.State)
        {
            case LeadEquivalentReviewState.Affected:
                copy.RequiredLeadEquivalent = entry.Corrected;
                return new LeadEquivalentDisplay(copy, CorrectedNote(today ?? DateTime.Today, entry.Stored));
            case LeadEquivalentReviewState.PendingCorrection:
                return new LeadEquivalentDisplay(copy, PendingNote);
            default:
                return new LeadEquivalentDisplay(copy, null);
        }
    }

    /// <summary>The design's barriers with each affected barrier replaced by a copy holding the corrected value (for seeding).</summary>
    internal static List<ShieldingBarrier> WithCorrectedValues(ShieldingDesign design)
    {
        var corrected = Reviewed(design).Where(r => r.Entry.State == LeadEquivalentReviewState.Affected)
            .ToDictionary(r => r.Barrier, r => r.Entry.Corrected);   // ShieldingBarrier compares by reference
        return design.Barriers.Select(b =>
        {
            if (!corrected.TryGetValue(b, out var value)) return b;
            var copy = b.Clone();
            copy.RequiredLeadEquivalent = value;
            return copy;
        }).ToList();
    }

    /// <summary>Each listed barrier of the design with its entry, in barrier order.</summary>
    internal static List<(ShieldingBarrier Barrier, LeadEquivalentReviewEntry Entry)> Reviewed(ShieldingDesign design)
    {
        var list = new List<(ShieldingBarrier, LeadEquivalentReviewEntry)>();
        if (!design.Barriers.Any(b => IsCandidate(design, b))) return list;
        var plan = ShieldingReportService.CalculationFloorplan(design);
        foreach (var barrier in design.Barriers)
            if (IsCandidate(design, barrier) && Review(design, barrier, plan) is { } entry)
                list.Add((barrier, entry));
        return list;
    }

    private static LeadEquivalentReviewEntry? Review(ShieldingDesign design, ShieldingBarrier barrier, FloorplanModel? plan)
    {
        if (barrier.RequiredLeadEquivalent is not { } stored || Values(design, barrier, plan) is not { } values) return null;
        var (now, old) = values;

        LeadEquivalentReviewState state;
        if (Same(stored, old))
        {
            if (ArcherCalculator.ActiveRuleIsLegacy) state = LeadEquivalentReviewState.PendingCorrection;
            else if (!Same(now, old)) state = LeadEquivalentReviewState.Affected;
            else return null;
        }
        else if (!Same(stored, now)) state = LeadEquivalentReviewState.Differs;
        else return null;

        return new LeadEquivalentReviewEntry(design.DesignID ?? 0, ShieldingVerificationBarrier.KeyFor(barrier), barrier.Name, state,
            stored, old, now, IsBelow(barrier.Thickness, now) || IsBelow(barrier.SpecifiedThickness, now));
    }

    /// <summary>The barrier's lead equivalent with the rule in force and with the legacy rule; null when either fails.</summary>
    private static (double Now, double Old)? Values(ShieldingDesign design, ShieldingBarrier barrier, FloorplanModel? plan)
    {
        var current = ShieldingReportService.CalculateBarrier(design, barrier, plan);
        BarrierResult legacy;
        using (ArcherCalculator.UseCustomLeadCredit(ArcherCalculator.LegacyCustomLeadCredit))
            legacy = ShieldingReportService.CalculateBarrier(design, barrier, plan);
        return current is { Ok: true, RequiredLeadEquivalent: { } now } && legacy is { Ok: true, RequiredLeadEquivalent: { } old }
            ? (now, old)
            : null;
    }

    private static bool Same(double a, double b) => Math.Abs(a - b) <= Tolerance;

    /// <summary>True when the text reads as a lead thickness (mm Pb) below <paramref name="leadEquivalent"/>.</summary>
    private static bool IsBelow(string? thickness, double leadEquivalent) =>
        ThicknessParser.TryParse(thickness, out var mm, out var isLead) && isLead && mm < leadEquivalent;
}
