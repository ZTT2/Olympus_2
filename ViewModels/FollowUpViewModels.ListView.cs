using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Remembered filters and saved views (<see cref="ListViewMemory"/>): the filter bar (search, chips, List · Timeline, Sort),
/// the site scope and the timeline's Show Resolved.
/// </summary>
public partial class FollowUpsViewModel : IListViewPage
{
    public string ListViewKey => "FollowUps";

    public ListViewState CaptureListView() => Filters.CaptureInto(new ListViewState())
        .With("Site", SelectedSite?.SiteId?.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .With("ShowResolved", ShowResolved);

    public void ApplyListView(ListViewState state)
    {
        if (state.Flag("ShowResolved") is { } showResolved) ShowResolved = showResolved;
        // A site that has no follow-ups any more is not offered: the scope stays as it is.
        if (state.ContainsKey("Site"))
        {
            var id = int.TryParse(state.Text("Site"), out var siteId) ? siteId : (int?)null;
            if (SiteOptions.FirstOrDefault(s => s.SiteId == id) is { } site)
            {
                _applying = true;
                try
                {
                    SelectedSite = site;
                }
                finally
                {
                    _applying = false;
                }
            }
        }

        Filters.ApplyFrom(state);
        OnFiltersChanged();
    }
}
