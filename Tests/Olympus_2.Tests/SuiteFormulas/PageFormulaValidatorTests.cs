using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class PageFormulaValidatorTests
{
    internal static SuitePage Page() => new() { Id = "p",Tables = { new() { Id = "t",Rows = new() { Labels = new() { "A","B" } },Columns = { new() { Id = "x" },new() { Id = "y" },new() { Id = "pick",Label = "Filter",Kind = PageColumn.Choice,Items = new() { "None","Al" } },new() { Id = "note",Label = "Notes",Kind = PageColumn.Text },new() { Id = "flag",Label = "Matches",Kind = PageColumn.Calculated,Formula = "{pick} = \"None\"" } } } },Cells = { new() { Id = "temp" } } };
    internal static ValidationContext Context(FormulaPart part = FormulaPart.Formula,SuitePage? page = null)
    {
        var pages = PageContext.From(new[] { page ?? Page() }); return new(part,"a",new[] { "x","data" },Array.Empty<string>(),new Dictionary<string,bool> { ["b"] = false }) { Pages = pages,Table = part == FormulaPart.PageColumn ? pages["p"].Tables["t"] : null };
    }
    [Theory] [InlineData("{data.missing.c}","F218")] [InlineData("mean({data.p.absent.x})","F218")] [InlineData("{data.p.t.unknown.1}","F218")] [InlineData("{data.p.t.r1.wrong}","F218")]
    [InlineData("{data.p.t.x.3}","F219")] [InlineData("{row.mean}","F220")]
    [InlineData("{data.p.t.note.1}","F223")] [InlineData("{data.p.t.pick.1}+1","F223")] [InlineData("mean({data.p.t.pick})","F223")] [InlineData("{data.p.t.pick.1}<2","F223")]
    [InlineData("cases(1 \"if\" {data.p.t.pick.1} = \"Cu\", 2 \"otherwise\")","F224")] [InlineData("cases(1 \"if\" {data.p.t.pick.1} = 5, 2 \"otherwise\")","F224")]
    [InlineData("{data.p.t.flag.1}+1","F227")] [InlineData("count({data.p.t.flag})","F227")]
    public void Page_formula_codes_name_the_invalid_use(string formula,string code)
    {
        var check = FormulaValidator.Validate(formula,Context()); Assert.Contains(check.Errors,e => e.Code == code); Assert.DoesNotContain(check.Errors,e => e.Code == "F212");
    }
    [Theory] [InlineData("{x}")] [InlineData("{test.b.result}")] [InlineData("{result}")]
    public void F222_input_test_or_result_in_a_page_formula(string formula) => Assert.Contains(FormulaValidator.Validate(formula,Context(FormulaPart.PageCell)).Errors,e => e.Code == "F222");
    [Fact] public void F221_owned_page_read_by_another_test()
    {
        var p = Page(); p.Test = "b"; Assert.Contains(FormulaValidator.Validate("{data.p.temp}",Context(page:p)).Errors,e => e.Code == "F221");
    }
    [Fact] public void F225_applies_over_a_reading_cell() => Assert.Contains(FormulaValidator.Validate("{data.p.temp} = 1",Context(FormulaPart.Applies)).Errors,e => e.Code == "F225");
    [Fact] public void F226_bare_n() => Assert.Contains(FormulaValidator.Validate("n",Context(FormulaPart.PageColumn)).Errors,e => e.Code == "F226");
    [Fact] public void A_comparison_as_a_whole_column_formula_is_accepted() => Assert.True(FormulaValidator.Validate("{pick} = \"None\"",Context(FormulaPart.PageColumn)).Ok);
    [Fact] public void Choice_in_cases_is_accepted() => Assert.True(FormulaValidator.Validate("cases(1 \"if\" {data.p.t.pick.1} = \"None\", 2 \"otherwise\")",Context()).Ok);
    [Fact] public void Applies_choice_comparison_is_accepted() => Assert.True(FormulaValidator.Validate("{data.p.t.pick.1} = \"None\"",Context(FormulaPart.Applies)).Ok);
    [Fact] public void Cycle_through_two_columns_is_F209()
    {
        var p = Page(); p.Tables[0].Columns.Add(new() { Id = "a",Kind = PageColumn.Calculated,Formula = "{b}" }); p.Tables[0].Columns.Add(new() { Id = "b",Kind = PageColumn.Calculated,Formula = "{a}" }); Assert.Contains(FormulaValidator.ValidatePages(new[] { p },Array.Empty<SuiteConstant>()),p => p.Error.Code == "F209");
    }
    [Fact] public void data_as_an_input_id_in_a_suite_without_pages_still_works()
    {
        var c = new ValidationContext(FormulaPart.Formula,"a",new[] { "data" },Array.Empty<string>(),new Dictionary<string,bool>()); Assert.True(FormulaValidator.Validate("{data}",c).Ok);
    }
    [Fact] public void A_valid_index_and_row_statistic_are_accepted()
    {
        Assert.True(FormulaValidator.Validate("{data.p.t.x.2}",Context()).Ok); Assert.True(FormulaValidator.Validate("{data.p.t.r1.mean}",Context()).Ok); Assert.True(FormulaValidator.Validate("{row.mean}",Context(FormulaPart.PageColumn)).Ok);
    }

    [Fact] public void An_oversized_row_index_is_F219() => Assert.Contains(FormulaValidator.Validate("{data.p.t.r2147483648.mean}",Context()).Errors,e => e.Code == "F219");
    [Fact] public void Only_equality_or_inequality_can_form_a_yes_no_column()
    {
        Assert.Contains(FormulaValidator.Validate("1 < 2",Context(FormulaPart.PageColumn)).Errors,e => e.Code == "F205");
        Assert.True(FormulaValidator.Validate("(1 = 2)",Context(FormulaPart.PageColumn)).Ok);
    }

    [Fact] public void Ownership_uses_the_same_case_rule_as_suite_resolution()
    {
        var p = Page(); p.Test = "A"; Assert.True(FormulaValidator.Validate("{data.p.temp}",Context(page:p)).Ok);
    }
}
