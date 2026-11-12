using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>Moving a whole outline group and renaming a group with Enter on its header (ADD-009).</summary>
public class OutlineGroupTests
{
    private static SuiteDefinition Definition()
    {
        var d = new SuiteDefinition();
        d.Tests.Add(new SuiteTest { Id = "t1", Name = "Alpha", Section = "First" });
        d.Tests.Add(new SuiteTest { Id = "t2", Name = "Bravo", Section = "First" });
        d.Tests.Add(new SuiteTest { Id = "t3", Name = "Charlie", Section = "Second" });
        d.Tests.Add(new SuiteTest { Id = "t4", Name = "Delta", Section = "Third" });
        return d;
    }

    private static string Order(SuiteDefinition d) => string.Join(",", d.Tests.Select(t => t.Id));

    [Fact]
    public void MoveGroup_moves_every_test_of_the_group_and_keeps_their_order()
    {
        var definition = Definition();
        var changes = 0;
        var vm = new OutlineViewModel(definition, () => changes++);

        Assert.True(vm.MoveGroup("First", 2));
        Assert.Equal("t3,t4,t1,t2", Order(definition));
        Assert.Equal(new[] { "Second", "Third", "First" }, vm.Sections.Select(s => s.Name));
        Assert.Equal(1, changes);

        Assert.True(vm.MoveGroup("Third", 0));
        Assert.Equal("t4,t3,t1,t2", Order(definition));
        Assert.Equal(2, changes);
    }

    [Fact]
    public void MoveGroup_does_nothing_for_an_unknown_group_or_the_same_place()
    {
        var definition = Definition();
        var changes = 0;
        var vm = new OutlineViewModel(definition, () => changes++);

        Assert.False(vm.MoveGroup("Nope", 0));
        Assert.False(vm.MoveGroup("Second", 1));
        Assert.False(vm.MoveGroup("Third", 99));   // clamped to the end, where it already is
        Assert.Equal("t1,t2,t3,t4", Order(definition));
        Assert.Equal(0, changes);
    }

    [Fact]
    public void The_group_drop_position_follows_the_pointer_over_whole_groups()
    {
        // A: header 0-20, A0 20-60, A1 60-100 (span 0-100). B: header 100-120, B0 120-160 (span 100-160).
        var rows = new[]
        {
            new OutlineRowSlot("A", true, 0, 0, 20),
            new OutlineRowSlot("A", false, 0, 20, 40),
            new OutlineRowSlot("A", false, 1, 60, 40),
            new OutlineRowSlot("B", true, 0, 100, 20),
            new OutlineRowSlot("B", false, 0, 120, 40)
        };

        Assert.Equal(new OutlineGroupDropTarget(0, 0), OutlinePane.GroupDropTargetFor(rows, 10));     // upper half of A
        Assert.Equal(new OutlineGroupDropTarget(1, 100), OutlinePane.GroupDropTargetFor(rows, 70));   // lower half of A
        Assert.Equal(new OutlineGroupDropTarget(1, 100), OutlinePane.GroupDropTargetFor(rows, 110));  // upper half of B
        Assert.Equal(new OutlineGroupDropTarget(2, 160), OutlinePane.GroupDropTargetFor(rows, 150));  // lower half of B
        Assert.Equal(new OutlineGroupDropTarget(2, 160), OutlinePane.GroupDropTargetFor(rows, 500));  // below every row
        Assert.Null(OutlinePane.GroupDropTargetFor([], 10));

        Assert.Equal(1, OutlinePane.GroupMoveIndex(0, new OutlineGroupDropTarget(2, 0)));   // dragged down: one place earlier
        Assert.Equal(0, OutlinePane.GroupMoveIndex(1, new OutlineGroupDropTarget(0, 0)));
    }

    [AvaloniaFact]
    public void Enter_on_a_group_header_starts_its_rename()
    {
        var vm = new OutlineViewModel(Definition(), () => { });
        var pane = new OutlinePane { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = pane };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var list = pane.GetVisualDescendants().OfType<ListBox>().Single();
        var header = (Control)list.ContainerFromIndex(3)!;   // First, Alpha, Bravo, then the header of Second
        Assert.Equal("Second", (header.DataContext as OutlineRow)?.Group?.Name);

        header.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = header });
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.Sections[1].IsRenaming);
        Assert.False(vm.Sections[0].IsRenaming);
        window.Close();
    }

    [AvaloniaFact]
    public void Enter_after_clicking_a_group_header_renames_that_group_not_the_selected_tests_group()
    {
        var definition = Definition();
        var vm = new OutlineViewModel(definition, () => { });
        var pane = new OutlinePane { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = pane };
        window.Show();
        vm.SelectedTest = definition.Find("t1");   // a test of First is selected
        Dispatcher.UIThread.RunJobs();
        var list = pane.GetVisualDescendants().OfType<ListBox>().Single();
        var header = (Control)list.ContainerFromIndex(3)!;   // the header of Second
        var at = header.TranslatePoint(new Avalonia.Point(header.Bounds.Width / 3, header.Bounds.Height / 2), window)!.Value;

        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(definition.Find("t1"), vm.SelectedTest);   // the header click does not change the selection
        pane.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = list });
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.Sections[1].IsRenaming);
        Assert.False(vm.Sections[0].IsRenaming);
        window.Close();
    }
}
