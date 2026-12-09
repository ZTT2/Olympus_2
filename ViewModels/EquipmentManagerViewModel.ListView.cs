using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the site filter and state, the unit filter and Show retired units.</summary>
public partial class EquipmentManagerViewModel : IListViewPage
{
    /// <summary>The Client Report Viewer keeps its own filters.</summary>
    public string ListViewKey => IsReadOnly ? "ClientReportViewer" : "EquipmentManager";

    public ListViewState CaptureListView() => new ListViewState()
        .With("SiteFilter", SiteFilterString)
        .With("SiteState", SelectedSiteState)
        .With("UnitFilter", UnitFilterString)
        .With("ShowRetired", ShowRetired);

    public void ApplyListView(ListViewState state)
    {
        if (state.Text("SiteState") is { } siteState && SiteStates.Contains(siteState)) SelectedSiteState = siteState;
        else if (state.ContainsKey("SiteState") || state.ContainsKey("SiteFilter")) SelectedSiteState = null;
        if (state.Text("SiteFilter") is { } siteFilter) SiteFilterString = siteFilter;
        if (state.Text("UnitFilter") is { } unitFilter) UnitFilterString = unitFilter;
        if (state.Flag("ShowRetired") is { } showRetired) ShowRetired = showRetired;
    }
}
