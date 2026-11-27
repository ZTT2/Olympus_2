using System.ComponentModel;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Designer;

/// <summary>WP-09e (A22-10, A22-11): page column and page cell formulas are checked against the same scope as the suite validator, and the error text follows every edit.</summary>
public sealed class PageFormulaContextTests
{
    private const string Modality = "CT";

    // A numeric unit attribute that only the modality has (not make, model, serial or manufacture date).
    private static string ModalityAttribute() =>
        UnitAttributeReader.KeysFor(Modality).First(k => k.Value.Kind == UnitAttributeKind.Number && !UnitAttributeReader.KeysFor(null).ContainsKey(k.Key)).Key;

    private static SuiteDefinition Definition(string columnFormula, string? cellFormula = null, bool withConstant = true)
    {
        var page = new SuitePage
        {
            Id = "p", Name = "Page",
            Tables =
            {
                new PageTable
                {
                    Id = "t", Label = "Table", Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "A", "B" } },
                    Columns =
                    {
                        new PageColumn { Id = "x", Label = "X", Kind = PageColumn.Reading },
                        new PageColumn { Id = "y", Label = "Y", Kind = PageColumn.Calculated, Formula = columnFormula }
                    }
                }
            }
        };
        if (cellFormula is not null) page.Cells.Add(new PageCell { Id = "c", Label = "C", Kind = PageColumn.Calculated, Formula = cellFormula });
        var d = new SuiteDefinition { Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "mean({data.p.t.x})" } }, Pages = { page } };
        if (withConstant) d.Constants.Add(new SuiteConstant { Id = "k", Value = 2 });
        return d;
    }

    private static PageEditorViewModel Editor(SuiteDefinition d) => new(d.Pages[0], null, new PageEditorContext { Definition = d, Modality = Modality });

    private static bool ValidatorFlagsFormulas(SuiteDefinition d) =>
        SuiteValidator.Validate(d, null, null, Modality).Any(p => p.Code.StartsWith('F'));

    private static List<string> Raised(INotifyPropertyChanged source)
    {
        var names = new List<string>();
        source.PropertyChanged += (_, e) => names.Add(e.PropertyName ?? string.Empty);
        return names;
    }

    [Fact]
    public void A_column_using_a_constant_and_a_unit_attribute_shows_no_error_and_agrees_with_the_validator()
    {
        var d = Definition("{x} * {const.k} * {unit." + ModalityAttribute() + "}");
        var column = Editor(d).Tables[0].Columns[1];
        Assert.Equal(string.Empty, column.FormulaProblemText);
        Assert.False(ValidatorFlagsFormulas(d));
        Assert.Contains("k", column.FormulaContext!.ConstantIds);

        var broken = Definition("{x} * {const.nope}");
        Assert.StartsWith("F201", Editor(broken).Tables[0].Columns[1].FormulaProblemText);
        Assert.True(ValidatorFlagsFormulas(broken));
    }

    [Fact]
    public void A_cell_formula_using_a_unit_attribute_and_a_constant_shows_no_error_and_agrees_with_the_validator()
    {
        var d = Definition("{x} * 2", "{const.k} * {unit." + ModalityAttribute() + "}");
        var cell = Editor(d).Cells[0];
        Assert.Equal(string.Empty, cell.FormulaProblemText);
        Assert.False(ValidatorFlagsFormulas(d));
    }

    [Fact]
    public void Typing_a_broken_column_formula_shows_the_error_and_fixing_it_clears_it()
    {
        var d = Definition("{x} * 2");
        var column = Editor(d).Tables[0].Columns[1];
        var raised = Raised(column);
        column.Formula = "{x} * {nope}";
        Assert.Contains(nameof(PageColumnEditorViewModel.FormulaProblemText), raised);
        Assert.NotEqual(string.Empty, column.FormulaProblemText);
        raised.Clear();
        column.Formula = "{x} * 3";
        Assert.Contains(nameof(PageColumnEditorViewModel.FormulaProblemText), raised);
        Assert.Equal(string.Empty, column.FormulaProblemText);
    }

    [Fact]
    public void Set_formula_on_the_table_refreshes_the_column_formula_and_its_error_text()
    {
        var d = Definition("{x} * 2");
        var table = Editor(d).Tables[0];
        var column = table.Columns[1];
        var raised = Raised(column);
        Assert.True(table.SetFormula("y", "{x} * {nope}"));
        Assert.Contains(nameof(PageColumnEditorViewModel.FormulaProblemText), raised);
        Assert.Contains(nameof(PageColumnEditorViewModel.Formula), raised);
        Assert.NotEqual(string.Empty, column.FormulaProblemText);
        raised.Clear();
        Assert.True(table.SetFormula("y", "{x} * {const.k}"));
        Assert.Contains(nameof(PageColumnEditorViewModel.FormulaProblemText), raised);
        Assert.Equal(string.Empty, column.FormulaProblemText);
    }

    [Fact]
    public void Adding_the_constant_after_the_editor_opened_clears_the_error()
    {
        var d = Definition("{x} * {const.k}", "{const.k} + 1", withConstant: false);
        var editor = Editor(d);
        var column = editor.Tables[0].Columns[1];
        Assert.StartsWith("F201", column.FormulaProblemText);
        Assert.StartsWith("F201", editor.Cells[0].FormulaProblemText);
        d.Constants.Add(new SuiteConstant { Id = "k", Value = 2 });
        Assert.Equal(string.Empty, column.FormulaProblemText);
        Assert.Equal(string.Empty, editor.Cells[0].FormulaProblemText);
    }

    [Fact]
    public void The_context_is_built_once_and_rebuilt_after_an_edit()
    {
        var d = Definition("{x} * 2");
        var editor = Editor(d);
        var column = editor.Tables[0].Columns[1];
        var first = column.FormulaContext;
        Assert.Same(first, column.FormulaContext);
        editor.Tables[0].AddColumn(PageColumn.Reading);
        Assert.NotSame(first, column.FormulaContext);
    }

    [Fact]
    public void The_test_editor_and_the_input_pages_card_pass_the_suite_modality_to_the_page_editor()
    {
        using var db = TestDatabase.Create();
        var formula = "{x} * {unit." + ModalityAttribute() + "}";
        var owned = Definition(formula);
        owned.Pages[0].Test = "a";
        using var test = new TestEditorViewModel(owned.Tests[0], () => { }, context: new TestEditorContext { Definition = owned, Modality = Modality });
        Assert.Equal(string.Empty, test.OwnedPage!.Tables[0].Columns[1].FormulaProblemText);

        var shared = Definition(formula);
        var card = new InputPagesCardViewModel(new SuitePageScope(shared), shared, null, Modality) { CountPageResults = _ => (0, 0) };
        card.SelectedPage = card.Pages.First(p => p.Page.Id == "p");
        card.OpenCommand.Execute(null);
        Assert.Equal(string.Empty, card.Editor!.Tables[0].Columns[1].FormulaProblemText);
    }
}
