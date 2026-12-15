using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>Block selection and the statistics bar over the cells of an items list (QOL Q4), as in the Performance tables.</summary>
public class ListBlockSelectTests
{
    private static (Window Window, ItemsControl List, ListStatsBar Bar) Build()
    {
        var list = new ItemsControl
        {
            ItemsSource = new[] { new[] { "A", "10", "x" }, new[] { "B", "20", "30" }, new[] { "C", "30", "40" } },
            ItemTemplate = new FuncDataTemplate<string[]>((row, _) =>
            {
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("80,80,80"), Height = 30 };
                for (var c = 0; c < 3; c++)
                {
                    var text = new TextBlock { Text = row![c] };
                    Grid.SetColumn(text, c);
                    grid.Children.Add(text);
                }

                return grid;
            })
        };
        var bar = new ListStatsBar();
        ListBlockSelect.SetStatsBar(list, bar);
        var window = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { list, bar } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, list, bar);
    }

    private static void Drag(Window window, ItemsControl list, (int Row, int Column) from, (int Row, int Column) to)
    {
        Point At((int Row, int Column) cell) => list.TranslatePoint(new Point(cell.Column * 80 + 20, cell.Row * 30 + 15), window)!.Value;
        window.MouseDown(At(from), MouseButton.Left);
        window.MouseMove(At(to), RawInputModifiers.LeftMouseButton);
        window.MouseUp(At(to), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_drag_over_number_cells_shows_the_figures_and_escape_clears_them()
    {
        var (window, list, bar) = Build();
        try
        {
            Drag(window, list, (0, 1), (2, 2));
            Assert.True(bar.IsVisible);
            Assert.Equal(new Olympus_2.Models.Lists.CellBlock(0, 1, 2, 2), ListBlockSelect.BlockOf(list));
            Assert.Contains(bar.Figures, s => s.Label == "n" && s.Text == "5");
            Assert.Equal(6, list.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Classes.Contains("BlockSelected")));
            list.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = list });
            Assert.False(bar.IsVisible);
            Assert.DoesNotContain(list.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("BlockSelected"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_block_of_one_number_or_none_hides_the_bar()
    {
        var (window, list, bar) = Build();
        try
        {
            Drag(window, list, (0, 0), (2, 0));
            Assert.False(bar.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Copy_names_the_columns_from_the_header_row_above_and_a_click_takes_the_focus()
    {
        var (window, list, bar) = Build();
        try
        {
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("80,80,80") };
            foreach (var (name, column) in new[] { ("Test", 0), ("Average", 1), ("Units", 2) })
            {
                var text = new TextBlock { Text = name };
                Grid.SetColumn(text, column);
                header.Children.Add(text);
            }

            ((StackPanel)window.Content!).Children.Insert(0, header);
            Dispatcher.UIThread.RunJobs();
            Drag(window, list, (0, 1), (2, 2));
            Assert.Equal("Average", ListBlockSelect.HeaderNamesOf(list)![1]);
            Assert.Equal("Units", ListBlockSelect.HeaderNamesOf(list)![2]);
            Assert.True(list.IsFocused);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(bar.IsVisible);
        }
        finally { window.Close(); }
    }
}