using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The symbols and values the typeset formula gets in the suite viewer, the testing walkthrough and the test designer, pinned
/// (WP-64 characterisation): the viewer and the walkthrough show no page symbols, the designer does, and a page symbol is not
/// blank-checked.
/// </summary>
public class FormulaSymbolsTests
{
    private static readonly ReferencePath[] Paths =
    {
        new(VariableKind.Input, "a", null), new(VariableKind.Input, "b", null), new(VariableKind.Input, "missing", null),
        new(VariableKind.Const, "k", null), new(VariableKind.Const, "blank", null), new(VariableKind.Const, "missing", null),
        new(VariableKind.Data, "p.c", null), new(VariableKind.Data, "p.t.x", null), new(VariableKind.Data, "p.t.y", null),
        new(VariableKind.Data, "p.t", null), new(VariableKind.Data, "p", null), new(VariableKind.Data, "q.c", null)
    };

    private static SuiteTest Test() => new()
    {
        Id = "t1", Formula = "{a} * {const.k}",
        Inputs = { new SuiteInput { Id = "a", Label = "A", Symbol = "x_a", Nominal = 1.5 }, new SuiteInput { Id = "b", Label = "B", Symbol = "  " } }
    };

    private static SuiteConstant[] Constants() =>
        new[] { new SuiteConstant { Id = "k", Value = 0.1, Symbol = "k" }, new SuiteConstant { Id = "blank", Value = 2, Symbol = "" } };

    private static SuitePage Page() => new()
    {
        Id = "p", Name = "P",
        Tables = { new() { Id = "t", Columns = { new() { Id = "x", Symbol = "V" }, new() { Id = "y", Symbol = " " } } } },
        Cells = { new() { Id = "c", Symbol = "T_c" } }
    };

    private static string Show(IFormulaSymbols symbols) =>
        string.Join("; ", Paths.Select(p => $"{p.Kind}:{p.Id}={symbols.SymbolFor(p) ?? "null"}/{symbols.ValueTextFor(p) ?? "null"}"));

    private const string WithoutPages =
        "Input:a=x_a/1.5; Input:b=null/null; Input:missing=null/null; Const:k=k/0.1; Const:blank=null/2; Const:missing=null/null; " +
        "Data:p.c=null/null; Data:p.t.x=null/null; Data:p.t.y=null/null; Data:p.t=null/null; Data:p=null/null; Data:q.c=null/null";

    [Fact]
    public void The_viewer_shows_input_and_constant_symbols_only()
    {
        var viewer = new SuiteViewerTest(1, new ResolvedTest(Test(), ResolvedOrigin.Base), Constants(), null, null);
        Assert.Equal(WithoutPages, Show(viewer.FormulaSymbols));
    }

    [Fact]
    public void The_walkthrough_shows_input_and_constant_symbols_only() =>
        Assert.Equal(WithoutPages, Show(new SuiteTestSymbols(Test().Inputs, Constants())));

    [AvaloniaFact]
    public void The_designer_also_shows_page_symbols()
    {
        using var db = TestDatabase.Create();
        var test = Test();
        var definition = new SuiteDefinition { Tests = { test }, Constants = Constants().ToList(), Pages = { Page() } };
        using var vm = new TestEditorViewModel(test, () => { }, context: new() { Definition = definition });
        Assert.Equal(WithoutPages.Replace("Data:p.c=null", "Data:p.c=T_c").Replace("Data:p.t.x=null", "Data:p.t.x=V").Replace("Data:p.t.y=null", "Data:p.t.y= "), Show(vm.FormulaSymbols));
    }
}
