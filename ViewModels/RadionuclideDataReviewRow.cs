using System.Globalization;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// An Approved NM design, or a Complete or Signed check-source verification, using a nuclide the radionuclide data file now
/// changes (A14-22). Read-only: nothing is recalculated or re-evaluated; a person reviews and amends through the normal path.
/// </summary>
public sealed record RadionuclideDataReviewRow(RadionuclideDataReviewEntry Entry, string DesignName)
{
    /// <summary>"Design · NM Room (Approved)" or "Verification 7/11/2026 (#3, Signed) · NM Room".</summary>
    public string Title => Entry.VerificationId is { } id
        ? $"Verification {Entry.Date?.ToString("d", CultureInfo.CurrentCulture)} (#{id.ToString(CultureInfo.CurrentCulture)}, {Entry.Status}) · {DesignName}"
        : $"Design · {DesignName} ({Entry.Status})";

    /// <summary>"Tc-99m (HalfLifeHours, Fits.Wood)".</summary>
    public string ChangesText => string.Join("; ", Entry.Changes.Select(c => c.Text));
}
