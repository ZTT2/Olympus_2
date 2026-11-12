using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The counts, the flat Find Tests list and Rename Group of the Tests and Outline screen.</summary>
public sealed class OutlineFindTests
{
    private static OutlineViewModel New()
    {
        var d = new SuiteDefinition();
        foreach (var (id, section, kind) in new[] { ("a1", "Alpha", "numeric"), ("a2", "Alpha", "checklist"), ("b1", "Beta", "numeric") })
            d.Tests.Add(new SuiteTest { Id = id, Name = "Test " + id.ToUpperInvariant(), Section = section, Kind = kind });
        return new OutlineViewModel(d, () => { });
    }

    [Fact]
    public void The_counts_cover_the_whole_suite_and_follow_the_edits()
    {
        var vm = New();
        Assert.Equal(3, vm.TestCount);
        Assert.Equal(2, vm.GroupCount);
        Assert.Equal("3 tests · 2 groups", vm.CountText);
        Assert.False(vm.HasNoTests);

        vm.Filter = "a1";
        Assert.Equal("3 tests · 2 groups", vm.CountText);

        vm.Filter = string.Empty;
        vm.AddTest("Gamma");
        Assert.Equal("4 tests · 3 groups", vm.CountText);
    }

    [Fact]
    public void The_find_list_is_flat_in_suite_order_with_group_and_kind()
    {
        var vm = New();
        Assert.Equal(new[] { "a1", "a2", "b1" }, vm.FindRows.Select(r => r.Id));
        Assert.Equal(new[] { "Alpha", "Alpha", "Beta" }, vm.FindRows.Select(r => r.Group));
        Assert.Equal(new[] { "Numeric", "Checklist", "Numeric" }, vm.FindRows.Select(r => r.KindText));
        Assert.Equal("3 of 3 tests", vm.FindCountText);
    }

    [Fact]
    public void The_find_filter_matches_name_id_or_group_and_leaves_the_outline_filter_alone()
    {
        var vm = New();
        vm.FindFilter = "beta";
        Assert.Equal(new[] { "b1" }, vm.FindRows.Select(r => r.Id));
        Assert.Equal("1 of 3 tests", vm.FindCountText);
        Assert.Equal(2, vm.Sections.Count);   // the Arrange list is not filtered

        vm.FindFilter = "A2";
        Assert.Equal(new[] { "a2" }, vm.FindRows.Select(r => r.Id));

        vm.FindFilter = "nothing like this";
        Assert.Empty(vm.FindRows);
        Assert.True(vm.HasNoFindRows);
    }

    [Fact]
    public void The_find_list_follows_a_new_test_and_the_problem_counts()
    {
        var vm = New();
        vm.SetProblems(new[]
        {
            new SuiteProblem("S401", ProblemSeverity.Error, "base", "a2", "x"),
            new SuiteProblem("W502", ProblemSeverity.Warning, "base", "a2", "y"),
            new SuiteProblem("S402", ProblemSeverity.Error, "base", null, "z")
        });
        Assert.Equal(new[] { 0, 2, 0 }, vm.FindRows.Select(r => r.ProblemCount));
        Assert.True(vm.FindRows[1].HasProblems);
        Assert.True(vm.FindRows[0].HasNoProblems);

        vm.AddTest();
        Assert.Equal(4, vm.FindRows.Count);
        Assert.Equal(2, vm.FindRows.Single(r => r.Id == "a2").ProblemCount);
    }

    [Fact]
    public void Rename_Group_needs_a_selected_test_and_starts_renaming_its_group()
    {
        var vm = New();
        Assert.False(vm.RenameSelectedGroupCommand.CanExecute(null));

        vm.SelectedTest = vm.Sections[1].Tests[0];
        Assert.True(vm.RenameSelectedGroupCommand.CanExecute(null));
        vm.RenameSelectedGroupCommand.Execute(null);
        Assert.True(vm.Sections[1].IsRenaming);
        Assert.False(vm.Sections[0].IsRenaming);
    }
}
