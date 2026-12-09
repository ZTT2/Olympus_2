using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the site, the filter, the stat tile and the View switch (Levels · Timeline).</summary>
public partial class DosimetryViewModel : IListViewPage
{
    public string ListViewKey => "Dosimetry";

    public ListViewState CaptureListView() => new ListViewState()
        .With("Site", SelectedSite?.SiteID)
        .With("Filter", FilterText ?? string.Empty)
        .With("Tile", ActiveTile)
        .With("View", IsTimeline ? "Timeline" : "Levels");

    public void ApplyListView(ListViewState state)
    {
        if (state.Text("View") is "Levels" or "Timeline") IsTimeline = state.Text("View") == "Timeline";
        // A site that is gone (or not visible) leaves the site as it is. Choosing a site clears the tile, so the site goes first.
        if (state.Number("Site") is { } siteId && Sites.FirstOrDefault(s => s.SiteID == siteId) is { } site && !ReferenceEquals(site, SelectedSite))
            SelectedSite = site;
        if (!state.ContainsKey("Filter") && !state.ContainsKey("Tile")) return;
        var tile = state.Text("Tile");
        SetTile(Tiles.Any(t => t.Id == tile) ? tile : null);
        FilterText = state.Text("Filter") ?? string.Empty;
        ApplyFilter();
    }
}
