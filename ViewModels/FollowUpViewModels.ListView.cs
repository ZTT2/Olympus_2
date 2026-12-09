using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Remembered filters and saved views (<see cref="ListViewMemory"/>): the inbox folder, the typed filter, the insights filter,
/// the View switch (Inbox · Timeline) and the timeline's Show Resolved.
/// </summary>
public partial class FollowUpsViewModel : IListViewPage
{
    public string ListViewKey => "FollowUps";

    public ListViewState CaptureListView() => new ListViewState()
        .With("Folder", Folder.Key)
        .With("Filter", FilterText)
        .With("Insight", _insightKey)
        .With("View", IsInbox ? "Inbox" : "Timeline")
        .With("ShowResolved", ShowResolved);

    public void ApplyListView(ListViewState state)
    {
        if (state.Text("View") is "Inbox" or "Timeline") IsInbox = state.Text("View") == "Inbox";
        if (state.Flag("ShowResolved") is { } showResolved) ShowResolved = showResolved;
        // A site folder that has no open follow-ups any more is not listed: the folder stays as it is.
        if (state.Text("Folder") is { } key && Folders.FirstOrDefault(f => !f.IsHeader && f.Key == key) is { } folder && !ReferenceEquals(folder, Folder))
            SelectFolder(folder);
        if (state.ContainsKey("Filter") || state.ContainsKey("Insight"))
        {
            // The insights count open follow-ups only: the Resolved folder takes none (as ToggleInsightFilter).
            _insightKey = Folder.Key == FollowUpFolder.Resolved ? null : state.Text("Insight");
            FilterText = state.Text("Filter") ?? string.Empty;
            ApplyFilter();
        }
    }
}
