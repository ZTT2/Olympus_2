using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The rows of a grouped list: grouping, order, counts, finding and selecting an item.</summary>
public class GroupedRowsTests
{
    private sealed record Thing(string Name, string? Kind, string? Place);

    private static readonly Thing[] Things =
    {
        new("b1", "Beta", "North"), new("a1", "alpha", "South"), new("a2", "Alpha", "North"),
        new("n1", null, "North"), new("g1", "Gamma", null), new("n2", "  ", "South"),
    };

    [Fact]
    public void Items_are_grouped_with_counts_and_keep_their_order_inside_a_group()
    {
        var rows = GroupedRows.Build(Things, t => t.Name, t => t.Kind);

        Assert.Equal(new[] { "alpha (2)", "Beta (1)", "Gamma (1)", "Unspecified (2)" }, rows.Select(r => r.Label));   // by name, no value last
        Assert.All(rows, r => Assert.True(r.IsHeader));
        Assert.Equal(new[] { "a1", "a2" }, rows[0].Children.Select(c => c.Label));     // case-insensitive group, input order
        Assert.Equal("alpha", rows[0].Header);
        Assert.Equal(2, rows[0].Count);
        var item = rows[0].Children[0];
        Assert.False(item.IsHeader);
        Assert.Same(Things[1], item.Item);
        Assert.Equal(1, item.Count);
        Assert.Equal(string.Empty, item.Header);
        Assert.Equal(Things.Length, rows.Sum(r => r.Count));
        Assert.Equal(new[] { "a1", "a2", "b1", "g1", "n1", "n2" }, GroupedRows.Items(rows).Select(t => t.Name));
        Assert.Empty(GroupedRows.Build(Array.Empty<Thing>(), t => t.Name, t => t.Kind));
    }

    [Fact]
    public void A_given_order_comes_first_and_a_second_key_makes_a_second_level()
    {
        var rows = GroupedRows.Build(Things, t => t.Name, t => t.Kind, t => t.Place,
            order: new[] { "Gamma", "Beta" }, subOrder: new[] { "South" });

        Assert.Equal(new[] { "Gamma (1)", "Beta (1)", "alpha (2)", "Unspecified (2)" }, rows.Select(r => r.Label));
        var alpha = rows[2];
        Assert.Equal(new[] { "South (1)", "North (1)" }, alpha.Children.Select(c => c.Label));
        Assert.All(alpha.Children, c => Assert.True(c.IsHeader));
        Assert.Equal("a1", alpha.Children[0].Children.Single().Label);
        Assert.Equal("Unspecified (1)", rows[0].Children.Single().Label);            // Gamma has no place
    }

    [Fact]
    public void A_column_value_is_empty_on_a_header_row()
    {
        var rows = GroupedRows.Build(Things, t => t.Name, t => t.Kind);
        Assert.Null(rows[0].Get(t => t.Place));
        Assert.Null(rows[0].Get<object>(t => t.Name.Length));
        Assert.Equal("South", rows[0].Children[0].Get(t => t.Place));
        Assert.Equal(2, rows[0].Children[0].Get<object>(t => t.Name.Length));
    }

    [AvaloniaFact]
    public void An_item_is_found_and_selected_inside_its_groups_and_a_header_selects_no_item()
    {
        var rows = GroupedRows.Build(Things, t => t.Name, t => t.Kind, t => t.Place);
        var source = GridColumns.Grouped(rows, "Thing").WithItemText<Thing, string>("Place", t => t.Place);
        source.ExpandAll();

        Assert.Equal(new IndexPath(new[] { 0, 0, 0 }), GroupedRows.PathOf(rows, t => t.Name == "a2"));   // alpha › North › a2
        Assert.Null(GroupedRows.PathOf(rows, t => t.Name == "zz"));

        Assert.True(GroupedRows.Select(source, rows, t => t.Name == "g1"));
        Assert.Equal("g1", source.RowSelection!.SelectedItem?.Item?.Name);

        source.RowSelection.SelectedIndex = new IndexPath(1);                           // the Beta header
        Assert.True(source.RowSelection.SelectedItem!.IsHeader);
        Assert.Null(source.RowSelection.SelectedItem.Item);

        Assert.False(GroupedRows.Select(source, rows, t => t.Name == "zz"));
        Assert.Null(source.RowSelection.SelectedItem);
    }

    [AvaloniaFact]
    public void The_first_cell_is_a_header_band_for_a_group_and_plain_text_for_an_item()
    {
        var header = Assert.IsType<Border>(GroupHeaderCell.Create("MRI (6)", isHeader: true));
        Assert.Contains(GroupHeaderCell.HeaderClass, header.Classes);
        Assert.Equal("MRI (6)", Assert.IsType<TextBlock>(header.Child).Text);
        Assert.Equal("Room 3", Assert.IsType<TextBlock>(GroupHeaderCell.Create("Room 3", isHeader: false)).Text);
    }
}
