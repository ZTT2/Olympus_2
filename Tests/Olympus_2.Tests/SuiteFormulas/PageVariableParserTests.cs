using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Tests.SuiteFormulas;
public class PageVariableParserTests
{
    [Theory] [InlineData("data.p.c","p.c",null)] [InlineData("data.p.t.x","p.t.x",null)] [InlineData("data.p.t.x.3","p.t.x","3")] [InlineData("data.p.t.rows","p.t","rows")] [InlineData("data.p.t.r2","p.t","r2")] [InlineData("data.p.t.r2.mean","p.t.r2","mean")] [InlineData("data.Kvp_Run.exposures.kvp.1","Kvp_Run.exposures.kvp","1")]
    public void Data_variable_parses_in_every_form_of_3_1(string raw,string name,string? property)
    {
        var parsed = FormulaParser.Parse("{"+raw+"}"); Assert.True(parsed.Ok); var v = Assert.IsType<VariableExpr>(parsed.Root); Assert.Equal(VariableKind.Data,v.Kind); Assert.Equal(name,v.Name); Assert.Equal(property,v.Property); Assert.Equal(raw,v.Raw);
    }
    [Fact] public void Two_part_data_stays_an_input_property() => Assert.Equal(VariableKind.Input,Assert.IsType<VariableExpr>(FormulaParser.Parse("{data.x}").Root).Kind);
    [Fact] public void Row_variable_needs_the_row_flag()
    {
        Assert.Equal(VariableKind.Input,Assert.IsType<VariableExpr>(FormulaParser.Parse("{row.mean}").Root).Kind); Assert.Equal(VariableKind.Row,Assert.IsType<VariableExpr>(FormulaParser.Parse("{row.mean}",rowVariables:true).Root).Kind);
    }
    [Fact] public void A_three_part_non_data_path_is_still_unknown() => Assert.Equal(VariableKind.Unknown,Assert.IsType<VariableExpr>(FormulaParser.Parse("{a.b.c}").Root).Kind);
    [Fact] public void Data_cell_index_must_be_a_whole_number() => Assert.False(FormulaParser.Parse("{data.p.t.x.-1}").Ok);
}
