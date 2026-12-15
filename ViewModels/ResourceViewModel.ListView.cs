using System;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Remembered filters and saved views (<see cref="ListViewMemory"/>): the View switch (Library · Simple), the shown tab, and the
/// Library's scope, search and Site filter. Manufacturer and Product Line stay per tab for the session, as before.
/// </summary>
public partial class ResourceViewModel : IListViewPage
{
    public string ListViewKey => "Resources";

    public ListViewState CaptureListView()
    {
        var site = Library.SelectedSite;
        return new ListViewState()
            .With("View", IsLibraryView ? "Library" : "Simple")
            .With("Tab", SelectedTab?.Name)
            .With("Scope", Library.Scope.ToString())
            .With("Search", Library.SearchText)
            .With("Site", site is { AnySite: true } ? "mine" : site?.SiteId is { } id ? id.ToString(System.Globalization.CultureInfo.InvariantCulture) : "all")
            .With(SiteGroupFilter.Key, Library.GroupChoice.Key);
    }

    public void ApplyListView(ListViewState state)
    {
        if (state.Text("View") is "Library" or "Simple") IsLibraryView = state.Text("View") == "Library";
        if (state.Text("Tab") is { } tabName && Tabs.FirstOrDefault(t => t.Name == tabName) is { } tab) SelectedTab = tab;
        if (Enum.TryParse<LibraryScope>(state.Text("Scope"), out var scope) && Enum.IsDefined(scope)) Library.Scope = scope;
        if (state.Text("Search") is { } search) Library.SearchText = search;
        if (state.Text(SiteGroupFilter.Key) is { } group) Library.GroupChoice.Key = group;
        var site = state.Text("Site") switch
        {
            "all" => ResourceLibraryViewModel.AllSites,
            "mine" => Library.SiteOptions.FirstOrDefault(o => o.AnySite),
            _ => state.Number("Site") is { } id ? Library.SiteOptions.FirstOrDefault(o => o.SiteId == id) : null
        };
        if (site is not null && !Equals(site, Library.SelectedSite)) Library.SelectedSite = site;
    }
}
