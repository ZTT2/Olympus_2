using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The outline pane of the test designer: sections, filter and the structure edits (move, add, duplicate, remove).</summary>
public sealed class OutlineTests
{
    private static SuiteDefinition Definition()
    {
        var d = new SuiteDefinition();
        foreach (var (id, section) in new[] { ("a1", "A"), ("a2", "A"), ("a3", "A"), ("b1", "B"), ("b2", "B"), ("c1", "C"), ("c2", "C") })
            d.Tests.Add(new SuiteTest { Id = id, Name = "Test " + id.ToUpperInvariant(), Section = section });
        return d;
    }

    private static string Order(SuiteDefinition d) => string.Join(",", d.Tests.Select(t => t.Id));

    private static string Shown(OutlineViewModel vm) =>
        string.Join("|", vm.Sections.Select(s => s.Name + ":" + string.Join(",", s.Tests.Select(t => t.Id))));

    private static (OutlineViewModel Vm, SuiteDefinition Definition, int[] Calls) New()
    {
        var d = Definition();
        var calls = new[] { 0 };
        return (new OutlineViewModel(d, () => calls[0]++), d, calls);
    }

    [Fact]
    public void Sections_Follow_The_Order_Of_First_Appearance()
    {
        var (vm, _, _) = New();
        Assert.Equal("A:a1,a2,a3|B:b1,b2|C:c1,c2", Shown(vm));
    }

    [Fact]
    public void A_Test_Without_A_Section_Is_Listed_Under_General()
    {
        var d = Definition();
        d.Tests.Add(new SuiteTest { Id = "x1", Name = "X", Section = "" });
        var vm = new OutlineViewModel(d, () => { });
        Assert.Equal("General", vm.Sections.Last().Name);
    }

    [Fact]
    public void MoveTest_Within_A_Section_Reorders_It()
    {
        var (vm, d, calls) = New();
        Assert.True(vm.MoveTest("a1", "A", 2));
        Assert.Equal("a2,a3,a1,b1,b2,c1,c2", Order(d));
        Assert.Equal("A", d.Find("a1")!.Section);
        Assert.Equal("A:a2,a3,a1|B:b1,b2|C:c1,c2", Shown(vm));
        Assert.Equal(1, calls[0]);
    }

    [Fact]
    public void MoveTest_Across_Sections_Changes_The_Section_And_The_Flat_Order()
    {
        var (vm, d, calls) = New();
        Assert.True(vm.MoveTest("a2", "C", 1));
        Assert.Equal("C", d.Find("a2")!.Section);
        Assert.Equal("a1,a3,b1,b2,c1,a2,c2", Order(d));
        Assert.Equal("A:a1,a3|B:b1,b2|C:c1,a2,c2", Shown(vm));
        Assert.Equal(1, calls[0]);
    }

    [Fact]
    public void MoveTest_To_A_New_Section_Puts_That_Section_Last()
    {
        var (vm, d, calls) = New();
        Assert.True(vm.MoveTest("a1", "D", 0));
        Assert.Equal("D", d.Find("a1")!.Section);
        Assert.Equal("a2,a3,b1,b2,c1,c2,a1", Order(d));
        Assert.Equal("D", vm.Sections.Last().Name);
        Assert.Equal(1, calls[0]);
    }

    [Fact]
    public void MoveTest_Of_The_Only_Test_Of_A_Section_Drops_That_Section()
    {
        var (vm, d, _) = New();
        vm.MoveTest("a1", "D", 0);
        Assert.True(vm.MoveTest("a1", "B", 0));
        Assert.Equal("a2,a3,a1,b1,b2,c1,c2", Order(d));
        Assert.Equal("B", d.Find("a1")!.Section);
        Assert.Equal("A:a2,a3|B:a1,b1,b2|C:c1,c2", Shown(vm));
        Assert.DoesNotContain(vm.Sections, s => s.Name == "D");
    }

    [Fact]
    public void MoveTest_Clamps_The_Index()
    {
        var (vm, d, _) = New();
        Assert.True(vm.MoveTest("a1", "B", 99));
        Assert.Equal("a2,a3,b1,b2,a1,c1,c2", Order(d));
        Assert.True(vm.MoveTest("c2", "A", -5));
        Assert.Equal("c2,a2,a3", string.Join(",", vm.Sections.First(s => s.Name == "A").Tests.Select(t => t.Id)));
        Assert.Equal("c2,a2,a3,b1,b2,a1,c1", Order(d));
    }

    [Fact]
    public void MoveTest_That_Changes_Nothing_Returns_False_And_Does_Not_Call_Changed()
    {
        var (vm, d, calls) = New();
        Assert.False(vm.MoveTest("a2", "A", 1));
        Assert.False(vm.MoveTest("a3", "A", 99));
        Assert.False(vm.MoveTest("nope", "A", 0));
        Assert.Equal("a1,a2,a3,b1,b2,c1,c2", Order(d));
        Assert.Equal(0, calls[0]);
    }

    [Fact]
    public void MoveTest_Keeps_The_Selection()
    {
        var (vm, d, _) = New();
        vm.SelectedTest = d.Find("a2");
        vm.MoveTest("a2", "C", 0);
        Assert.Same(d.Find("a2"), vm.SelectedTest);
    }

    [Fact]
    public void MoveSelected_Down_And_Up_Within_A_Section()
    {
        var (vm, d, calls) = New();
        vm.SelectedTest = d.Find("a1");
        Assert.True(vm.MoveSelected(1));
        Assert.Equal("a2,a1,a3,b1,b2,c1,c2", Order(d));
        Assert.True(vm.MoveSelected(-1));
        Assert.Equal("a1,a2,a3,b1,b2,c1,c2", Order(d));
        Assert.Equal(2, calls[0]);
    }

    [Fact]
    public void MoveSelected_Down_At_The_Bottom_Of_A_Section_Goes_To_The_Start_Of_The_Next()
    {
        var (vm, d, _) = New();
        vm.SelectedTest = d.Find("a3");
        Assert.True(vm.MoveSelected(1));
        Assert.Equal("B", d.Find("a3")!.Section);
        Assert.Equal("a1,a2,a3,b1,b2,c1,c2", Order(d));
        Assert.Equal("A:a1,a2|B:a3,b1,b2|C:c1,c2", Shown(vm));
    }

    [Fact]
    public void MoveSelected_Up_At_The_Top_Of_A_Section_Goes_To_The_End_Of_The_Previous()
    {
        var (vm, d, _) = New();
        vm.SelectedTest = d.Find("b1");
        Assert.True(vm.MoveSelected(-1));
        Assert.Equal("A", d.Find("b1")!.Section);
        Assert.Equal("A:a1,a2,a3,b1|B:b2|C:c1,c2", Shown(vm));
        Assert.Same(d.Find("b1"), vm.SelectedTest);
    }

    [Fact]
    public void MoveSelected_Returns_False_At_The_Very_Top_And_Bottom()
    {
        var (vm, d, calls) = New();
        vm.SelectedTest = d.Find("a1");
        Assert.False(vm.MoveSelected(-1));
        vm.SelectedTest = d.Find("c2");
        Assert.False(vm.MoveSelected(1));
        vm.SelectedTest = null;
        Assert.False(vm.MoveSelected(1));
        Assert.Equal("a1,a2,a3,b1,b2,c1,c2", Order(d));
        Assert.Equal(0, calls[0]);
    }

    [Fact]
    public void Filter_Hides_Non_Matching_Tests_And_Empty_Sections()
    {
        var (vm, _, _) = New();
        vm.Filter = "test b";
        Assert.Equal("B:b1,b2", Shown(vm));
        vm.Filter = "A2";
        Assert.Equal("A:a2", Shown(vm));
        vm.Filter = "zzz";
        Assert.Empty(vm.Sections);
        vm.Filter = "";
        Assert.Equal("A:a1,a2,a3|B:b1,b2|C:c1,c2", Shown(vm));
    }

    [Fact]
    public void Move_With_A_Filter_Uses_The_Unfiltered_Section_Positions()
    {
        var (vm, d, _) = New();
        vm.Filter = "a1";
        Assert.True(vm.MoveTest("a1", "A", 2));
        Assert.Equal("a2,a3,a1,b1,b2,c1,c2", Order(d));
        Assert.Equal("A:a1", Shown(vm));
    }

    [Fact]
    public void AddTest_Uses_The_Selected_Tests_Section_And_A_Unique_Id()
    {
        var (vm, d, calls) = New();
        d.Tests.Add(new SuiteTest { Id = "test1", Name = "Existing", Section = "C" });
        vm.Rebuild();
        vm.SelectedTest = d.Find("b1");

        var added = vm.AddTest();

        Assert.NotNull(added);
        Assert.Equal("test2", added!.Id);
        Assert.Equal("New test 2", added.Name);
        Assert.Equal("B", added.Section);
        Assert.Equal("a1,a2,a3,b1,b2,test2,c1,c2,test1", Order(d));
        Assert.Same(added, vm.SelectedTest);
        Assert.Equal(1, calls[0]);
    }

    [Fact]
    public void AddTest_Without_A_Selection_Goes_To_General_And_The_Command_Does_The_Same()
    {
        var (vm, d, calls) = New();
        vm.AddTestCommand.Execute(null);
        Assert.Equal("General", d.Tests.Last().Section);
        Assert.Equal("test1", d.Tests.Last().Id);
        Assert.Equal("General", vm.Sections.Last().Name);
        var second = vm.AddTest("A");
        Assert.Equal("A", second!.Section);
        Assert.Equal("a1,a2,a3,test2,b1,b2,c1,c2,test1", Order(d));
        Assert.Equal(2, calls[0]);
    }

    [Fact]
    public void DuplicateSelected_Gives_A_Valid_Unique_Id_And_An_Independent_Copy()
    {
        var (vm, d, calls) = New();
        var original = d.Find("a2")!;
        original.PreviousIds = new() { "old" };
        original.Inputs.Add(new SuiteInput { Id = "x", Label = "X" });
        vm.SelectedTest = original;

        var copy = vm.DuplicateSelected();

        Assert.NotNull(copy);
        Assert.Equal("a22", copy!.Id);
        Assert.Matches(new Regex("^[a-z][A-Za-z0-9]*$"), copy.Id);
        Assert.Equal("Test A2 (copy)", copy.Name);
        Assert.Null(copy.PreviousIds);
        Assert.Equal("A", copy.Section);
        Assert.Equal("a1,a2,a22,a3,b1,b2,c1,c2", Order(d));
        Assert.Same(copy, vm.SelectedTest);
        Assert.Equal(1, calls[0]);

        copy.Name = "Changed";
        copy.Inputs[0].Label = "Changed";
        Assert.Equal("Test A2", original.Name);
        Assert.Equal("X", original.Inputs[0].Label);
        Assert.Equal(new[] { "old" }, original.PreviousIds);

        vm.SelectedTest = original;
        Assert.Equal("a23", vm.DuplicateSelected()!.Id);
    }

    [Fact]
    public void DuplicateSelected_Keeps_The_Id_Within_Forty_Characters()
    {
        var d = new SuiteDefinition();
        var longId = "a" + new string('b', 39);
        d.Tests.Add(new SuiteTest { Id = longId, Name = "Long", Section = "A" });
        var vm = new OutlineViewModel(d, () => { }) { SelectedTest = d.Tests[0] };

        var copy = vm.DuplicateSelected()!;

        Assert.True(copy.Id.Length <= 40);
        Assert.Matches(new Regex("^[a-z][A-Za-z0-9]*$"), copy.Id);
        Assert.Equal(40, copy.Id.Length);
        Assert.EndsWith("2", copy.Id);
    }

    [Fact]
    public void DuplicateSelected_Without_A_Selection_Does_Nothing()
    {
        var (vm, d, calls) = New();
        Assert.Null(vm.DuplicateSelected());
        Assert.Equal(7, d.Tests.Count);
        Assert.Equal(0, calls[0]);
        Assert.False(vm.DuplicateCommand.CanExecute(null));
        vm.SelectedTest = d.Tests[0];
        Assert.True(vm.DuplicateCommand.CanExecute(null));
    }

    [Fact]
    public void RemoveSelected_Selects_The_Next_Test_Else_The_Previous_Else_None()
    {
        var (vm, d, calls) = New();
        vm.SelectedTest = d.Find("a2");
        Assert.True(vm.RemoveSelected());
        Assert.Null(d.Find("a2"));
        Assert.Equal("a3", vm.SelectedTest!.Id);
        Assert.Equal(1, calls[0]);

        vm.SelectedTest = d.Find("c2");
        Assert.True(vm.RemoveSelected());
        Assert.Equal("c1", vm.SelectedTest!.Id);

        foreach (var id in new[] { "a1", "a3", "b1", "b2", "c1" })
        {
            vm.SelectedTest = d.Find(id);
            Assert.True(vm.RemoveSelected());
        }
        Assert.Empty(d.Tests);
        Assert.Null(vm.SelectedTest);
        Assert.Empty(vm.Sections);
        Assert.False(vm.RemoveSelected());
        Assert.False(vm.RemoveCommand.CanExecute(null));
    }

    [Fact]
    public void Reload_Keeps_The_Selection_By_Id_When_The_Test_Still_Exists()
    {
        var (vm, d, _) = New();
        vm.SelectedTest = d.Find("b2");
        var fresh = Definition();
        fresh.Tests.RemoveAll(t => t.Id == "a1");

        vm.Reload(fresh);

        Assert.Same(fresh.Find("b2"), vm.SelectedTest);
        Assert.Equal("A:a2,a3|B:b1,b2|C:c1,c2", Shown(vm));

        vm.SelectedTest = fresh.Find("b2");
        var without = Definition();
        without.Tests.RemoveAll(t => t.Id == "b2");
        vm.Reload(without);
        Assert.Null(vm.SelectedTest);
    }

    [Fact]
    public void Rebuild_Shows_An_Outside_Rename_Of_A_Section()
    {
        var (vm, d, _) = New();
        foreach (var t in d.Tests.Where(t => t.Section == "B")) t.Section = "Beta";
        vm.Rebuild();
        Assert.Equal("A:a1,a2,a3|Beta:b1,b2|C:c1,c2", Shown(vm));
    }

    [Fact]
    public void Rebuild_Raises_One_Collection_Change()
    {
        var (vm, _, _) = New();
        var raised = 0;
        vm.Sections.CollectionChanged += (_, _) => raised++;

        vm.Rebuild();

        Assert.Equal(1, raised);
        Assert.Equal("A:a1,a2,a3|B:b1,b2|C:c1,c2", Shown(vm));
    }

    [Fact]
    public void RebuildIfChanged_Rebuilds_Only_When_A_Name_Id_Or_Section_Differs()
    {
        var (vm, d, _) = New();
        var raised = 0;
        vm.Sections.CollectionChanged += (_, _) => raised++;

        Assert.False(vm.RebuildIfChanged());
        Assert.Equal(0, raised);

        d.Find("b1")!.Name = "Renamed";
        Assert.True(vm.RebuildIfChanged());
        Assert.Equal(1, raised);
        Assert.Equal("Renamed", vm.Sections[1].Tests[0].Name);

        d.Find("b1")!.Section = "A";
        Assert.True(vm.RebuildIfChanged());
        Assert.Equal("A:a1,a2,a3,b1|B:b2|C:c1,c2", Shown(vm));
        Assert.False(vm.RebuildIfChanged());
    }

    [Fact]
    public void Remove_Raises_RemoveRequested_Instead_Of_Removing_When_Someone_Listens()
    {
        var (vm, d, calls) = New();
        vm.SelectedTest = d.Find("a2");
        var requested = 0;
        vm.RemoveRequested += (_, _) => requested++;

        vm.RemoveCommand.Execute(null);

        Assert.Equal(1, requested);
        Assert.NotNull(d.Find("a2"));
        Assert.Equal(0, calls[0]);
    }

    [Fact]
    public void Remove_Removes_Straight_Away_When_Nobody_Listens()
    {
        var (vm, d, _) = New();
        vm.SelectedTest = d.Find("a2");

        vm.RemoveCommand.Execute(null);

        Assert.Null(d.Find("a2"));
    }
}
