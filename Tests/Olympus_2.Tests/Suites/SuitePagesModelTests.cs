using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;
namespace Olympus_2.Tests.Suites;

public class SuitePagesModelTests
{
    [Fact] public void A_new_definition_has_no_pages() => Assert.Empty(new SuiteDefinition().Pages);
    [Fact] public void The_current_schema_version_is_4() => Assert.Equal(4, SuiteDefinition.CurrentSchemaVersion);
    [Fact] public void A_definition_with_pages_survives_a_ToJson_FromJson_round_trip()
    {
        var d = new SuiteDefinition { Pages = { new SuitePage { Id = "p", Name = "Page", Cells = { new PageCell { Id = "x", Demo = 2 } } } } };
        Assert.Equal(d.ToJson(), SuiteDefinition.FromJson(d.ToJson()).ToJson());
    }
    [Fact] public void A_page_column_keeps_choice_items_and_defaults_in_a_round_trip()
    {
        var d = new SuiteDefinition { Pages = { new SuitePage { Id = "p", Tables = { new PageTable { Id = "t", Columns = { new PageColumn { Id = "c", Kind = PageColumn.Choice, Items = new() { "None", "Al" }, Defaults = new() { JsonValue.Create("None"), null } } } } } } } };
        var c = SuiteDefinition.FromJson(d.ToJson()).Pages[0].Tables[0].Columns[0];
        Assert.Equal(new[] { "None", "Al" }, c.Items);
        Assert.Equal("None", c.Defaults![0]!.GetValue<string>());
        Assert.Null(c.Defaults[1]);
    }
}
