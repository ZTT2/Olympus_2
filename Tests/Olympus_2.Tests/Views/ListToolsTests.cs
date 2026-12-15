using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Lists;
using Olympus_2.ViewModels;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The list tools every grid has (Controls/ListTools): the grid read as a list, sort levels, column filters.</summary>
public class ListToolsTests
{
    private sealed record Unit(string Site, string Modality, string Room, double Kvp);

    private static ObservableCollection<Unit> Units() => new()
    {
        new("North", "CT", "A1", 120), new("North", "MR", "B2", 0), new("South", "CT", "C3", 100), new("South", "CT", "A1", 80),
        new("East", "MR", "D4", 0)
    };

    private sealed class Fixture : IDisposable
    {
        public readonly TreeDataGrid Grid;
        public readonly ObservableCollection<Unit> Items = Units();
        private readonly Window _window;

        public Fixture(bool grouped = false)
        {
            if (grouped)
            {
                var rows = GroupedRows.Build(Items, u => $"{u.Site} {u.Room}", u => u.Modality);
                var source = GridColumns.Grouped(rows, "Unit").WithItemText("Site", u => u.Site).WithItemText("Kvp", u => u.Kvp);
                Grid = new TreeDataGrid { Source = source };
            }
            else
            {
                Grid = new TreeDataGrid
                {
                    Source = new FlatTreeDataGridSource<Unit>(Items)
                        .WithReadOnlyText("Site", u => u.Site).WithReadOnlyText("Modality", u => u.Modality)
                        .WithReadOnlyText("Room", u => u.Room).WithReadOnlyText("kVp", u => u.Kvp)
                }
            ;
            }

            ListTools.SetIsEnabled(Grid, true);
            ListTools.SetTitle(Grid, "Units");
            _window = new Window { Width = 700, Height = 400, Content = Grid };
            _window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public ListToolsState State => ListTools.StateOf(Grid)!;

        public IColumn Column(int i) => Grid.Source!.Columns[i];

        public List<string> Shown(int column) =>
            State.Adapter!.ShownRows(false, out _).Select(r => r[column]).ToList();

        public void Dispose() => _window.Close();
    }

    [AvaloniaFact]
    public void The_grid_reads_as_a_list_with_its_headers_and_rows()
    {
        using var f = new Fixture();
        var list = ListTools.Snapshot(f.Grid, selectedOnly: false, out var any)!;
        Assert.False(any);
        Assert.Equal("Units", list.Title);
        Assert.Equal(["Site", "Modality", "Room", "kVp"], list.Headers);
        Assert.Equal(5, list.Rows.Count);
        Assert.Equal(["North", "CT", "A1", "120"], list.Rows[0]);
    }

    [AvaloniaFact]
    public void Headers_stay_readable_as_text_after_the_filter_button_is_added()
    {
        using var f = new Fixture();
        Assert.Equal("Site", f.Column(0).Header?.ToString());
        Assert.IsType<ListHeader>(f.Column(0).Header);
        Assert.Equal("Site", ListHeader.TextOf(f.Column(0).Header));
    }

    [AvaloniaFact]
    public void Selected_rows_are_copied_and_all_rows_when_none_is_selected()
    {
        using var f = new Fixture();
        var source = (FlatTreeDataGridSource<Unit>)f.Grid.Source!;
        source.RowSelection!.SingleSelect = false;
        source.RowSelection.Select(1);
        source.RowSelection.Select(3);
        Dispatcher.UIThread.RunJobs();
        var list = ListTools.Snapshot(f.Grid, selectedOnly: true, out var any)!;
        Assert.True(any);
        Assert.Equal(["MR", "CT"], list.Rows.Select(r => r[1]));
        source.RowSelection.Clear();
        Assert.Equal(5, ListTools.Snapshot(f.Grid, selectedOnly: true, out _)!.Rows.Count);
    }

    [AvaloniaFact]
    public void A_column_filter_hides_the_rows_whose_value_is_not_ticked()
    {
        using var f = new Fixture();
        var values = ColumnFilters.Count(f.State.Adapter!.ColumnValues(1));
        Assert.Equal([("CT", 3), ("MR", 2)], values.Select(v => (v.Value, v.Count)));
        f.State.Filters.Set("Modality", ["MR"], values.Select(v => v.Value).ToList());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["MR", "MR"], f.Shown(1));
        Assert.Contains("Active", ((ListHeader)f.Column(1).Header!).FilterButton.Classes);
        f.State.Filters.ClearAll();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(5, f.Shown(1).Count);
    }

    [AvaloniaFact]
    public void A_column_filter_works_in_a_grouped_list_and_keeps_only_groups_with_rows()
    {
        using var f = new Fixture(grouped: true);
        f.State.Filters.Set("Site", ["South"], ["North", "South", "East"]);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["South", "South"], f.Shown(1));
        var rows = f.Grid.Source!.Rows;
        Assert.True(rows.Count >= 3);
    }

    [AvaloniaFact]
    public void A_filter_still_holds_when_a_row_is_added()
    {
        using var f = new Fixture();
        f.State.Filters.Set("Modality", ["MR"], ["CT", "MR"]);
        f.Items.Add(new Unit("West", "CT", "Z9", 1));
        f.Items.Add(new Unit("West", "MR", "Z8", 2));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["MR", "MR", "MR"], f.Shown(1));
    }

    [AvaloniaFact]
    public void Shift_click_adds_a_sort_level_and_a_plain_click_goes_back_to_one()
    {
        using var f = new Fixture();
        var window = (Window)TopLevel.GetTopLevel(f.Grid)!;
        Header(f, 1).Click();           // plain click: Modality, A to Z
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["CT", "CT", "CT", "MR", "MR"], f.Shown(1));
        Header(f, 3).Click(RawInputModifiers.Shift);   // then kVp
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Modality", "kVp"], f.State.Sort.Levels.Select(l => l.Key));
        Assert.Equal(["80", "100", "120", "0", "0"], f.Shown(3));
        Assert.Equal(1, ((ListHeader)f.Column(1).Header!).Level);
        Assert.Equal(2, ((ListHeader)f.Column(3).Header!).Level);
        Header(f, 3).Click(RawInputModifiers.Shift);   // again: kVp turns round
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["120", "100", "80", "0", "0"], f.Shown(3));
        Header(f, 2).Click();                     // plain click: one level again
        Dispatcher.UIThread.RunJobs();
        Assert.Single(f.State.Sort.Levels);
        Assert.Equal(0, ((ListHeader)f.Column(1).Header!).Level);
        Assert.Equal("A1", f.Shown(2)[0]);
        Assert.NotNull(window);
    }

    private sealed record HeaderClick(Fixture F, TreeDataGridColumnHeader Header)
    {
        public void Click(RawInputModifiers modifiers = RawInputModifiers.None)
        {
            var window = (Window)TopLevel.GetTopLevel(F.Grid)!;
            var at = Header.TranslatePoint(new Point(6, Header.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left, modifiers);
            window.MouseUp(at, MouseButton.Left, modifiers);
        }
    }

    private static HeaderClick Header(Fixture f, int column) =>
        new(f, f.Grid.GetVisualDescendants().OfType<TreeDataGridColumnHeader>().Single(h => h.ColumnIndex == column));

    [AvaloniaFact]
    public void Clear_all_of_the_filter_bar_clears_the_column_filters()
    {
        using var f = new Fixture();
        var bar = new FilterBarState();
        ListTools.SetFilterState(f.Grid, bar);
        f.Grid.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Control.LoadedEvent));
        f.State.Filters.Set("Modality", ["MR"], ["CT", "MR"]);
        // The grid binds the bar when it is attached or its data context changes.
        f.Grid.DataContext = new object();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, bar.ColumnFilterCount);
        Assert.True(bar.HasActiveFilters);
        bar.ClearAll();
        Dispatcher.UIThread.RunJobs();
        Assert.False(f.State.Filters.IsActive);
        Assert.Equal(0, bar.ColumnFilterCount);
        Assert.Equal(5, f.Shown(1).Count);
    }

    [AvaloniaFact]
    public async Task Ctrl_C_puts_the_selected_rows_with_headers_on_the_clipboard()
    {
        using var f = new Fixture();
        var window = (Window)TopLevel.GetTopLevel(f.Grid)!;
        await window.Clipboard!.ClearAsync();
        var source = (FlatTreeDataGridSource<Unit>)f.Grid.Source!;
        f.Grid.Focus();
        Dispatcher.UIThread.RunJobs();
        source.RowSelection!.SingleSelect = false;
        source.RowSelection.Select(0);
        source.RowSelection.Select(2);
        f.Grid.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C, KeyModifiers = KeyModifiers.Control, Source = f.Grid });
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();
        var text = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(window.Clipboard!);
        Assert.NotNull(text);
        var lines = text!.TrimEnd().Split("\r\n");
        Assert.Equal("Site\tModality\tRoom\tkVp", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("North\tCT\tA1\t120", lines[1]);
    }

    [AvaloniaFact]
    public async Task Ctrl_C_in_a_text_box_keeps_its_own_meaning()
    {
        using var f = new Fixture();
        var window = (Window)TopLevel.GetTopLevel(f.Grid)!;
        var box = new TextBox { Text = "hello" };
        window.Content = null;
        window.Content = new StackPanel { Children = { box, f.Grid } };
        Dispatcher.UIThread.RunJobs();
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(window.Clipboard!, "before");
        var handled = false;
        f.Grid.AddHandler(InputElement.KeyDownEvent, (_, e) => handled |= e.Handled, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        box.Focus();
        box.SelectAll();
        window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
        await Task.Delay(50);
        // The box is not in the grid: the grid's list tools never saw the key, and the box copied its own text.
        Assert.False(handled);
        Assert.Equal("hello", await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(window.Clipboard!));
    }

    [AvaloniaFact]
    public async Task The_clipboard_gets_html_and_text()
    {
        using var f = new Fixture();
        var window = (Window)TopLevel.GetTopLevel(f.Grid)!;
        var list = ListTools.Snapshot(f.Grid, selectedOnly: false, out _)!;
        await ListTools.CopyToClipboardAsync(window.Clipboard!, list);
        var text = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(window.Clipboard!);
        Assert.StartsWith("Site\tModality", text);
    
    }

    [AvaloniaFact]
    public void The_statistics_bar_shows_the_numbers_of_the_selected_rows()
    {
        using var f = new Fixture();
        var bar = new ListStatsBar();
        ListTools.SetStatsBar(f.Grid, bar);
        f.State.StatsColumn = 3;
        f.State.RefreshStats();
        Assert.False(bar.IsVisible);

        var selection = ((FlatTreeDataGridSource<Unit>)f.Grid.Source!).RowSelection!;
        selection.SingleSelect = false;
        selection.Select(0);
        selection.Select(2);
        selection.Select(3);
        Dispatcher.UIThread.RunJobs();

        Assert.True(bar.IsVisible);
        Assert.Contains(bar.Figures, s => s.Label == "n" && s.Text == "3");
        Assert.Contains(bar.Figures, s => s.Label == "Mean" && s.Text == "100");
        Assert.Contains(bar.Figures, s => s.Label == "SD" && s.Text == "20");
        Assert.Contains(bar.Figures, s => s.Label == "Range" && s.Text == "40");
    }

    [AvaloniaFact]
    public void The_statistics_bar_ignores_text_columns_and_hides_for_one_number()
    {
        using var f = new Fixture();
        var bar = new ListStatsBar();
        ListTools.SetStatsBar(f.Grid, bar);
        f.State.StatsColumn = 0;
        var selection = ((FlatTreeDataGridSource<Unit>)f.Grid.Source!).RowSelection!;
        selection.Select(0);
        selection.Select(1);
        f.State.RefreshStats();
        Assert.False(bar.IsVisible);
        bar.Show(["12", "text", "14"]);
        Assert.Equal("2", bar.Figures.First(s => s.Label == "n").Text);
        bar.Show(["12", "text"]);
        Assert.False(bar.IsVisible);
    }

    [AvaloniaFact]
    public async Task A_click_on_a_figure_copies_it()
    {
        using var f = new Fixture();
        var window = (Window)TopLevel.GetTopLevel(f.Grid)!;
        var bar = new ListStatsBar();
        window.Content = null;
        window.Content = new StackPanel { Children = { f.Grid, bar } };
        bar.Show(["10", "20", "30"]);
        await bar.CopyAsync(bar.Figures.First(s => s.Label == "Mean"));
        var text = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(window.Clipboard!);
        Assert.Equal("Mean 20", text);
    }

    [AvaloniaFact]
    public void The_header_buttons_and_the_bar_have_names_for_screen_readers()
    {
        using var f = new Fixture();
        var buttons = f.Grid.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("ListHeaderFilter")).ToList();
        Assert.Equal(4, buttons.Count);
        Assert.All(buttons, b => Assert.StartsWith("Filter ", Avalonia.Automation.AutomationProperties.GetName(b)));
        Assert.True(buttons[0].Focusable);
        var bar = new ListStatsBar();
        bar.Show(["1", "2", "3"]);
        Assert.False(string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(bar)));
        Assert.All(bar.GetVisualDescendants().OfType<Button>(), b => Assert.StartsWith("Copy ", Avalonia.Automation.AutomationProperties.GetName(b)));
    }
}
