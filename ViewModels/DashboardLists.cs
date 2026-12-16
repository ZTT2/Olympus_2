using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// A cross-site list that the Dashboard opens with a site group: the list takes the group of the number that was clicked and no other
/// filter, so the two agree. Without a site group in the practice the list keeps the filters it had.
/// </summary>
public static class DashboardLists
{
    public static void Show(PageViewModel page, ListViewState view)
    {
        switch (page)
        {
            case FollowUpsViewModel followUps:
                followUps.Filters.ClearAll();
                followUps.ApplyListView(view.With("Site", string.Empty));   // and no one site
                break;
            case DosimetryViewModel dosimetry:
                dosimetry.Filters.ClearAll();
                dosimetry.ApplyListView(view.With("Site", 0));
                break;
            case QualityControlViewModel { Lens: { } qc }:
                qc.Filters.ClearAll();
                qc.Filters.ApplyFrom(view);
                break;
            case ShieldingViewModel shielding:
                shielding.Lens.Filters.ClearAll();
                shielding.Lens.Filters.ApplyFrom(view);
                break;
        }
    }
}
