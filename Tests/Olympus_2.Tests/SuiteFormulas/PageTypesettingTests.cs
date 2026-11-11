using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class PageTypesettingTests
{
    private sealed class Symbols : IFormulaSymbols
    {
        public string? SymbolFor(ReferencePath path) => path.Id == "p.t.x" ? "V" : null;
        public string? ValueTextFor(ReferencePath path) => null;
    }
    [Fact] public void A_page_column_variable_prints_its_symbol() => Assert.Equal("V",Assert.IsType<MathText>(FormulaTypesetter.TypesetOrRaw("{data.p.t.x}",new Symbols())).Text);
    [Fact] public void A_cell_index_prints_a_subscript()
    {
        var node = Assert.IsType<MathScripts>(FormulaTypesetter.TypesetOrRaw("{data.p.t.x.3}",new Symbols())); Assert.Equal("3",Assert.IsType<MathText>(node.Sub).Text);
    }
    [Fact] public void Row_mean_prints_an_overline() => Assert.IsType<MathOverline>(FormulaTypesetter.TypesetOrRaw("{row.mean}"));
    [Fact] public void Row_sd_prints_sigma_with_the_column_symbol() => Assert.Equal("σ",Assert.IsType<MathText>(Assert.IsType<MathScripts>(FormulaTypesetter.TypesetOrRaw("{data.p.t.r1.sd}")).Base).Text);
    [Fact] public void An_unknown_page_item_prints_its_id_upright()
    {
        var node = Assert.IsType<MathText>(FormulaTypesetter.TypesetOrRaw("{data.p.t.unknown}")); Assert.Equal("unknown",node.Text); Assert.Equal(MathStyle.Upright,node.Style);
    }
}
