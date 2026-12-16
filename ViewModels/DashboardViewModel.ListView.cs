using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the scope chip (DSH-02) and the site group.</summary>
public partial class DashboardViewModel : IListViewPage
{
    public string ListViewKey => "Dashboard";

    public ListViewState CaptureListView() => new ListViewState().With("Scope", SelectedScope.Label).With(SiteGroupFilter.Key, GroupChoice.Key);

    public void ApplyListView(ListViewState state)
    {
        if (state.Text(SiteGroupFilter.Key) is { } group) GroupChoice.Key = group;
        // The scope chip, kept per account: applied now when the choice is known, else when the overview lands. Older saved
        // views also carry "Worklist" and "Board" (the removed worklist filter and Schedule board): ignored.
        if (state.Text("Scope") is { Length: > 0 } scope)
        {
            if (Scopes.FirstOrDefault(s => s.Label == scope) is { } known) SelectedScope = known;
            else _pendingScope = scope;
        }
    }
}
