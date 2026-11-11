using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class PageCompletionTests
{
    private static ValidationContext C(FormulaPart part = FormulaPart.Formula) => new(part,"a",Array.Empty<string>(),Array.Empty<string>(),new Dictionary<string,bool>()) { Pages = PageContext.From(new[] { new SuitePage { Id = "p",Tables = { new() { Id = "t",Columns = { new() { Id = "reading" },new() { Id = "calc",Kind = PageColumn.Calculated,Formula = "1" },new() { Id = "choice",Kind = PageColumn.Choice },new() { Id = "text",Kind = PageColumn.Text },new() { Id = "yesno",Kind = PageColumn.Calculated,Formula = "1 = 2" } } } },Cells = { new() { Id = "cell" } } } }) };
    private static string[] Labels(string text,FormulaPart part = FormulaPart.Formula) => FormulaEditorModel.Completions(text,text.Length,C(part)).Select(c => c.Label).ToArray();
    [Fact] public void Completion_after_data_lists_the_pages() => Assert.Equal(new[] { "p" },Labels("{data."));
    [Fact] public void Completion_lists_tables_and_page_cells_of_a_page() => Assert.Equal(new[] { "t","cell" },Labels("{data.p."));
    [Fact] public void Completion_lists_reading_calculated_and_choice_columns_but_never_text_or_yes_no() => Assert.Equal(new[] { "reading","calc","choice","rows","r1" },Labels("{data.p.t."));
    [Fact] public void Completion_after_row_lists_the_statistics_only_in_a_calculated_column()
    {
        Assert.Contains("mean",Labels("{row.",FormulaPart.PageColumn)); Assert.Empty(Labels("{row.")); Assert.Empty(Labels("{data.p.t.reading."));
    }
    [Fact] public void Completion_is_empty_when_the_suite_has_no_pages()
    {
        var c = new ValidationContext(FormulaPart.Formula,"a",Array.Empty<string>(),Array.Empty<string>(),new Dictionary<string,bool>()); Assert.Empty(FormulaEditorModel.Completions("{data.",6,c));
    }

    [Fact] public void Data_variables_are_highlighted_as_inputs()
    {
        var runs = FormulaEditorModel.Highlight("mean({data.p.t.reading})",C()); Assert.Contains(runs,r => r.Class == HighlightClass.Input);
    }
    [Fact] public void Applies_completion_offers_only_choice_columns() => Assert.Equal(new[] { "choice" },Labels("{data.p.t.",FormulaPart.Applies));
    [Fact] public void A_calculated_column_offers_its_own_columns()
    {
        var pages = C().Pages; var c = new ValidationContext(FormulaPart.PageColumn,"a",Array.Empty<string>(),Array.Empty<string>(),new Dictionary<string,bool>()) { Pages = pages,Table = pages["p"].Tables["t"] };
        var labels = FormulaEditorModel.Completions("{",1,c).Select(x => x.Label).ToList(); Assert.Contains("reading",labels); Assert.Contains("choice",labels); Assert.DoesNotContain("text",labels); Assert.DoesNotContain("yesno",labels); Assert.DoesNotContain("test.",labels);
    }
}
