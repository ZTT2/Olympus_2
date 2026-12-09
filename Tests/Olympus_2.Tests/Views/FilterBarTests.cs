using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The filter bar control (Controls/FilterBar.cs, FND-04): standard order, Clear all, Ctrl+F, keys in the box, choice menu, bulk bar.</summary>
public class FilterBarTests
{
    private sealed class Fixture : IDisposable
    {
        public readonly FilterBarState State = new();
        public readonly FilterBar Bar;
        public readonly ListBox List = new() { ItemsSource = new[] { "CT 1", "MR 1" } };
        public readonly Window Window;

        public Fixture()
        {
            State.AddChoice("Modality", "Modality", ["CT", "MR"]);
            State.AddToggle("Overdue", "Overdue", FilterChip.Bad).Count = 2;
            State.SetViewModes("List", "Timeline");
            State.SetSortOptions("Due date", "Name");
            State.ResultText = "2 of 2 units";
            Bar = new FilterBar { State = State, Watermark = "Filter units", BulkActions = new Button { Content = "Retire" } };
            var panel = new DockPanel { Children = { Bar, List } };
            DockPanel.SetDock(Bar, Dock.Top);
            ListShortcuts.SetFilterBox(panel, Bar);
            Window = new Window { Width = 1200, Height = 600, Content = panel };
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Part<T>(string name) where T : Control => Bar.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public void Press(Control target, Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = target });
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            Window.Close();
            State.Dispose();
        }
    }

    [AvaloniaFact]
    public void The_bar_lays_out_search_chips_count_view_switch_and_sort_from_left_to_right()
    {
        using var f = new Fixture();
        double Left(Control c) => c.TranslatePoint(new Point(0, 0), f.Bar)!.Value.X;

        var search = f.Part<TextBox>("PART_SearchBox");
        var chips = f.Part<ItemsControl>("PART_Chips");
        var count = f.Part<TextBlock>("PART_ResultText");
        var views = f.Part<Border>("PART_ViewSwitch");
        var sort = f.Part<ComboBox>("PART_Sort");
        Assert.True(Left(search) < Left(chips));
        Assert.True(Left(chips) < Left(count));
        Assert.True(Left(count) < Left(views));
        Assert.True(Left(views) < Left(sort));
        Assert.Equal("Filter units", search.PlaceholderText);

        // On/off chip first (with its count), then the choice chip.
        var chipTexts = chips.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Equal(["Overdue", "2", "Modality"], chipTexts);
        Assert.False(f.Part<Button>("PART_ClearAll").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void A_chip_click_shows_clear_all_and_clear_all_turns_it_off()
    {
        using var f = new Fixture();
        var chip = f.Part<ItemsControl>("PART_Chips").GetVisualDescendants().OfType<ToggleButton>()
            .Single(t => t.Classes.Contains("FilterChip") && t.IsEffectivelyVisible);
        Assert.Contains("Bad", chip.Classes);

        chip.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.State.IsOn("Overdue"));
        Assert.True(f.Part<Button>("PART_ClearAll").IsEffectivelyVisible);

        f.Part<Button>("PART_ClearAll").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(f.State.IsOn("Overdue"));
        Assert.False(chip.IsChecked == true);
    }

    [AvaloniaFact]
    public void Ctrl_f_in_the_list_goes_to_the_search_box_and_esc_there_empties_it()
    {
        using var f = new Fixture();
        var search = f.Part<TextBox>("PART_SearchBox");
        f.Press(f.List, Key.F, KeyModifiers.Control);
        Assert.True(search.IsFocused);

        search.Text = "mr";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("mr", f.State.Search);   // no timer in tests: at once

        f.Press(search, Key.Escape);
        Assert.Equal(string.Empty, f.State.Search);
        Assert.Equal(string.Empty, search.Text);
    }

    [AvaloniaFact]
    public void A_choice_chip_menu_offers_any_then_each_value_and_a_pick_filters()
    {
        using var f = new Fixture();
        var modality = f.State.Chip("Modality")!;
        var menu = FilterBar.MenuFor(modality);
        var items = menu.ItemsSource!.Cast<MenuItem>().ToList();
        Assert.Equal(["Any", "CT", "MR"], items.Select(i => (string)i.Header!));
        Assert.True(items[0].IsChecked);

        items[2].Command!.Execute(items[2].CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("MR", f.State.ValueOf("Modality"));
        Assert.Contains(f.Part<ItemsControl>("PART_Chips").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Modality: MR");
    }

    [AvaloniaFact]
    public void Selecting_several_rows_swaps_the_filters_for_the_bulk_bar()
    {
        using var f = new Fixture();
        Assert.False(f.Part<Border>("PART_BulkBar").IsVisible);

        f.State.SelectedCount = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.False(f.Part<Grid>("PART_FilterRow").IsVisible);
        Assert.True(f.Part<Border>("PART_BulkBar").IsVisible);
        Assert.Equal("2 selected", f.Part<TextBlock>("PART_SelectionText").Text);
        Assert.Contains(f.Part<ContentPresenter>("PART_BulkActions").GetVisualDescendants().OfType<Button>(), b => (string?)b.Content == "Retire");

        f.Part<Button>("PART_ClearSelection").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.Part<Grid>("PART_FilterRow").IsVisible);
    }
}
