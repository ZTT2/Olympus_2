using Avalonia.Headless.XUnit;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Designer;

public class TestEditorPageTests
{
    private static SuiteDefinition Definition(SuiteTest a, SuiteTest b) => new()
    {
        Tests = { a, b },
        Pages =
        {
            new SuitePage
            {
                Id = "shared", Name = "Shared",
                Tables = { new PageTable { Id = "t", Rows = new PageRows { Mode = PageRows.Open, Start = 3, MaxRows = 5 }, Columns = { new PageColumn { Id = "mode", Kind = PageColumn.Choice, Items = new() { "a", "b" } }, new PageColumn { Id = "v", Kind = PageColumn.Reading } } } }
            }
        }
    };

    [AvaloniaFact]
    public void Applies_when_accepts_a_choice_cell_and_shows_F225_for_a_number()
    {
        var a = new SuiteTest { Id = "a", Formula = "1" }; var b = new SuiteTest { Id = "b", Formula = "1" };
        using var vm = new TestEditorViewModel(a, () => { }, context: new() { Definition = Definition(a, b) });
        vm.AppliesWhen = "{data.shared.t.mode.1} = \"a\"";
        Assert.Equal("{data.shared.t.mode.1} = \"a\"", a.Applies);
        Assert.Equal(string.Empty, vm.AppliesProblem);
        vm.AppliesWhen = "{data.shared.t.v.1} > 1";
        Assert.StartsWith("F225", vm.AppliesProblem);
    }

    [AvaloniaFact]
    public void Add_input_page_makes_an_owned_page_with_test_set_and_remove_deletes_it()
    {
        var a = new SuiteTest { Id = "a", Formula = "1" }; var b = new SuiteTest { Id = "b", Formula = "1" };
        var d = Definition(a, b);
        using var vm = new TestEditorViewModel(a, () => { }, context: new() { Definition = d });
        Assert.Null(vm.OwnedPage);
        vm.AddInputPageCommand.Execute(null);
        Assert.NotNull(vm.OwnedPage);
        var owned = Assert.Single(d.Pages, p => p.Test == "a");
        Assert.Equal("a", owned.Test);
        Assert.False(vm.AddInputPageCommand.CanExecute(null));
        vm.RemoveOwnedPageCommand.Execute(null);
        Assert.Null(vm.OwnedPage);
        Assert.DoesNotContain(d.Pages, p => p.Test == "a");
    }

    [AvaloniaFact]
    public void A_second_test_reading_an_owned_page_gives_F221()
    {
        var a = new SuiteTest { Id = "a", Formula = "1" }; var b = new SuiteTest { Id = "b", Formula = "{data.owned.t.v}" };
        var d = Definition(a, b);
        d.Pages.Add(new SuitePage { Id = "owned", Name = "Owned", Test = "a", Tables = { new PageTable { Id = "t", Rows = new PageRows { Mode = PageRows.Open, Start = 3, MaxRows = 5 }, Columns = { new PageColumn { Id = "v" } } } } });
        using var vm = new TestEditorViewModel(b, () => { }, context: new() { Definition = d });
        var errors = FormulaValidator.Validate(b.Formula, vm.FormulaContext).Errors;
        Assert.Contains(errors, e => e.Code == "F221");
    }

    [AvaloniaFact]
    public void Edit_shared_page_raises_the_event_and_the_shared_page_is_listed()
    {
        var a = new SuiteTest { Id = "a", Formula = "{data.shared.t.v}" }; var b = new SuiteTest { Id = "b", Formula = "1" };
        using var vm = new TestEditorViewModel(a, () => { }, context: new() { Definition = Definition(a, b) });
        Assert.Equal("shared", Assert.Single(vm.SharedPagesRead).Id);
        string? raised = null;
        vm.EditSharedPageRequested += id => raised = id;
        vm.EditSharedPageCommand.Execute("shared");
        Assert.Equal("shared", raised);
    }
}
