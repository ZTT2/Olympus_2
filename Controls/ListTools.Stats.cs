using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Olympus_2.Models.Lists;

namespace Olympus_2.Controls;

// The statistics bar of a grid (QOL Q4): the numbers of the selected rows in the column last clicked.
public sealed partial class ListTools
{
    /// <summary>The <see cref="ListStatsBar"/> that shows the statistics of the selected rows of this grid.</summary>
    public static readonly AttachedProperty<ListStatsBar?> StatsBarProperty =
        AvaloniaProperty.RegisterAttached<ListTools, TreeDataGrid, ListStatsBar?>("StatsBar");

    public static ListStatsBar? GetStatsBar(TreeDataGrid grid) => grid.GetValue(StatsBarProperty);
    public static void SetStatsBar(TreeDataGrid grid, ListStatsBar? value) => grid.SetValue(StatsBarProperty, value);

    static partial void RegisterStats() =>
        StatsBarProperty.Changed.AddClassHandler<TreeDataGrid>((grid, _) => StateOf(grid)?.RefreshStats());

    private static void NoteStatsColumn(TreeDataGrid grid, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (StateOf(grid) is not { } state) return;
        if ((e.Source as Visual)?.FindAncestorOfType<TreeDataGridCell>(true) is { } cell) state.StatsColumn = cell.ColumnIndex;
        Avalonia.Threading.Dispatcher.UIThread.Post(state.RefreshStats);
    }
}

internal sealed partial class ListToolsState
{
    private ListStatsBar? Bar => ListTools.GetStatsBar(_grid);

    /// <summary>The column the statistics are about: the one of the last cell clicked; the first number column until then.</summary>
    public int StatsColumn { get; set; } = -1;

    /// <summary>Works out the figures of the selected rows' numbers in <see cref="StatsColumn"/> and gives them to the bar.</summary>
    public void RefreshStats()
    {
        if (Bar is not { } bar) return;
        if (_adapter is null) { bar.Show((Olympus_2.Models.Lists.ListStatistics?)null); return; }
        var headers = _adapter.Headers;
        var column = StatsColumn;
        if (column < 0 || column >= headers.Count)
        {
            // No cell clicked yet: the first column whose selected cells hold two or more numbers.
            column = -1;
            for (var c = 0; c < headers.Count && column < 0; c++)
                if (ListStatistics.Of(_adapter.SelectedCells(c)) is not null) column = c;
            if (column < 0) { bar.Show((ListStatistics?)null); return; }
        }

        bar.Show(_adapter.SelectedCells(column), headers[column]);
    }
}
