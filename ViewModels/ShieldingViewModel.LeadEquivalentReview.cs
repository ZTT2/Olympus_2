using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The Shielding page's lead-equivalent review: the banner count, the review dialog and the corrected values in the details pane.</summary>
public partial class ShieldingViewModel
{
    /// <summary>
    /// How many barriers the lead-equivalent review list holds (0 hides the banner): design barriers plus the barriers of
    /// Complete and Signed verifications with a lead specification on a non-lead barrier (D125), plus the designs and
    /// verifications listed under "Radionuclide data file now read" (A14-22), plus the fields listed under "Thickness text
    /// re-read" (A15-02); scanned on page load and reload.
    /// </summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowLeadEquivalentReview), nameof(LeadEquivalentReviewText), nameof(LeadEquivalentReviewBanner))]
    private int _leadEquivalentReviewCount;

    /// <summary>The review banner shows for administrators and physicists while the list has barriers; never for a client.</summary>
    public bool ShowLeadEquivalentReview => LeadEquivalentReviewCount > 0 && CanReviewLeadEquivalents;

    /// <summary>The banner's text ("2 barriers need a lead-equivalent review").</summary>
    public string LeadEquivalentReviewText => LeadEquivalentReviewCount == 1
        ? "1 barrier needs a lead-equivalent review"
        : $"{LeadEquivalentReviewCount.ToString(CultureInfo.CurrentCulture)} barriers need a lead-equivalent review";

    /// <summary>
    /// The page banner's text (SHD-09); null hides the banner. Show them filters the designs list to the designs on the review list;
    /// the full review (with Recalculate) is in the page header's ⋯ menu.
    /// </summary>
    public string? LeadEquivalentReviewBanner => ShowLeadEquivalentReview
        ? $"{LeadEquivalentReviewText}. A correction changes saved lead equivalents; a barrier may be under-shielded."
        : null;

    private static bool CanReviewLeadEquivalents => GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user);

    /// <summary>Each barrier of <paramref name="design"/> as the details pane shows it: a copy, never the loaded barrier.</summary>
    internal static IReadOnlyList<LeadEquivalentDisplay> BarriersForDisplay(ShieldingDesign design) =>
        design.Barriers.Select(b => LeadEquivalentReview.ForDisplay(design, b)).ToList();

    /// <summary>Counts the review list's barriers for the banner.</summary>
    private void RefreshLeadEquivalentReview()
    {
        if (!CanReviewLeadEquivalents)
        {
            LeadEquivalentReviewCount = 0;
            Loading.Forget("the lead-equivalent review");
            return;
        }

        _ = Loading.Run("the lead-equivalent review",
            () => LeadEquivalentReview.ScanAllDesigns().Count + LeadSpecificationReview.ScanVerifications().Count
                  + RadionuclideDataReview.Scan().Count + ThicknessTextReview.Scan().Count,
            count => LeadEquivalentReviewCount = count);
    }

    /// <summary>Opens the lead-equivalent review list.</summary>
    [RelayCommand]
    private void OpenLeadEquivalentReview()
    {
        if (!CanReviewLeadEquivalents) return;
        Dialog.CreateDialog(new ShieldingLeadEquivalentReviewViewModel(Dialog, AfterLeadEquivalentsRecalculated))
            .Dismissible()
            .Show();
    }

    /// <summary>After Recalculate: the banner count, the designs and the selected design's details follow the stored values.</summary>
    private void AfterLeadEquivalentsRecalculated()
    {
        RefreshLeadEquivalentReview();
        _selectDesignAfterLoad = SelectedDesign?.DesignID;
        RefreshDesigns();
    }
}
