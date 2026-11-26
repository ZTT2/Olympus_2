using System.Globalization;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// A saved thickness text the rule of D126 reads differently (A15-02): a design barrier's field, or a Complete or Signed
/// verification barrier's specification, with what it was read as and what it reads as now. Read-only; a verification's
/// stored result is not re-evaluated.
/// </summary>
public sealed record ThicknessTextReviewRow(ThicknessTextReviewEntry Entry, string DesignName)
{
    private static CultureInfo C => CultureInfo.CurrentCulture;

    private string Barrier => string.IsNullOrWhiteSpace(Entry.BarrierName) ? Entry.BarrierKey : Entry.BarrierName!;

    /// <summary>"Verification 7/11/2026 (#3, Signed) · Design · North", or "Design (Approved) · North".</summary>
    public string Title => Entry is { VerificationId: { } id, Date: { } date }
        ? $"Verification {date.ToString("d", C)} (#{id.ToString(C)}, {Entry.Status}) · {DesignName} · {Barrier}"
        : $"{DesignName} ({(string.IsNullOrWhiteSpace(Entry.Status) ? "No status" : Entry.Status)}) · {Barrier}";

    /// <summary>"Specified: '8 CMU'".</summary>
    public string FieldText => $"{Entry.Field}: '{Entry.Text.Trim()}'";

    public string WasText => ThicknessTextReview.Describe(Entry.Was);
    public string NowText => ThicknessTextReview.Describe(Entry.Now);
}
