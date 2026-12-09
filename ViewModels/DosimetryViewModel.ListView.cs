using System.Linq;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the scope (a site, or none for All sites) and the filter bar.</summary>
public partial class DosimetryViewModel : IListViewPage
{
    public string ListViewKey => "Dosimetry";

    public ListViewState CaptureListView() => Filters.CaptureInto(new ListViewState().With("Site", SelectedSite?.SiteID ?? 0));

    public void ApplyListView(ListViewState state)
    {
        // 0 is All sites; a site that is gone (or not visible) leaves the scope as it is.
        if (state.Number("Site") is { } siteId)
        {
            if (siteId == 0) SelectedSite = null;
            else if (Sites.FirstOrDefault(s => s.SiteID == siteId) is { } site) SelectedSite = site;
        }

        // Views saved before the filter bar: the stat tile becomes its chip, Levels/Timeline stay.
        switch (state.Text("Tile"))
        {
            case "above": state.With(ChipAbove, true); break;
            case "fetal": state.With(ChipFetal, true); break;
            case "year": state.With(ChipThisYear, true); break;
            case "ct": state.With(ChipExamType, DoseReport.Ct); break;
        }

        Filters.ApplyFrom(state);
    }
}
