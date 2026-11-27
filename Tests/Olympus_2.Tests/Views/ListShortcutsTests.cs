using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>List shortcuts (Controls/ListShortcuts.cs) and the status badge cell (Controls/StatusBadgeCell.cs).</summary>
public class ListShortcutsTests
{
    private sealed record Row(string Name);

    /// <summary>A panel with a filter box, a grid and a list holding a text box and a button, as the pages have.</summary>
    private sealed class Fixture : IDisposable
    {
        public readonly List<string> Ran = [];
        public readonly Border Panel;
        public readonly TextBox Filter = new();
        public readonly TreeDataGrid Grid;
        public readonly ListBox List;
        public readonly Button ToolbarButton = new() { Content = "Add report" };
        public readonly ComboBox Combo = new() { ItemsSource = new[] { "A", "B" } };
        public readonly CheckBox Check = new() { Content = "Show all" };
        public bool CanDelete = true;
        private readonly Window _window;

        public Fixture()
        {
            var rows = new ObservableCollection<Row> { new("First"), new("Second") };
            Grid = new TreeDataGrid
            {
                Source = new FlatTreeDataGridSource<Row>(rows).WithTextColumn("Name", r => r.Name, o => { o.IsReadOnly = true; })
            };
            List = new ListBox
            {
                ItemsSource = rows,
                ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<Row>((_, _) =>
                    new StackPanel { Children = { new TextBox(), new Button { Content = "Record" }, new TextBlock { Text = "label" } } })
            };
            Panel = new Border { Child = new StackPanel { Children = { Filter, ToolbarButton, Combo, Check, Grid, List } } };
            ListShortcuts.SetAddCommand(Panel, new RelayCommand(() => Ran.Add("add")));
            ListShortcuts.SetEditCommand(Panel, new RelayCommand(() => Ran.Add("edit")));
            ListShortcuts.SetDeleteCommand(Panel, new RelayCommand(() => Ran.Add("delete"), () => CanDelete));
            ListShortcuts.SetReloadCommand(Panel, new RelayCommand(() => Ran.Add("reload")));
            ListShortcuts.SetOpenCommand(Panel, new RelayCommand(() => Ran.Add("open")));
            ListShortcuts.SetFilterBox(Panel, Filter);

            _window = new Window { Width = 600, Height = 500, Content = Panel };
            _window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T First<T>(Control within) where T : class => within.GetVisualDescendants().OfType<T>().First();

        public void Press(Control target, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
            target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });

        public void Dispose() => _window.Close();
    }

    [AvaloniaFact]
    public void Keys_pressed_on_a_row_run_the_matching_command()
    {
        using var f = new Fixture();
        var row = f.First<TreeDataGridRow>(f.Grid);

        f.Press(row, Key.N, KeyModifiers.Control);
        f.Press(row, Key.F2);
        f.Press(row, Key.Delete);
        f.Press(row, Key.F5);
        f.Press(row, Key.Enter);
        f.Press(row, Key.A);
        f.Press(row, Key.Delete, KeyModifiers.Shift);

        Assert.Equal(["add", "edit", "delete", "reload", "open"], f.Ran);
    }

    [AvaloniaFact]
    public void A_command_that_cannot_run_is_left_alone()
    {
        using var f = new Fixture { CanDelete = false };
        f.Press(f.First<TreeDataGridRow>(f.Grid), Key.Delete);
        Assert.Empty(f.Ran);
    }

    [AvaloniaFact]
    public void Editing_keys_in_a_text_box_stay_with_the_text_box()
    {
        using var f = new Fixture();
        var box = f.First<TextBox>(f.List);

        f.Press(box, Key.Delete);
        f.Press(box, Key.Enter);
        f.Press(box, Key.F2);
        Assert.Empty(f.Ran);

        // Reload and Add are not editing keys.
        f.Press(box, Key.F5);
        f.Press(box, Key.N, KeyModifiers.Control);
        Assert.Equal(["reload", "add"], f.Ran);
    }

    public static TheoryData<string, Key> EditingKeys => new()
    {
        { "button", Key.Enter }, { "button", Key.Delete }, { "button", Key.F2 },
        { "combo", Key.Enter }, { "combo", Key.Delete }, { "combo", Key.F2 },
        { "check", Key.Enter }, { "check", Key.Delete }, { "check", Key.F2 },
        { "text", Key.Enter }, { "text", Key.Delete }, { "text", Key.F2 }
    };

    [AvaloniaTheory]
    [MemberData(nameof(EditingKeys))]
    public void Editing_keys_on_a_focused_button_combo_check_or_text_box_stay_with_that_control(string control, Key key)
    {
        using var f = new Fixture();
        Control target = control switch
        {
            "button" => f.ToolbarButton,
            "combo" => f.Combo,
            "check" => f.Check,
            _ => f.Filter
        };

        f.Press(target, key);
        Assert.Empty(f.Ran);

        // A control inside the button (its content) counts as the button.
        if (control == "button")
        {
            f.Press(f.First<ContentPresenter>(f.ToolbarButton), key);
            Assert.Empty(f.Ran);
        }
    }

    [AvaloniaFact]
    public void Keys_that_are_not_editing_keys_still_work_on_a_focused_button_combo_or_check_box()
    {
        using var f = new Fixture();
        foreach (var control in new Control[] { f.ToolbarButton, f.Combo, f.Check })
        {
            f.Press(control, Key.F5);
            f.Press(control, Key.N, KeyModifiers.Control);
        }

        Assert.Equal(["reload", "add", "reload", "add", "reload", "add"], f.Ran);
    }

    [AvaloniaFact]
    public void Editing_keys_still_run_when_the_list_or_a_non_interactive_element_has_focus()
    {
        using var f = new Fixture();
        var item = f.First<ListBoxItem>(f.List);
        var label = item.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "label");

        foreach (var target in new Control[] { f.List, item, label, f.Panel })
        {
            f.Press(target, Key.Enter);
            f.Press(target, Key.Delete);
            f.Press(target, Key.F2);
        }

        Assert.Equal(["open", "delete", "edit", "open", "delete", "edit", "open", "delete", "edit", "open", "delete", "edit"], f.Ran);
    }

    [AvaloniaFact]
    public void Ctrl_F_moves_the_focus_to_the_filter_box()
    {
        using var f = new Fixture();
        f.Press(f.First<TreeDataGridRow>(f.Grid), Key.F, KeyModifiers.Control);
        Assert.True(f.Filter.IsFocused);
        Assert.Empty(f.Ran);
    }

    [AvaloniaFact]
    public void A_double_click_opens_only_when_it_is_on_a_row()
    {
        using var f = new Fixture();
        var item = f.First<ListBoxItem>(f.List);

        Assert.True(ListShortcuts.HandleDoubleTap(f.Panel, f.First<TreeDataGridCell>(f.Grid)));
        Assert.True(ListShortcuts.HandleDoubleTap(f.Panel, item.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "label")));
        // Not on a row: a column header, the filter box, the panel itself.
        Assert.False(ListShortcuts.HandleDoubleTap(f.Panel, f.First<TreeDataGridColumnHeader>(f.Grid)));
        Assert.False(ListShortcuts.HandleDoubleTap(f.Panel, f.Filter));
        Assert.False(ListShortcuts.HandleDoubleTap(f.Panel, f.Panel));
        // On a row, but on a control that takes the click itself.
        Assert.False(ListShortcuts.HandleDoubleTap(f.Panel, f.First<Button>(item)));
        Assert.False(ListShortcuts.HandleDoubleTap(f.Panel, f.First<TextBox>(item)));

        Assert.Equal(["open", "open"], f.Ran);
    }

    [AvaloniaFact]
    public void An_inner_list_wins_only_for_the_shortcuts_it_sets_itself()
    {
        using var f = new Fixture();
        ListShortcuts.SetDeleteCommand(f.List, new RelayCommand(() => f.Ran.Add("inner delete")));
        ListShortcuts.SetOpenCommand(f.List, new RelayCommand(() => f.Ran.Add("inner open")));
        var item = f.First<ListBoxItem>(f.List);

        f.Press(item, Key.Delete);
        f.Press(item, Key.F5); // the inner list has no reload command: the panel's runs
        f.Press(f.First<TreeDataGridRow>(f.Grid), Key.Delete);
        var label = item.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "label");
        Assert.False(ListShortcuts.HandleDoubleTap(f.Panel, label)); // left to the inner list
        Assert.True(ListShortcuts.HandleDoubleTap(f.List, label));

        Assert.Equal(["inner delete", "reload", "delete", "inner open"], f.Ran);
    }

    [AvaloniaFact]
    public void Status_badge_cell_carries_the_state_class_and_its_icon()
    {
        var fail = Assert.IsType<Border>(StatusBadgeCell.Create("Calibration expired", StatusBadgeCell.Fail, "tip"));
        Assert.Contains("StatusBadge", fail.Classes);
        Assert.Contains("Fail", fail.Classes);
        var content = Assert.IsType<StackPanel>(fail.Child);
        Assert.Equal(Lucide.Avalonia.LucideIconKind.CircleX, Assert.IsType<Lucide.Avalonia.LucideIcon>(content.Children[0]).Kind);
        Assert.Equal("Calibration expired", Assert.IsType<TextBlock>(content.Children[1]).Text);
        Assert.Equal("tip", ToolTip.GetTip(fail));

        // Neutral and Accent are text only; an unknown class is Neutral; no text gives an empty cell.
        var neutral = Assert.IsType<Border>(StatusBadgeCell.Create("Draft", "Something"));
        Assert.Contains("Neutral", neutral.Classes);
        Assert.IsType<TextBlock>(neutral.Child);
        Assert.IsType<TextBlock>(StatusBadgeCell.Create(" ", StatusBadgeCell.Pass));
    }
}
