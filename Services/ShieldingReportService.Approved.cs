using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// The shielding report of an approved design prints the values stored at approval (A14-29, WP-72): an Approved or Archived
/// design that Olympus calculates prints each barrier's stored required thickness and lead equivalent, with the additional
/// shielding worked out from them, and a note when today's calculation gives another result. The working shown is today's.
/// Drafts and designs in review recalculate as before; an outside design is not calculated, so it prints as before.
/// </summary>
public static partial class ShieldingReportService
{
    /// <summary>Printed with an approved barrier that has no stored result (saved when it could not be calculated).</summary>
    internal const string NoStoredResultNote = "No result was stored with this barrier at approval: the values printed are today's calculation.";

    /// <summary>True when the report prints the stored values: a locked (Approved or Archived) design that is not an outside design.</summary>
    internal static bool PrintsStoredValues(ShieldingDesign d) => !d.IsOutside && ShieldingManager.IsLockedStatus(d.Status);

    /// <summary>The barriers as the report prints them (for tests and the report).</summary>
    internal static List<BarrierLine> ReportLines(ShieldingDesign d, FloorplanModel? plan)
    {
        var today = d.Barriers.Select(b => Calculate(d, b, plan)).ToList();
        if (!PrintsStoredValues(d)) return today;

        // D124: a lead equivalent the A14-21 correction changes keeps printing the corrected value with its note.
        var corrected = LeadEquivalentReview.Reviewed(d).Where(r => r.Entry.State == LeadEquivalentReviewState.Affected)
            .Select(r => r.Barrier).ToHashSet(ReferenceEqualityComparer.Instance);
        return today.Select(line => AsStored(line, corrected.Contains(line.Barrier))).ToList();
    }

    private static BarrierLine AsStored(BarrierLine today, bool leadCorrected)
    {
        var b = today.Barrier;
        if (b.RequiredThickness is null && b.RequiredLeadEquivalent is null)
            return today.Result.Ok ? today with { ApprovalNote = NoStoredResultNote } : today;

        var lead = leadCorrected ? today.Result.RequiredLeadEquivalent : b.RequiredLeadEquivalent;
        var printed = today.Result with { RequiredThickness = b.RequiredThickness, RequiredLeadEquivalent = lead, Problem = null };
        var additional = ThicknessParser.AdditionalNeeded(b.Thickness, printed.RequiredThickness, printed.RequiredLeadEquivalent, b.Material);
        var compared = leadCorrected ? today.Result with { RequiredLeadEquivalent = lead } : today.Result;
        return new BarrierLine(b, printed, additional)
        {
            ApprovalNote = SamePrinted(compared, printed) ? null : ConstantsChangedNote(today.Result, b.Material)
        };
    }

    /// <summary>True when the two results print the same required thickness and lead equivalent (to 0.01 mm, as the report does).</summary>
    private static bool SamePrinted(BarrierResult today, BarrierResult printed) =>
        today.Ok &&
        Num(today.RequiredThickness, "0.##") == Num(printed.RequiredThickness, "0.##") &&
        Num(today.RequiredLeadEquivalent, "0.##") == Num(printed.RequiredLeadEquivalent, "0.##");

    /// <summary>The note on an approved barrier whose stored values today's calculation no longer gives.</summary>
    internal static string ConstantsChangedNote(BarrierResult today, string? material)
    {
        string gives;
        if (!today.Ok) gives = $"no result ({today.Problem})";
        else
        {
            gives = today.RequiredThickness is > 0 ? Num(today.RequiredThickness, "0.##", " mm") : "no shielding required";
            if (material != "Lead" && today.RequiredLeadEquivalent is { } pb)
                gives += $" ({pb.ToString("0.##", C)} mm Pb)";
        }

        return $"The calculation has changed since approval: today's calculation gives {gives}. The values printed are those stored at approval.";
    }
}
