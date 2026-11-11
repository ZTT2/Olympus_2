using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Designer;
public class TestEditorPageContextTests
{
    [AvaloniaFact] public void The_formula_context_lists_the_definitions_pages()
    {
        using var db = TestDatabase.Create(); var t = new SuiteTest { Id = "a",Formula = "1" }; var d = new SuiteDefinition { Tests = { t },Pages = { new() { Id = "p",Name = "P",Tables = { new() { Id = "t",Columns = { new() { Id = "x",Symbol = "V" } } } } } } };
        using var vm = new TestEditorViewModel(t,() => {},context:new() { Definition = d }); Assert.Contains("p",vm.FormulaContext.Pages.Keys); Assert.Equal(FormulaPart.Applies,vm.AppliesContext.Part); Assert.Equal("V",vm.FormulaSymbols.SymbolFor(new(VariableKind.Data,"p.t.x",null))); d.Pages[0].Tables[0].Columns[0].Symbol = null; Assert.Null(vm.FormulaSymbols.SymbolFor(new(VariableKind.Data,"p.t.x",null))); Assert.Contains(FormulaEditorModel.Completions("{data.",6,vm.FormulaContext),c => c.Label == "p");
    }
}
