using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Designer;
public class DuplicateTestPagesTests
{
    private static SuiteDefinition D() => new()
    {
        Tests = { new() { Id = "a", Name = "A", Formula = "max({data.p.x})" }, new() { Id = "b", Name = "B" } },
        Pages = { new() { Id = "p", Name = "Readings", Test = "a", Cells = { new() { Id = "x" } } } }
    };

    [AvaloniaFact]
    public void Duplicate_carries_the_owned_pages_with_unique_ids_and_rewritten_formulas()
    {
        var d = D(); var vm = new OutlineViewModel(d, () => { }) { SelectedTest = d.Tests[0] };
        var copy = vm.DuplicateSelected();
        Assert.NotNull(copy); Assert.Equal(3, d.Tests.Count); Assert.Equal(2, d.Pages.Count);
        var page = Assert.Single(d.Pages, p => p.Test == copy!.Id);
        Assert.NotEqual("p", page.Id); Assert.Equal("p", d.Pages[0].Id); Assert.Equal("a", d.Pages[0].Test);
        Assert.Contains("data." + page.Id, copy!.Formula); Assert.DoesNotContain("data.p.", copy.Formula);
        Assert.Contains("data.p.", d.Tests[0].Formula);
    }

    [AvaloniaFact]
    public void Undo_removes_the_copy_and_its_pages_together()
    {
        using var db = TestDatabase.Create(); var d = D(); var vm = new SuiteDraftViewModel(new SuiteManager(), 0, d) { CountResults = _ => (0, 0) };
        vm.SelectedTest = d.Tests[0]; vm.DuplicateTestCommand.Execute(null);
        Assert.Equal(3, vm.Definition.Tests.Count); Assert.Equal(2, vm.Definition.Pages.Count);
        vm.UndoCommand.Execute(null);
        Assert.Equal(2, vm.Definition.Tests.Count); Assert.Single(vm.Definition.Pages);
    }

    [AvaloniaFact]
    public void A_test_with_no_pages_duplicates_as_before()
    {
        var d = D(); var vm = new OutlineViewModel(d, () => { }) { SelectedTest = d.Tests[1] };
        var copy = vm.DuplicateSelected();
        Assert.NotNull(copy); Assert.Equal("bCopy", copy!.Id); Assert.Equal("B (copy)", copy.Name); Assert.Single(d.Pages);
    }
}
