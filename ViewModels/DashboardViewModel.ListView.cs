using System;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the attention tile filtering the worklist and the Schedule's board.</summary>
public partial class DashboardViewModel : IListViewPage
{
    public string ListViewKey => "Dashboard";

    public ListViewState CaptureListView() => new ListViewState()
        .With("Worklist", ActiveFilter?.ToString() ?? string.Empty)
        .With("Board", SelectedBoardFilter?.BoardId);

    public void ApplyListView(ListViewState state)
    {
        // Empty is "every group"; a kind this version does not have is ignored.
        if (state.Text("Worklist") is { } worklist)
        {
            if (worklist.Length == 0) ActiveFilter = null;
            else if (Enum.TryParse<AttentionKind>(worklist, out var kind) && Enum.IsDefined(kind) && AllTiles.Any(t => t.Kind == kind)) ActiveFilter = kind;
        }
        var board = state.Number("Board");
        if (BoardFilters.FirstOrDefault(b => b.BoardId == board) is { } choice && !Equals(choice, SelectedBoardFilter)) SelectedBoardFilter = choice;
    }
}
