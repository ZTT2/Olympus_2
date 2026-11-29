using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>A20-08 (WP-75): the suite viewer and the walkthrough give a page (Data) variable in the typeset formula its Symbol, as the designer does.</summary>
public class PageFormulaSymbolsTests
{
    private static readonly ReferencePath Cell = new(VariableKind.Data, "p.c", null);
    private static readonly ReferencePath Column = new(VariableKind.Data, "p.t.x", null);

    private static SuiteTest Test() => new() { Id = "t1", Name = "T", Section = "S", Formula = "{p.c} * {a}", Inputs = { new SuiteInput { Id = "a", Symbol = "x_a" } } };

    private static SuitePage Page() => new()
    {
        Id = "p", Name = "P",
        Tables = { new() { Id = "t", Columns = { new() { Id = "x", Symbol = "V" } } } },
        Cells = { new() { Id = "c", Symbol = "T_c" } }
    };

    [Fact]
    public void The_viewer_shows_a_page_variables_symbol_when_the_suites_pages_are_given()
    {
        var viewer = new SuiteViewerTest(1, new ResolvedTest(Test(), ResolvedOrigin.Base), Array.Empty<SuiteConstant>(), null, null, pages: new[] { Page() });
        Assert.Equal("T_c", viewer.FormulaSymbols.SymbolFor(Cell));
        Assert.Equal("V", viewer.FormulaSymbols.SymbolFor(Column));
        Assert.Equal("x_a", viewer.FormulaSymbols.SymbolFor(new ReferencePath(VariableKind.Input, "a", null)));
    }

    [AvaloniaFact]
    public void The_View_Suite_dialog_passes_the_resolved_suites_pages_to_each_tests_symbols()
    {
        var definition = new SuiteDefinition { Tests = { Test() }, Pages = { Page() } };
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 1, VersionNumber = 1, State = SuiteStates.Published, Definition = definition.ToJson() },
            null, AssignmentSources.Default, null, null, null, new TestSuite { Name = "Suite" },
            SuiteResolver.Resolve(definition, null, null));
        var viewer = new SuiteViewerViewModel(new DialogManager(), assignment, string.Empty);

        Assert.Equal("T_c", viewer.Sections[0].Tests[0].FormulaSymbols.SymbolFor(Cell));
    }

    [AvaloniaFact]
    public void The_walkthrough_preview_shows_a_page_variables_symbol_when_the_suites_pages_are_given()
    {
        var entry = WalkthroughEntryViewModel.ForPreview(Test(), new Units(), Array.Empty<SuiteConstant>(), pages: new[] { Page() });
        Assert.Equal("T_c", entry.CalculationSymbols.SymbolFor(Cell));
        Assert.Equal("V", entry.CalculationSymbols.SymbolFor(Column));
    }
}
