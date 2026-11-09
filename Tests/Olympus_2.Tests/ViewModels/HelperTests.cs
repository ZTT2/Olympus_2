using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

public class HelperTests
{
    private sealed class Row { public string Name { get; set; } = ""; }

    [Fact]
    public void WithReadOnlyText_adds_a_resizable_read_only_sortable_column()
    {
        var source = new FlatTreeDataGridSource<Row>(new ObservableCollection<Row>())
            .WithReadOnlyText("Name", r => r.Name);

        Assert.Single((System.Collections.IEnumerable)source.Columns);
        var column = source.Columns[0];
        Assert.Equal("Name", column.Header);
        Assert.True(column.CanUserResize);
        // Sortable = the column offers a comparison (null when CanUserSortColumn is false).
        Assert.NotNull(column.GetComparison(System.ComponentModel.ListSortDirection.Ascending));    }

    [Fact]
    public void ReplaceAll_raises_one_Reset()
    {
        var list = new BulkObservableCollection<int> { 1, 2 };
        var events = new List<NotifyCollectionChangedEventArgs>();
        list.CollectionChanged += (_, e) => events.Add(e);

        list.ReplaceAll(new[] { 7, 8, 9 });

        var e = Assert.Single(events);
        Assert.Equal(NotifyCollectionChangedAction.Reset, e.Action);
        Assert.Equal(new[] { 7, 8, 9 }, list);
    }
}
