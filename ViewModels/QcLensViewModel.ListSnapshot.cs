using System.Globalization;
using Olympus_2.Models.Lists;

namespace Olympus_2.ViewModels;

// Copy (Ctrl+C) and Print (Ctrl+P) of the QC page's lists (QOL Q3, Q54).
public sealed partial class QcLensViewModel
{
    /// <summary>The units list: the rows shown, as the columns say.</summary>
    public IListSnapshotSource UnitsList => _unitsList ??= new ListSource<QcLensRow>("QC units",
        ["Unit", "Site", "Modality", "Room", "Status", "Due", "Missed", "Out of limit", "Awaiting review", "Last recorded"],
        () => Rows, r => [r.UnitText, r.SiteName, r.Modality, r.Room, r.StatusWord, r.Due.ToString(CultureInfo.CurrentCulture),
            r.Missed.ToString(CultureInfo.CurrentCulture), r.OutOfLimit.ToString(CultureInfo.CurrentCulture),
            r.AwaitingReview.ToString(CultureInfo.CurrentCulture), r.LastRecordedText],
        () => Filters.Describe(), () => Filters.Sort);

    private ListSource<QcLensRow>? _unitsList;

    /// <summary>The records awaiting review.</summary>
    public IListSnapshotSource ReviewList => _reviewList ??= new ListSource<QcReviewRow>("QC records awaiting review",
        ["Unit", "Site", "Check", "Value", "Limits", "Result", "Entered by", "Date"],
        () => ReviewRows, r => [r.UnitText, r.SiteName, r.CheckName, r.ValueText, r.LimitText, r.ResultWord, r.EnteredBy, r.WhenText],
        () => Filters.Describe());

    private ListSource<QcReviewRow>? _reviewList;
}
