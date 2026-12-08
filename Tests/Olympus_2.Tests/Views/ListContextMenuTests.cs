using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>List context menus (Controls/ListContextMenu.cs): a right click selects the row under the pointer first.</summary>
public class ListContextMenuTests
{
    private sealed record Row(string Name);

    private sealed class Fixture : IDisposable
    {
        public readonly TreeDataGrid Grid;
        public readonly ListBox List;
        private readonly Window _window;

        public Fixture(bool selectsRow = true, bool showList = false)
        {
            var rows = new ObservableCollection<Row> { new("First"), new("Second"), new("Third") };
            Grid = new TreeDataGrid
            {
                Source = new FlatTreeDataGridSource<Row>(rows).WithTextColumn("Name", r => r.Name, o => { o.IsReadOnly = true; })
            };
            List = new ListBox { ItemsSource = rows };
            ListContextMenu.SetSelectsRow(Grid, selectsRow);
            ListContextMenu.SetSelectsRow(List, selectsRow);
            // One list per window: the grid's scroll content would take the pointer over a list below it.
            _window = new Window { Width = 400, Height = 400, Content = showList ? List : Grid };
            _window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(Control target, MouseButton button)
        {
            var at = target.TranslatePoint(new Point(10, target.Bounds.Height / 2), _window)!.Value;
            _window.MouseDown(at, button);
            _window.MouseUp(at, button);
            Dispatcher.UIThread.RunJobs();
        }

        public TreeDataGridRow GridRow(int index) =>
            Grid.GetVisualDescendants().OfType<TreeDataGridRow>().Single(r => r.RowIndex == index);

        public ListBoxItem ListItem(int index) => (ListBoxItem)List.ContainerFromIndex(index)!;

        public Row? SelectedGridRow => ((FlatTreeDataGridSource<Row>)Grid.Source!).RowSelection!.SelectedItem;

        public void Dispose() => _window.Close();
    }

    [AvaloniaFact]
    public void A_right_click_selects_the_grid_row_under_the_pointer()
    {
        using var f = new Fixture();
        f.Click(f.GridRow(0), MouseButton.Left);
        Assert.Equal("First", f.SelectedGridRow?.Name);

        f.Click(f.GridRow(2), MouseButton.Right);
        Assert.Equal("Third", f.SelectedGridRow?.Name);
    }

    [AvaloniaFact]
    public void A_right_press_selects_the_list_item_under_the_pointer()
    {
        using var f = new Fixture(showList: true);
        f.List.SelectedIndex = 0;

        // The press is raised on the item itself: it tunnels through the list, where the behaviour sees it.
        var item = f.ListItem(2);
        var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        var right = new PointerPointProperties(RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed);
        item.RaiseEvent(new PointerPressedEventArgs(item, pointer, (Visual)TopLevel.GetTopLevel(item)!, new Point(5, 5), 0, right,
            KeyModifiers.None));

        Assert.Equal(2, f.List.SelectedIndex);
    }

    [AvaloniaFact]
    public void A_right_click_on_a_header_or_empty_area_keeps_the_selection()
    {
        using var f = new Fixture();
        f.Click(f.GridRow(1), MouseButton.Left);

        Assert.False(ListContextMenu.SelectRowAt(f.Grid, f.Grid.GetVisualDescendants().OfType<TreeDataGridColumnHeader>().First()));
        Assert.False(ListContextMenu.SelectRowAt(f.Grid, f.Grid));
        Assert.Equal("Second", f.SelectedGridRow?.Name);
    }
}
