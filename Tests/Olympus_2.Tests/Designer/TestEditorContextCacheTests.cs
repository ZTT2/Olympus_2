using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// WP-22a (A23-06, A22-08): an edit that changes nothing a formula is checked against hands the formula editors the same validation
/// context, symbols and for-each options, so they do not check again; a change to what they depend on gives new ones.
/// </summary>
public sealed class TestEditorContextCacheTests
{
    private static SuiteDefinition Definition()
    {
        var test = new SuiteTest
        {
            Id = "a", Name = "A", Section = "G", Formula = "{x.mean} * {const.k}", When = "{const.k} > 1",
            Limits = new SuiteLimits { Min = "1" },
            Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } }
        };
        return new SuiteDefinition
        {
            Tests = { test, new SuiteTest { Id = "b", Name = "B", Formula = "{test.a}" } },
            Constants = { new SuiteConstant { Id = "k", Value = 2 } }
        };
    }

    private static TestEditorViewModel Form(SuiteDefinition d) =>
        new(d.Tests[0], () => { }, null, new TestEditorContext { Definition = d, Modality = "CT" });

    [Fact]
    public void A_name_edit_keeps_the_contexts_symbols_and_for_each_options()
    {
        using var db = TestDatabase.Create();
        var form = Form(Definition());
        var formula = form.FormulaContext; var condition = form.ConditionContext; var limit = form.LimitContext;
        var pass = form.LimitPassContext; var applies = form.AppliesContext; var symbols = form.FormulaSymbols; var options = form.ForEachOptions;

        form.Name = "Renamed";

        Assert.Same(formula, form.FormulaContext);
        Assert.Same(condition, form.ConditionContext);
        Assert.Same(limit, form.LimitContext);
        Assert.Same(pass, form.LimitPassContext);
        Assert.Same(applies, form.AppliesContext);
        Assert.Same(symbols, form.FormulaSymbols);
        Assert.Same(options, form.ForEachOptions);
    }

    [Fact]
    public void An_added_input_or_constant_gives_a_new_context()
    {
        using var db = TestDatabase.Create();
        var d = Definition();
        var form = Form(d);
        var first = form.FormulaContext;
        form.AddInputCommand.Execute(null);
        var second = form.FormulaContext;
        Assert.NotSame(first, second);
        Assert.Contains(form.Inputs[^1].Id, second.InputIds);

        d.Constants.Add(new SuiteConstant { Id = "k2", Value = 3 });   // made elsewhere (the suite header), noticed on the next read
        Assert.NotSame(second, form.FormulaContext);
        Assert.Contains("k2", form.FormulaContext.ConstantIds);
    }

    [Fact]
    public void A_symbol_edit_gives_new_symbols_and_the_condition_problem_follows_the_text()
    {
        using var db = TestDatabase.Create();
        var form = Form(Definition());
        var symbols = form.FormulaSymbols;
        form.Inputs[0].Symbol = "x_1";
        Assert.NotSame(symbols, form.FormulaSymbols);
        Assert.Equal("x_1", form.FormulaSymbols.SymbolFor(new Olympus_2.Models.Testing.Suites.Formulas.ReferencePath(Olympus_2.Models.Testing.Suites.Formulas.VariableKind.Input, "x", null)));

        Assert.Equal(string.Empty, form.ConditionProblem);
        form.Condition = "{const.nosuch} > 1";
        Assert.StartsWith("F2", form.ConditionProblem);
        form.Condition = "{const.k} > 1";
        Assert.Equal(string.Empty, form.ConditionProblem);
    }

    [Fact]
    public void A_page_unit_edit_keeps_the_page_editor_formula_context_and_a_label_edit_renews_it()
    {
        var page = new SuitePage
        {
            Id = "p", Name = "Page",
            Tables =
            {
                new PageTable
                {
                    Id = "t", Label = "Table", Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "A" } },
                    Columns =
                    {
                        new PageColumn { Id = "x", Label = "X", Kind = PageColumn.Reading },
                        new PageColumn { Id = "y", Label = "Y", Kind = PageColumn.Calculated, Formula = "{x} * 2" }
                    }
                }
            }
        };
        var d = new SuiteDefinition { Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "mean({data.p.t.x})" } }, Pages = { page } };
        var editor = new PageEditorViewModel(page, null, new PageEditorContext { Definition = d, Modality = "CT" });
        var column = editor.Tables[0].Columns[1];
        var first = column.FormulaContext;

        editor.Tables[0].Columns[0].Unit = "mGy";
        Assert.Same(first, column.FormulaContext);

        editor.Tables[0].Label = "Renamed table";   // the F2xx messages name items by their labels
        Assert.NotSame(first, column.FormulaContext);
        Assert.Equal("Renamed table", column.FormulaContext!.Table!.Label);
    }
}
