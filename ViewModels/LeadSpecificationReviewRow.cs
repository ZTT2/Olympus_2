using System.Globalization;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// A Complete or Signed verification's barrier with a lead specification on a non-lead material (D125): the stored result
/// beside the result the rule gives. Read-only; the verification is amended through the normal path.
/// </summary>
public sealed record LeadSpecificationReviewRow(LeadSpecificationReviewEntry Entry, string DesignName)
{
    /// <summary>The label of a stored Pass the rule no longer gives.</summary>
    public const string WrongPassText = "Stored Pass no longer holds: review";

    public bool WrongPass => Entry.WrongPass;

    /// <summary>"Verification 7/11/2026 (#3, Signed) · Design · North".</summary>
    public string Title =>
        $"Verification {Entry.Date.ToString("d", CultureInfo.CurrentCulture)} (#{Entry.VerificationId.ToString(CultureInfo.CurrentCulture)}, {Entry.Status}) · " +
        $"{DesignName} · {(string.IsNullOrWhiteSpace(Entry.BarrierName) ? Entry.BarrierKey : Entry.BarrierName)}";

    /// <summary>"2 mm Pb on Concrete".</summary>
    public string SpecificationText => $"{Entry.Specification} on {Entry.Material}";

    public string StoredText => Entry.StoredResult ?? "—";
    public string NewText => Entry.NewResult ?? "—";
    public string? NewReason => Entry.NewReason;
}
