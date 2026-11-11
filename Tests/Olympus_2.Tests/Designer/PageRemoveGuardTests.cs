using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Designer;
public class PageRemoveGuardTests
{
    private static SuiteDefinition D() => new() { Tests = { new() { Id = "a", Name = "A" }, new() { Id = "b", Name = "B" } }, Pages = { new() { Id = "p", Name = "Readings", Test = "a", Cells = { new() { Id = "x" } } } } };
    [AvaloniaFact] public void Duplicate_of_a_test_that_owns_a_page_is_refused_with_the_message()
    {
        var d = D(); var vm = new OutlineViewModel(d, () => {}) { SelectedTest = d.Tests[0] }; Assert.Null(vm.DuplicateSelected()); Assert.Equal(PageGuard.RefusalMessage,vm.GuardMessage); Assert.Equal(2,d.Tests.Count);
        vm.SelectedTest = d.Tests[1]; Assert.NotNull(vm.DuplicateSelected()); Assert.Empty(vm.GuardMessage);
    }
    [AvaloniaFact] public void Duplicate_of_a_test_that_reads_a_page_is_refused()
    {
        var d = D(); d.Tests[1].Formula = "{data.p.x}"; var vm = new OutlineViewModel(d, () => {}) { SelectedTest = d.Tests[1] }; Assert.Null(vm.DuplicateSelected());
    }
    [AvaloniaFact] public void Outline_remove_also_removes_the_owned_page()
    {
        var d = D(); var vm = new OutlineViewModel(d, () => {}) { SelectedTest = d.Tests[0] }; Assert.True(vm.RemoveSelected()); Assert.Empty(d.Pages); Assert.Single(d.Tests);
    }
    [AvaloniaFact] public void Remove_of_a_test_that_owns_a_page_asks_first()
    {
        using var db = TestDatabase.Create(); var d = D(); var vm = new SuiteDraftViewModel(new SuiteManager(),0,d) { CountResults = _ => (0,0) };
        vm.RemoveTestCommand.Execute(null); Assert.True(vm.IsConfirmingRemove); Assert.Contains("Readings",vm.RemoveConfirmText); Assert.Single(d.Pages);
        vm.CancelRemoveCommand.Execute(null); Assert.False(vm.IsConfirmingRemove); Assert.Equal(2,d.Tests.Count); Assert.Single(d.Pages);
        vm.RemoveTestCommand.Execute(null); vm.ConfirmRemoveCommand.Execute(null); Assert.Empty(d.Pages); Assert.Single(d.Tests);
    }
    [AvaloniaFact] public void Remove_of_a_plain_test_is_unchanged()
    {
        using var db = TestDatabase.Create(); var d = D(); var vm = new SuiteDraftViewModel(new SuiteManager(),0,d) { CountResults = _ => (0,0) }; vm.SelectedTest = d.Tests[1]; vm.RemoveTestCommand.Execute(null); Assert.False(vm.IsConfirmingRemove); Assert.Single(d.Tests); Assert.Single(d.Pages);
    }
}
