using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using QuestPDF.Fluent;

namespace Olympus_2.Services;

/// <summary>A note printed under the barrier table: the barrier and its <see cref="LeadEquivalentReview.CorrectedNote"/>.</summary>
internal sealed record LeadEquivalentCorrection(ShieldingBarrier Barrier, string Note);

/// <summary>The shielding report's lead-equivalent correction notes (WP-01a).</summary>
public static partial class ShieldingReportService
{
    /// <summary>
    /// The notes for the design's affected barriers (stored value is the legacy result, the rule in force gives another):
    /// the report prints the recalculated value, and this says so with the value when approved. Pending and differing
    /// barriers get no note, so the report stays as it was until the correction exists. Then one note per barrier field whose
    /// thickness text the rule of D124 reads differently ("Thickness text re-read …", A15-02).
    /// </summary>
    internal static List<LeadEquivalentCorrection> CorrectionNotes(ShieldingDesign design, DateTime today) =>
        LeadEquivalentReview.Reviewed(design)
            .Where(r => r.Entry.State == LeadEquivalentReviewState.Affected)
            .Select(r => new LeadEquivalentCorrection(r.Barrier, LeadEquivalentReview.CorrectedNote(today, r.Entry.Stored)))
            .Concat(ThicknessTextReview.Reviewed(design)
                .Select(r => new LeadEquivalentCorrection(r.Barrier, ThicknessTextReview.Note(today, r.Entry))))
            .ToList();

    private static void CorrectionLines(ColumnDescriptor outer, IReadOnlyList<LeadEquivalentCorrection> corrections)
    {
        foreach (var correction in corrections)
            outer.Item().PaddingTop(3).Text($"{correction.Barrier.Name ?? "Barrier"}: {correction.Note}").FontSize(7.5f).FontColor(Muted);
    }
}
