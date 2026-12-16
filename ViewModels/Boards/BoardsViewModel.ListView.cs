using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// Remembered filters and saved views (<see cref="ListViewMemory"/>): the assignee, the site group and the filter. The tab is remembered
/// already, per sign-in (CODEBASE.md §14.3).
/// </summary>
public partial class BoardsViewModel : IListViewPage
{
    public string ListViewKey => "Boards";

    public ListViewState CaptureListView() => new ListViewState()
        .With("Filter", FilterText)
        .With("Assignee", SelectedAssignee?.UserId)
        .With(SiteGroupFilter.Key, Filters.CaptureInto(new ListViewState()).Text(SiteGroupFilter.Key));

    public void ApplyListView(ListViewState state)
    {
        if (state.Text("Filter") is { } filter) FilterText = filter;
        if (state.Text(SiteGroupFilter.Key) is { } group) Filters.ApplyFrom(new ListViewState().With(SiteGroupFilter.Key, group));
        // An account that no longer exists leaves the assignee as it is; no assignee is Everyone.
        var assignee = state.Number("Assignee");
        if (Assignees.FirstOrDefault(a => a.UserId == assignee) is { } choice) SelectedAssignee = choice;
    }
}
