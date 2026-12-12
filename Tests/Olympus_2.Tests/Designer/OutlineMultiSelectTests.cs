using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>SUI.09: several tests selected in the outline move, duplicate and remove as one edit.</summary>
public sealed class OutlineMultiSelectTests
{
    private static (OutlineViewModel Vm, SuiteDefinition Definition, int[] Calls) New()
    {
        var d = new SuiteDefinition();
        foreach (var (id, section) in new[] { ("a1", "A"), ("a2", "A"), ("b1", "B"), ("b2", "B"), ("c1", "C") })
            d.Tests.Add(new SuiteTest { Id = id, Name = "Test " + id, Section = section });
        var calls = new[] { 0 };
        return (new OutlineViewModel(d, () => calls[0]++), d, calls);
    }

    private static string Order(SuiteDefinition d) => string.Join(",", d.Tests.Select(t => t.Id + ":" + t.Section));

    [Fact]
    public void Selecting_two_tests_shows_the_bar_in_suite_order()
    {
        var (vm, d, _) = New();
        vm.SetSelectedTests(new[] { d.Find("b2")!, d.Find("a1")! });

        Assert.True(vm.HasManySelected);
        Assert.Equal("2 tests selected", vm.SelectionText);
        Assert.Equal(new[] { "a1", "b2" }, vm.SelectedTests.Select(t => t.Id));
        Assert.Equal(new[] { "A", "B", "C" }, vm.GroupNames);
    }

    [Fact]
    public void Move_to_group_moves_every_selected_test_in_one_edit()
    {
        var (vm, d, calls) = New();
        vm.SetSelectedTests(new[] { d.Find("a1")!, d.Find("b2")! });
        vm.BulkGroup = "C";
        vm.MoveSelectionToGroupCommand.Execute(null);

        Assert.Equal("a2:A,b1:B,c1:C,a1:C,b2:C", Order(d));
        Assert.Equal(1, calls[0]);
        Assert.False(vm.HasManySelected);
    }

    [Fact]
    public void Move_to_a_new_group_name_makes_the_group()
    {
        var (vm, d, _) = New();
        vm.SetSelectedTests(new[] { d.Find("a2")!, d.Find("c1")! });
        Assert.True(vm.MoveTestsToGroup(vm.SelectedTests.ToList(), "New"));
        Assert.Equal("a1:A,b1:B,b2:B,a2:New,c1:New", Order(d));
    }

    [Fact]
    public void Duplicate_and_remove_act_on_the_whole_selection()
    {
        var (vm, d, calls) = New();
        vm.SetSelectedTests(new[] { d.Find("a1")!, d.Find("a2")! });
        var copies = vm.DuplicateTests(vm.SelectedTests.ToList());
        Assert.Equal(2, copies.Count);
        Assert.Equal(7, d.Tests.Count);
        Assert.All(copies, c => Assert.EndsWith("(copy)", c.Name));

        vm.SetSelectedTests(copies);
        Assert.True(vm.RemoveTests(vm.SelectedTests.ToList()));
        Assert.Equal("a1:A,a2:A,b1:B,b2:B,c1:C", Order(d));
        Assert.Equal(2, calls[0]);
    }
}
