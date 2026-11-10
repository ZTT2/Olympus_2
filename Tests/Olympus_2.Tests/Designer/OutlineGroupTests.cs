using System.Linq;
using System.Text.Json;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>Group collapse, rename and add in the outline pane of the Test Suites page.</summary>
public sealed class OutlineGroupTests
{
    private static SuiteDefinition Definition()
    {
        var d = new SuiteDefinition();
        foreach (var (id, section) in new[] { ("a1", "A"), ("a2", "A"), ("b1", "B"), ("b2", "B"), ("c1", "C") })
            d.Tests.Add(new SuiteTest { Id = id, Name = "Test " + id.ToUpperInvariant(), Section = section });
        return d;
    }

    private static string Order(SuiteDefinition d) => string.Join(",", d.Tests.Select(t => t.Id));

    private static string Visible(OutlineViewModel vm) => string.Join(",", vm.VisibleTests.Select(t => t.Id));

    private static (OutlineViewModel Vm, SuiteDefinition Definition, int[] Calls) New()
    {
        var d = Definition();
        var calls = new[] { 0 };
        return (new OutlineViewModel(d, () => calls[0]++), d, calls);
    }

    [Fact]
    public void Collapsing_a_group_hides_its_tests_from_the_visible_list_but_keeps_them_in_the_definition()
    {
        var (vm, d, _) = New();
        vm.ToggleGroupCommand.Execute(vm.Sections[1]);

        Assert.False(vm.Sections[1].IsExpanded);
        Assert.Equal("a1,a2,c1", Visible(vm));
        Assert.Equal("a1,a2,b1,b2,c1", Order(d));
        Assert.Equal(2, vm.Sections[1].TestCount);
    }

    [Fact]
    public void The_collapse_state_survives_a_rebuild_and_is_not_written_to_the_definition()
    {
        var (vm, d, calls) = New();
        vm.Sections[0].IsExpanded = false;
        vm.Rebuild();

        Assert.False(vm.Sections[0].IsExpanded);
        Assert.True(vm.Sections[1].IsExpanded);
        Assert.Equal(0, calls[0]);
        Assert.Equal("a1,a2,b1,b2,c1", Order(d));
    }

    [Fact]
    public void An_active_filter_expands_the_groups_that_match()
    {
        var (vm, _, _) = New();
        vm.Sections[1].IsExpanded = false;
        vm.Filter = "b1";

        Assert.True(vm.Sections.Single().IsExpanded);
        vm.Filter = string.Empty;
        Assert.False(vm.Sections[1].IsExpanded);
    }

    [Fact]
    public void Renaming_a_group_changes_the_section_of_every_test_of_it()
    {
        var (vm, d, calls) = New();
        vm.BeginRenameCommand.Execute(vm.Sections[0]);
        Assert.True(vm.Sections[0].IsRenaming);
        Assert.Equal("A", vm.Sections[0].EditName);

        vm.Sections[0].EditName = "Alpha";
        vm.CommitRenameCommand.Execute(vm.Sections[0]);

        Assert.Equal(new[] { "Alpha", "Alpha", "B", "B", "C" }, d.Tests.Select(t => t.Section));
        Assert.Equal("Alpha", vm.Sections[0].Name);
        Assert.Equal(1, calls[0]);
    }

    [Fact]
    public void A_group_rename_is_undoable()
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var editor = new DraftEditorViewModel<SuiteDefinition>(Definition(),
            w => JsonSerializer.Serialize(w, json), s => JsonSerializer.Deserialize<SuiteDefinition>(s, json)!, _ => null);
        var vm = new OutlineViewModel(editor.Working, () => editor.Edited());

        vm.Sections[0].EditName = "Alpha";
        vm.CommitRename(vm.Sections[0]);
        Assert.True(editor.CanUndo);

        editor.Undo();
        vm.Reload(editor.Working);

        Assert.Equal("A", vm.Sections[0].Name);
        Assert.Equal(new[] { "A", "A", "B", "B", "C" }, editor.Working.Tests.Select(t => t.Section));
    }

    [Fact]
    public void An_empty_group_name_is_refused()
    {
        var (vm, d, calls) = New();
        vm.Sections[0].EditName = "   ";

        Assert.False(vm.CommitRename(vm.Sections[0]));
        Assert.NotEmpty(vm.RenameMessage);
        Assert.Equal("A", d.Tests[0].Section);
        Assert.Equal(0, calls[0]);
    }

    [Fact]
    public void A_group_name_already_taken_is_refused_without_a_merge()
    {
        var (vm, d, calls) = New();
        vm.Sections[0].EditName = "B";

        Assert.False(vm.CommitRename(vm.Sections[0]));
        Assert.Contains("B", vm.RenameMessage);
        Assert.Equal(new[] { "A", "A", "B", "B", "C" }, d.Tests.Select(t => t.Section));
        Assert.Equal(0, calls[0]);
    }

    [Fact]
    public void Alt_Down_from_the_end_of_a_group_crosses_a_collapsed_group()
    {
        var (vm, d, _) = New();
        vm.Sections[1].IsExpanded = false;
        vm.SelectedTest = d.Find("a2");

        Assert.True(vm.MoveSelected(1));

        Assert.Equal("C", d.Find("a2")!.Section);
        Assert.Equal("a1,b1,b2,a2,c1", Order(d));
    }

    [Fact]
    public void Alt_Down_stops_when_every_later_group_is_collapsed()
    {
        var (vm, d, _) = New();
        vm.Sections[1].IsExpanded = false;
        vm.Sections[2].IsExpanded = false;
        vm.SelectedTest = d.Find("a2");

        Assert.False(vm.MoveSelected(1));
        Assert.Equal("a1,a2,b1,b2,c1", Order(d));
    }

    [Fact]
    public void Left_and_Right_collapse_and_expand_the_group_of_the_selected_test()
    {
        var (vm, d, _) = New();
        vm.SelectedTest = d.Find("b1");

        Assert.True(vm.CollapseSelectedGroup());
        Assert.False(vm.Sections[1].IsExpanded);
        Assert.False(vm.CollapseSelectedGroup());
        Assert.True(vm.ExpandSelectedGroup());
        Assert.True(vm.Sections[1].IsExpanded);
    }

    [Fact]
    public void Rename_on_the_selected_test_starts_renaming_its_group()
    {
        var (vm, d, _) = New();
        vm.SelectedTest = d.Find("c1");

        Assert.True(vm.RenameSelectedGroup());
        Assert.True(vm.Sections[2].IsRenaming);
    }

    [Fact]
    public void Adding_a_group_makes_one_test_in_a_new_group()
    {
        var (vm, d, calls) = New();

        vm.AddGroupCommand.Execute(null);

        Assert.Equal(6, d.Tests.Count);
        Assert.Equal("New group 1", d.Tests[^1].Section);
        Assert.Equal("New group 1", vm.Sections.Last().Name);
        Assert.Single(vm.Sections.Last().Tests);
        Assert.Equal(1, calls[0]);

        vm.AddGroupCommand.Execute(null);
        Assert.Equal("New group 2", d.Tests[^1].Section);
    }
}
