using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>The outline pane of the test designer (Views/Designer/OutlinePane): drawing, filter, Alt+Up / Alt+Down and the drop position.</summary>
public class OutlinePaneTests
{
    private static SuiteDefinition Definition()
    {
        var d = new SuiteDefinition();
        d.Tests.Add(new SuiteTest { Id = "t1", Name = "Alpha", Section = "First" });
        d.Tests.Add(new SuiteTest { Id = "t2", Name = "Bravo", Section = "First" });
        d.Tests.Add(new SuiteTest { Id = "t3", Name = "Charlie", Section = "Second" });
        d.Tests.Add(new SuiteTest { Id = "t4", Name = "Delta", Section = "Second" });
        return d;
    }

    private static string Order(SuiteDefinition d) => string.Join(",", d.Tests.Select(t => t.Id));

    private static (Window Window, OutlinePane Pane) Show(OutlineViewModel? vm)
    {
        var pane = new OutlinePane { DataContext = vm };
        var window = TestWindows.Show(pane, 1200, 800);
        return (window, pane);
    }

    private static bool HasText(OutlinePane pane, string text) =>
        pane.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);

    private static void Alt(OutlinePane pane, Key key)
    {
        pane.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = KeyModifiers.Alt });
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_long_outline_builds_only_the_rows_in_view()
    {
        var d = new SuiteDefinition();
        for (var i = 0; i < 300; i++) d.Tests.Add(new SuiteTest { Id = $"t{i}", Name = $"Test {i}", Section = $"Group {i / 30}" });
        var (window, pane) = Show(new OutlineViewModel(d, () => { }));

        var list = pane.FindControl<ListBox>("RowList")!;
        Assert.IsType<VirtualizingStackPanel>(list.ItemsPanelRoot);
        var built = list.GetRealizedContainers().Count();
        Assert.InRange(built, 1, 150);   // 310 rows, only a screenful built (TST-04)
        window.Close();
    }

    [AvaloniaFact]
    public void The_pane_draws_a_row_for_every_test_the_filter_box_and_the_no_row_buttons()
    {
        var vm = new OutlineViewModel(Definition(), () => { });
        var (window, pane) = Show(vm);

        Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
        foreach (var name in new[] { "Alpha", "Bravo", "Charlie", "Delta" }) Assert.True(HasText(pane, name), name);
        Assert.True(HasText(pane, "First") && HasText(pane, "Second"));
        Assert.True(HasText(pane, "t3"));
        // The commands are in the page ribbon and the filter box is on the Find Tests tab: the pane holds only the list.
        Assert.Empty(pane.GetVisualDescendants().OfType<TextBox>());
        Assert.False(vm.DuplicateCommand.CanExecute(null));
        Assert.False(vm.RemoveCommand.CanExecute(null));
        Assert.False(vm.RenameSelectedGroupCommand.CanExecute(null));
        // No Edit Test button on the rows (redesign C1): selecting a row opens the test in the editor beside the outline.
        Assert.DoesNotContain(pane.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Edit Test" && t.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void The_selection_follows_the_view_model_and_the_filter_hides_rows_that_do_not_match()
    {
        var vm = new OutlineViewModel(Definition(), () => { });
        var (window, pane) = Show(vm);
        vm.SelectedTest = vm.Sections[1].Tests[0];
        Dispatcher.UIThread.RunJobs();
        var list = pane.GetVisualDescendants().OfType<ListBox>().Single();
        Assert.Equal("t3", (list.SelectedItem as OutlineRow)?.Test?.Id);
        Assert.True(vm.RemoveCommand.CanExecute(null));
        Assert.True(vm.RenameSelectedGroupCommand.CanExecute(null));

        vm.Filter = "Bravo";
        Dispatcher.UIThread.RunJobs();

        Assert.True(HasText(pane, "Bravo"));
        Assert.False(HasText(pane, "Alpha"));
        Assert.False(HasText(pane, "Charlie"));
        Assert.False(HasText(pane, "Second"));
        window.Close();
    }

    [AvaloniaFact]
    public void Alt_Down_moves_the_selected_test_and_Alt_Up_moves_it_back()
    {
        var definition = Definition();
        var vm = new OutlineViewModel(definition, () => { });
        var (window, pane) = Show(vm);
        vm.SelectedTest = definition.Find("t1");
        Dispatcher.UIThread.RunJobs();

        Alt(pane, Key.Down);
        Assert.Equal("t2,t1,t3,t4", Order(definition));
        var list = pane.GetVisualDescendants().OfType<ListBox>().Single();
        Assert.Equal("t1", (list.SelectedItem as OutlineRow)?.Test?.Id);
        Assert.Same(definition.Find("t1"), vm.SelectedTest);

        Alt(pane, Key.Down);   // across the section boundary
        Assert.Equal("t2,t1,t3,t4", Order(definition));
        Assert.Equal("Second", definition.Find("t1")!.Section);

        Alt(pane, Key.Up);
        Assert.Equal("First", definition.Find("t1")!.Section);
        Assert.Equal("t2,t1,t3,t4", Order(definition));
        Alt(pane, Key.Up);
        Assert.Equal("t1,t2,t3,t4", Order(definition));
        window.Close();
    }

    [AvaloniaFact]
    public void A_rebuild_redraws_the_rows_once()
    {
        var vm = new OutlineViewModel(Definition(), () => { });
        var (window, pane) = Show(vm);
        var list = pane.GetVisualDescendants().OfType<ListBox>().Single();
        var assigned = 0;
        list.PropertyChanged += (_, e) =>
        {
            if (e.Property == ItemsControl.ItemsSourceProperty) assigned++;
        };

        vm.Rebuild();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, assigned);
        Assert.Equal(6, ((System.Collections.IEnumerable)list.ItemsSource!).Cast<object>().Count());   // 2 headers + 4 tests
        window.Close();
    }

    [AvaloniaFact]
    public void The_selected_row_keeps_the_keyboard_focus_after_Alt_Down_so_the_next_Alt_Down_still_arrives()
    {
        var definition = Definition();
        var vm = new OutlineViewModel(definition, () => { });
        var (window, pane) = Show(vm);
        vm.SelectedTest = definition.Find("t1");
        Dispatcher.UIThread.RunJobs();
        var list = pane.GetVisualDescendants().OfType<ListBox>().Single();
        var row = (Control)list.ContainerFromItem(list.SelectedItem!)!;
        row.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(list.IsKeyboardFocusWithin, "the selected row took the focus before the move");

        Alt(pane, Key.Down);
        Assert.Equal("t2,t1,t3,t4", Order(definition));
        Assert.True(list.IsKeyboardFocusWithin, "the focus came back to the list after the rebuild");
        Assert.Equal("t1", (list.SelectedItem as OutlineRow)?.Test?.Id);

        Alt(pane, Key.Down);
        Assert.Equal("Second", definition.Find("t1")!.Section);
        Assert.True(list.IsKeyboardFocusWithin, "and again after the second move");
        window.Close();
    }

    [Fact]
    public void The_drop_position_follows_the_pointer_over_the_rows()
    {
        // A header (0-20), A0 (20-60), A1 (60-100), B header (100-120), B0 (120-160).
        var rows = new[]
        {
            new OutlineRowSlot("A", true, 0, 0, 20),
            new OutlineRowSlot("A", false, 0, 20, 40),
            new OutlineRowSlot("A", false, 1, 60, 40),
            new OutlineRowSlot("B", true, 0, 100, 20),
            new OutlineRowSlot("B", false, 0, 120, 40)
        };

        Assert.Equal(new OutlineDropTarget("A", 0, 20), OutlinePane.DropTargetFor(rows, 10));    // over a header: start of the section
        Assert.Equal(new OutlineDropTarget("A", 0, 20), OutlinePane.DropTargetFor(rows, 25));    // upper half of A0
        Assert.Equal(new OutlineDropTarget("A", 1, 60), OutlinePane.DropTargetFor(rows, 45));    // lower half of A0
        Assert.Equal(new OutlineDropTarget("A", 1, 60), OutlinePane.DropTargetFor(rows, 65));    // upper half of A1
        Assert.Equal(new OutlineDropTarget("A", 2, 100), OutlinePane.DropTargetFor(rows, 90));   // lower half of A1
        Assert.Equal(new OutlineDropTarget("B", 0, 120), OutlinePane.DropTargetFor(rows, 110));  // over the header of B
        Assert.Equal(new OutlineDropTarget("B", 0, 120), OutlinePane.DropTargetFor(rows, 130));  // upper half of B0
        Assert.Equal(new OutlineDropTarget("B", 1, 160), OutlinePane.DropTargetFor(rows, 155));  // lower half of B0
        Assert.Equal(new OutlineDropTarget("B", 1, 160), OutlinePane.DropTargetFor(rows, 400));  // below every row: end of the last section
        Assert.Null(OutlinePane.DropTargetFor([], 10));
    }

    [Fact]
    public void A_test_dropped_further_down_its_own_section_lands_one_place_earlier()
    {
        Assert.Equal(1, OutlinePane.MoveIndex("A", 0, new OutlineDropTarget("A", 2, 0)));
        Assert.Equal(0, OutlinePane.MoveIndex("A", 1, new OutlineDropTarget("A", 0, 0)));
        Assert.Equal(2, OutlinePane.MoveIndex("A", 0, new OutlineDropTarget("B", 2, 0)));
    }

    [AvaloniaFact]
    public void A_pane_without_a_view_model_does_not_throw()
    {
        var (window, pane) = Show(null);
        Alt(pane, Key.Down);
        Assert.False(HasText(pane, "Alpha"));
        pane.DataContext = new OutlineViewModel(Definition(), () => { });
        Dispatcher.UIThread.RunJobs();
        Assert.True(HasText(pane, "Alpha"));
        pane.DataContext = null;
        Dispatcher.UIThread.RunJobs();
        Assert.False(HasText(pane, "Alpha"));
        window.Close();
    }
}
