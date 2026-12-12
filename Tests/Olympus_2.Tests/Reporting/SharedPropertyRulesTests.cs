using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// WP-34a (A06-03): the layout editor and the template validator use one set of property and placement rules, so a value
/// or a placement one refuses the other reports, with the same sentence (the validator puts <c>type.property: </c> in front
/// and leaves out the full stop, as its other messages do).
/// </summary>
public class SharedPropertyRulesTests
{
    private static ReportBlock Block(string type, string id)
    {
        var block = new ReportBlock { Type = type, Id = id };
        if (type == "columns")
        {
            block.Props["widths"] = new JsonArray(1, 1);
            block.Children = new List<List<ReportBlock>> { new(), new() };
        }
        return block;
    }

    public static TheoryData<string, string, string> RefusedValues => new()
    {
        { "heading", "level", "4" },
        { "heading", "level", "1.5" },
        { "text", "size", "40" },
        { "chart", "height", "10" },
        { "summaryTable", "filter", "\"some\"" },
        { "summaryTable", "filter", "2" },
        { "summaryTable", "columns", "[\"number\",\"prev\"]" },
        { "columns", "widths", "[1]" },
        { "columns", "widths", "[1,0]" },
        { "text", "text", "5" },
        { "text", "align", "\"middle\"" },
        { "resultBadge", "showCounts", "\"yes\"" },
        { "infoPanel", "rows", "[{\"label\":1}]" },
        { "image", "image", "3" },
        { "formula", "testId", "3" },
        { "signature", "lines", "\"Date\"" }
    };

    [Theory]
    [MemberData(nameof(RefusedValues))]
    public void The_editor_and_the_validator_refuse_the_same_value_with_the_same_sentence(string type, string property, string json)
    {
        var block = Block(type, "b1");
        var layout = new ReportLayout { Body = { block } };

        var edit = LayoutEditor.SetProp(layout, "b1", property, JsonNode.Parse(json));
        Assert.False(edit.Ok);

        block.Props[property] = JsonNode.Parse(json);
        var problems = TemplateValidator.Validate(layout, "base", null).Where(p => p.Code == "R607").ToList();
        var problem = Assert.Single(problems);
        Assert.Equal($"{type}.{property}: {edit.Problem!.TrimEnd('.')}", problem.Message);
    }

    public static TheoryData<string, string, string> AcceptedValues => new()
    {
        { "heading", "level", "3" },
        { "text", "size", "6" },
        { "chart", "height", "40" },
        { "summaryTable", "filter", "\"failed\"" },
        { "summaryTable", "columns", "[\"number\",\"notes\"]" },
        { "columns", "widths", "[1,2]" },
        { "text", "text", "\"Hello\"" },
        { "resultBadge", "showCounts", "true" },
        { "infoPanel", "rows", "[{\"label\":\"Room\",\"value\":\"{unit.room}\"}]" },
        { "formula", "testId", "\"hvl\"" },
        { "readings", "sections", "[\"Dose\"]" },
        { "signature", "lines", "[\"Date\"]" }
    };

    [Theory]
    [MemberData(nameof(AcceptedValues))]
    public void The_editor_and_the_validator_accept_the_same_value(string type, string property, string json)
    {
        var layout = new ReportLayout { Body = { Block(type, "b1") } };
        var edit = LayoutEditor.SetProp(layout, "b1", property, JsonNode.Parse(json));
        Assert.True(edit.Ok, edit.Problem);
        Assert.DoesNotContain(TemplateValidator.Validate(edit.Layout, "base", null), p => p.Code == "R607");
    }

    [Fact]
    public void The_editor_and_the_validator_refuse_a_header_placement_with_the_same_sentence()
    {
        var edit = LayoutEditor.Insert(new ReportLayout(), "infoPanel", new BlockTarget(BlockTarget.Header, null, 0, 0));
        Assert.Equal("An info panel block can't be placed in the header.", edit.Problem);

        var layout = new ReportLayout { Header = { Block("infoPanel", "b1") } };
        var problem = Assert.Single(TemplateValidator.Validate(layout, "base", null), p => p.Code == "R604");
        Assert.Equal("An info panel block can't be placed in the header", problem.Message);
    }

    [Fact]
    public void The_editor_and_the_validator_refuse_a_column_placement_with_the_same_sentence()
    {
        var layout = new ReportLayout { Body = { Block("columns", "b1") } };
        var edit = LayoutEditor.Insert(layout, "pageBreak", new BlockTarget(BlockTarget.Body, "b1", 0, 0));
        Assert.Equal("A page break block can't be placed in a column.", edit.Problem);

        layout.Body[0].Children![0].Add(Block("pageBreak", "b2"));
        var problem = Assert.Single(TemplateValidator.Validate(layout, "base", null), p => p.Code == "R604");
        Assert.Equal("A page break block can't be placed in a column", problem.Message);
    }

    [Fact]
    public void The_page_and_style_table_holds_the_limits_the_editor_and_the_validator_use()
    {
        Assert.Equal(new[] { "size", "orientation", "margins", "font", "baseSize", "draftWatermark", "internalWatermark", "bookmarks", "archivePdf", "accent", "tableStripe", "nearLimitPercent" },
            PropertyRules.PageSettings.Concat(PropertyRules.StyleSettings).Select(p => p.Name));
        var margins = PropertyRules.PageSettings.Single(p => p.Name == "margins");
        var baseSize = PropertyRules.PageSettings.Single(p => p.Name == "baseSize");
        Assert.Equal((LayoutEditor.MinMargins, LayoutEditor.MaxMargins), (margins.Min!.Value, margins.Max!.Value));
        Assert.Equal((LayoutEditor.MinBaseSize, LayoutEditor.MaxBaseSize), (baseSize.Min!.Value, baseSize.Max!.Value));
        Assert.Equal(LayoutEditor.PageSizes, PropertyRules.PageSettings.Single(p => p.Name == "size").Choices);
        Assert.Equal(LayoutEditor.PageOrientations, PropertyRules.PageSettings.Single(p => p.Name == "orientation").Choices);
    }

    /// <summary>The reader keeps its looser rule for stored versions: a value only the shared rule refuses still reads (A06-03, WP-34a).</summary>
    [Fact]
    public void The_reader_still_reads_values_only_the_shared_rule_refuses()
    {
        const string json = """
            {"body":[
              {"type":"summaryTable","id":"b1","props":{"filter":"some","columns":["number","prev"]}},
              {"type":"heading","id":"b2","props":{"level":9}},
              {"type":"columns","id":"b3","props":{"widths":[1,2,3,4]},"children":[[],[]]}
            ]}
            """;
        var read = LayoutJson.Read(json);
        Assert.Empty(read.Errors);
        Assert.NotNull(read.Layout);
        Assert.Equal(4, TemplateValidator.Validate(read.Layout!, "base", null).Count(p => p.Code == "R607"));
    }
}
