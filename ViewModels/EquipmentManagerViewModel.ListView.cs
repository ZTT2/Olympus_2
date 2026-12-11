using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the unit register's filter bar, or (Client Report Viewer) the site filter and state, the unit filter and Show retired units.</summary>
public partial class EquipmentManagerViewModel : IListViewPage
{
    /// <summary>The Client Report Viewer keeps its own filters.</summary>
    public string ListViewKey => IsReadOnly ? "ClientReportViewer" : "EquipmentManager";

    public ListViewState CaptureListView() => Register is { } register
        ? register.CaptureOptions(register.Filters.CaptureInto(new ListViewState()))   // the unit register's filter bar (EQM-02) and view options (EQM.01)
        : new ListViewState()
        .With("SiteFilter", SiteFilterString)
        .With("SiteState", SelectedSiteState)
        .With("UnitFilter", UnitFilterString)
        .With("ShowRetired", ShowRetired);

    public void ApplyListView(ListViewState state)
    {
        if (Register is { } register)
        {
            state = EquipmentRegisterViewModel.Upgrade(state);
            register.ApplyOptions(state);
            register.Filters.ApplyFrom(state);
            return;
        }

        if (state.Text("SiteState") is { } siteState && SiteStates.Contains(siteState)) SelectedSiteState = siteState;
        else if (state.ContainsKey("SiteState") || state.ContainsKey("SiteFilter")) SelectedSiteState = null;
        if (state.Text("SiteFilter") is { } siteFilter) SiteFilterString = siteFilter;
        if (state.Text("UnitFilter") is { } unitFilter) UnitFilterString = unitFilter;
        if (state.Flag("ShowRetired") is { } showRetired) ShowRetired = showRetired;
    }
}
