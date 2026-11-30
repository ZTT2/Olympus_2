using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>Tests of the layout JSON reader and writer and the template validator (R601 to R607, W651); in memory.</summary>
public class TemplateValidatorTests
{
    private static ReportBlock B(string type, string id, string? propsJson = null, string? when = null) =>
        new() { Type = type, Id = id, When = when, Props = string.IsNullOrWhiteSpace(propsJson) ? new JsonObject() : JsonNode.Parse(propsJson)!.AsObject() };

    private static ReportBlock Columns(string id, string widthsJson, params List<ReportBlock>[] columns)
    {
        var block = B("columns", id, "{\"widths\":" + widthsJson + "}");
        block.Children = columns.ToList();
        return block;
    }

    private static ReportLayout Layout(params ReportBlock[] body) => new() { Body = body.ToList() };

    private static IReadOnlyList<TemplateProblem> Validate(ReportLayout layout, string scope = "base", ResolvedSuite? suite = null, TemplateChecks? checks = null) =>
        TemplateValidator.Validate(layout, scope, suite, checks);

    private static ResolvedSuite SuiteWith(string id, string section) => new()
    {
        Scope = "CT annual survey v3",
        Tests = new[] { new ResolvedTest(new SuiteTest { Id = id, Name = id, Section = section }, ResolvedOrigin.Base) }
    };

    private static ReportLayout ValidLayout()
    {
        var layout = new ReportLayout();
        layout.Header.Add(B("text", "b1", "{\"text\":\"{site.name} \\u00b7 {unit.modality}[[ \\u00b7 Room {unit.room}]]\"}"));
        layout.Header.Add(B("rule", "b2"));
        layout.Body.Add(B("heading", "b3", "{\"text\":\"Results\",\"level\":2}"));
        layout.Body.Add(B("summaryTable", "b4", "{\"columns\":[\"number\",\"test\",\"result\"],\"filter\":\"all\"}"));
        layout.Body.Add(B("readings", "b5"));
        layout.Body.Add(B("signature", "b6", "{\"lines\":[\"Medical physicist[[: {session.physicist}]]\",\"Date\"]}"));
        layout.Body.Add(B("pageBreak", "b7"));
        layout.Body.Add(Columns("b8", "[1,2]", new List<ReportBlock> { B("text", "b9", "{\"text\":\"{unit.make}\"}") }, new List<ReportBlock> { B("spacer", "b10") }));
        layout.Footer.Add(B("text", "b11", "{\"text\":\"Page {page.number} of {page.count}\"}"));
        return layout;
    }

    private static TemplateProblem Single(IReadOnlyList<TemplateProblem> problems, string code)
    {
        var found = problems.Where(p => p.Code == code).ToList();
        Assert.True(found.Count == 1, $"Expected one {code}, found {found.Count}: " + string.Join(" | ", problems.Select(p => p.Code + " " + p.Message)));
        return found[0];
    }

    // ---- validator ----

    [Fact]
    public void ValidCatalogueLayout_HasNoProblems()
    {
        var problems = Validate(ValidLayout(), "base", null, new TemplateChecks(_ => true, _ => true));
        Assert.True(problems.Count == 0, string.Join(" | ", problems.Select(p => p.Code + " " + p.Message)));
    }

    [Fact]
    public void R601_UnknownType()
    {
        var p = Single(Validate(Layout(B("summryTable", "b1"))), "R601");
        Assert.Equal("Unknown block type 'summryTable'", p.Message);
        Assert.Equal("error", p.Severity);
        Assert.Equal("b1", p.BlockId);
    }

    [Fact]
    public void R602_UnknownToken_WithSuggestion()
    {
        var p = Single(Validate(Layout(B("text", "b1", "{\"text\":\"Serial {unit.serial_no}\"}"))), "R602");
        Assert.Equal("Unknown token {unit.serial_no} — did you mean {unit.serial}?", p.Message);
    }

    [Fact]
    public void R602_UnknownToken_WithoutSuggestion()
    {
        var p = Single(Validate(Layout(B("text", "b1", "{\"text\":\"{completely.different.thing.xyz}\"}"))), "R602");
        Assert.Equal("Unknown token {completely.different.thing.xyz}", p.Message);
    }

    [Fact]
    public void R602_TokenInSignatureLines()
    {
        var p = Single(Validate(Layout(B("signature", "b1", "{\"lines\":[\"Date\",\"By {session.physicst}\"]}"))), "R602");
        Assert.Contains("{session.physicst}", p.Message);
        Assert.Contains("did you mean {session.physicist}?", p.Message);
    }

    [Fact]
    public void R602_TokenInInfoPanelRowValue()
    {
        var json = "{\"title\":\"Equipment\",\"rows\":[{\"label\":\"Make\",\"value\":\"{unit.make}\"},{\"label\":\"Serial\",\"value\":\"{unit.serial_no}\"}]}";
        var p = Single(Validate(Layout(B("infoPanel", "b1", json))), "R602");
        Assert.Contains("{unit.serial_no}", p.Message);
    }

    [Fact]
    public void R602_TokenInAColumn_IsFound()
    {
        var layout = Layout(Columns("b1", "[1,1]", new List<ReportBlock> { B("text", "b2", "{\"text\":\"{nope}\"}") }, new List<ReportBlock>()));
        Assert.Equal("b2", Single(Validate(layout), "R602").BlockId);
    }

    [Fact]
    public void R603_ScopeAny_NamingATest_IsAnError()
    {
        var p = Single(Validate(Layout(B("formula", "b1", "{\"testId\":\"hvl\"}")), "Any"), "R603");
        Assert.Equal("A template whose scope is Any can't name test 'hvl'", p.Message);
        Assert.Equal("error", p.Severity);
    }

    [Fact]
    public void R603_ScopeAny_NamingASection_IsAnError()
    {
        var p = Single(Validate(Layout(B("summaryTable", "b1", "{\"filter\":\"section\",\"section\":\"Tube\"}")), "Any"), "R603");
        Assert.Contains("can't name section 'Tube'", p.Message);
        Assert.Equal("error", p.Severity);
    }

    [Fact]
    public void R603_ScopeAny_NamingNothing_IsFine()
    {
        Assert.Empty(Validate(Layout(B("formula", "b1"), B("summaryTable", "b2")), "Any"));
    }

    [Fact]
    public void R603_SuiteLacksTest_IsAWarning()
    {
        var p = Single(Validate(Layout(B("formula", "b14", "{\"testId\":\"hvl\"}")), "base", SuiteWith("kvp", "Tube")), "R603");
        Assert.Equal("Block b14 names test 'hvl', which CT annual survey v3 doesn't have", p.Message);
        Assert.Equal("warning", p.Severity);
    }

    [Fact]
    public void R603_SuiteLacksTest_IsAnErrorWhenTheCheckSaysSo()
    {
        var p = Single(Validate(Layout(B("formula", "b14", "{\"testId\":\"hvl\"}")), "base", SuiteWith("kvp", "Tube"),
            new TemplateChecks(SuiteReferencesAreErrors: true)), "R603");
        Assert.Equal("error", p.Severity);
    }

    [Fact]
    public void R603_SuiteHasTest_AndSection_NoProblem()
    {
        var layout = Layout(B("formula", "b1", "{\"testId\":\"KVP\"}"), B("readings", "b2", "{\"sections\":[\"tube\"]}"));
        Assert.Empty(Validate(layout, "base", SuiteWith("kvp", "Tube")));
    }

    [Fact]
    public void R603_SuiteLacksSection_IsAWarning()
    {
        var p = Single(Validate(Layout(B("readings", "b2", "{\"sections\":[\"Tube\",\"Table\"]}")), "base", SuiteWith("kvp", "Tube")), "R603");
        Assert.Contains("section 'Table'", p.Message);
        Assert.Equal("warning", p.Severity);
    }

    [Fact]
    public void R603_NoSuite_NoCheck()
    {
        Assert.Empty(Validate(Layout(B("formula", "b1", "{\"testId\":\"hvl\"}")), "base", null));
    }

    [Fact]
    public void R604_PageBreakInHeader()
    {
        var layout = new ReportLayout();
        layout.Header.Add(B("pageBreak", "b1"));
        var p = Single(Validate(layout), "R604");
        Assert.Equal("A page break block can't be placed in the header", p.Message);   // WP-34a: the editor's wording, with the right article
    }

    [Fact]
    public void R604_BodyOnlyBlockInFooter()
    {
        var layout = new ReportLayout();
        layout.Footer.Add(B("summaryTable", "b1"));
        Assert.Contains("can't be placed in the footer", Single(Validate(layout), "R604").Message);
    }

    [Fact]
    public void R604_PageBreakInAColumn()
    {
        var layout = Layout(Columns("b1", "[1,1]", new List<ReportBlock> { B("pageBreak", "b2") }, new List<ReportBlock>()));
        var p = Single(Validate(layout), "R604");
        Assert.Equal("b2", p.BlockId);
        Assert.Contains("can't be placed in a column", p.Message);
    }

    [Fact]
    public void R604_ColumnsInColumnsIsAllowed()
    {
        var inner = Columns("b2", "[1,1]", new List<ReportBlock>(), new List<ReportBlock>());
        var layout = Layout(Columns("b1", "[1,1]", new List<ReportBlock> { inner }, new List<ReportBlock>()));
        Assert.Empty(Validate(layout));
    }

    [Fact]
    public void R604_ColumnsInColumnsInColumns()
    {
        var innermost = Columns("b3", "[1,1]", new List<ReportBlock>(), new List<ReportBlock>());
        var inner = Columns("b2", "[1,1]", new List<ReportBlock> { innermost }, new List<ReportBlock>());
        var layout = Layout(Columns("b1", "[1,1]", new List<ReportBlock> { inner }, new List<ReportBlock>()));
        var p = Single(Validate(layout), "R604");
        Assert.Equal("b3", p.BlockId);
    }

    [Fact]
    public void R604_OneColumnOrFourColumns()
    {
        var one = Columns("b1", "[1,1]", new List<ReportBlock>());
        var four = Columns("b2", "[1,1]", new List<ReportBlock>(), new List<ReportBlock>(), new List<ReportBlock>(), new List<ReportBlock>());
        var problems = Validate(Layout(one, four)).Where(p => p.Code == "R604").ToList();
        Assert.Equal(2, problems.Count);
    }

    [Fact]
    public void R604_ColumnsWithNoChildren()
    {
        var block = B("columns", "b1");
        Assert.Single(Validate(Layout(block)), p => p.Code == "R604");
    }

    [Fact]
    public void R604_WidthsCountDiffersFromChildren()
    {
        var layout = Layout(Columns("b1", "[1,1,1]", new List<ReportBlock>(), new List<ReportBlock>()));
        Assert.Contains("widths", Single(Validate(layout), "R604").Message);
    }

    [Fact]
    public void R604_ChildrenOnAnotherType()
    {
        var block = B("text", "b1");
        block.Children = new List<List<ReportBlock>> { new(), new() };
        Assert.Contains("only a columns block", Single(Validate(Layout(block)), "R604").Message);
    }

    [Fact]
    public void R605_InvalidWhen()
    {
        var p = Single(Validate(Layout(B("notes", "b9", when: "{session.fails} > 0"))), "R605");
        Assert.StartsWith("Condition of block b9: ", p.Message);
    }

    [Fact]
    public void R605_ValidWhen_NoProblem()
    {
        Assert.Empty(Validate(Layout(B("notes", "b9", when: "{session.overall} = \"Fail\""))));
    }

    [Fact]
    public void R606_MissingPicture()
    {
        var layout = Layout(B("image", "b3", "{\"image\":\"logo.png\"}"));
        var p = Single(Validate(layout, checks: new TemplateChecks(ImageExists: _ => false)), "R606");
        Assert.Equal("Block b3 names a picture that is missing", p.Message);
        Assert.Empty(Validate(layout, checks: new TemplateChecks(ImageExists: _ => true)));
    }

    [Fact]
    public void R606_NoImageCheck_NoProblem()
    {
        Assert.Empty(Validate(Layout(B("image", "b3", "{\"image\":\"logo.png\"}"))));
    }

    [Fact]
    public void R607_OrderedChoiceNotAColumn()
    {
        var p = Single(Validate(Layout(B("summaryTable", "b1", "{\"columns\":[\"number\",\"prev\"]}"))), "R607");
        Assert.Equal("summaryTable.columns: 'prev' is not a choice for Columns", p.Message);   // WP-34a: the shared rule's sentence
    }

    [Fact]
    public void R607_ChoiceNotInChoices()
    {
        var p = Single(Validate(Layout(B("summaryTable", "b1", "{\"filter\":\"some\"}"))), "R607");
        Assert.Equal("summaryTable.filter: 'some' is not a choice for Filter", p.Message);   // WP-34a: the shared rule's sentence
    }

    [Theory]
    [InlineData("{\"level\":4}", false)]
    [InlineData("{\"level\":0}", false)]
    [InlineData("{\"level\":1}", true)]
    [InlineData("{\"level\":3}", true)]
    public void R607_NumberRange(string propsJson, bool valid)
    {
        var problems = Validate(Layout(B("heading", "b1", propsJson)));
        Assert.Equal(valid ? 0 : 1, problems.Count(p => p.Code == "R607"));
    }

    [Theory]
    [InlineData(17.9, false)]
    [InlineData(18.0, true)]
    [InlineData(72.0, true)]
    [InlineData(72.1, false)]
    public void R607_PageMargins(double margins, bool valid)
    {
        var layout = new ReportLayout { Page = { Margins = margins } };
        Assert.Equal(valid ? 0 : 1, Validate(layout).Count(p => p.Code == "R607"));
    }

    [Theory]
    [InlineData(7.9, false)]
    [InlineData(8.0, true)]
    [InlineData(12.0, true)]
    [InlineData(12.5, false)]
    public void R607_PageBaseSize(double size, bool valid)
    {
        var layout = new ReportLayout { Page = { BaseSize = size } };
        Assert.Equal(valid ? 0 : 1, Validate(layout).Count(p => p.Code == "R607"));
    }

    [Fact]
    public void R607_PageSizeAndOrientation()
    {
        var layout = new ReportLayout { Page = { Size = "Legal", Orientation = "sideways" } };
        var messages = Validate(layout).Where(p => p.Code == "R607").Select(p => p.Message).ToList();
        Assert.Contains(messages, m => m.StartsWith("page.size: 'Legal'"));
        Assert.Contains(messages, m => m.StartsWith("page.orientation: 'sideways'"));
        Assert.Empty(Validate(new ReportLayout { Page = { Size = "A4", Orientation = "landscape" } }));
    }

    [Theory]
    [InlineData("[1]", false)]
    [InlineData("[1,2,3,4]", false)]
    [InlineData("[1,0]", false)]
    [InlineData("[1,-1]", false)]
    [InlineData("[1,2]", true)]
    [InlineData("[1,2,3]", true)]
    public void R607_Widths(string widthsJson, bool valid)
    {
        var block = B("columns", "b1", "{\"widths\":" + widthsJson + "}");
        block.Children = new List<List<ReportBlock>> { new(), new() };
        var problems = Validate(Layout(block)).Where(p => p.Code == "R607").ToList();
        Assert.Equal(valid ? 0 : 1, problems.Count);
    }

    [Fact]
    public void R607_DuplicateId()
    {
        var p = Single(Validate(Layout(B("spacer", "b1"), B("spacer", "b1"))), "R607");
        Assert.Contains("b1", p.Message);
    }

    [Theory]
    [InlineData("x1")]
    [InlineData("b")]
    [InlineData("b1a")]
    [InlineData("")]
    public void R607_BadId(string id)
    {
        Assert.Single(Validate(Layout(B("spacer", id))), p => p.Code == "R607");
    }

    [Fact]
    public void R607_UnknownTag()
    {
        var block = B("spacer", "b1");
        block.Tags.Add("secret");
        Assert.Single(Validate(Layout(block)), p => p.Code == "R607");
        block.Tags.Clear();
        block.Tags.Add("Internal");
        Assert.Empty(Validate(Layout(block)));
    }

    [Fact]
    public void R607_UnknownProperty()
    {
        var p = Single(Validate(Layout(B("spacer", "b1", "{\"foo\":1}"))), "R607");
        Assert.Contains("foo", p.Message);
    }

    [Fact]
    public void W651_FontNotInstalled()
    {
        var layout = new ReportLayout { Page = { Font = "Calibri" } };
        var p = Single(Validate(layout, checks: new TemplateChecks(FontInstalled: _ => false)), "W651");
        Assert.Equal("Font 'Calibri' is not installed here; Lato will be used", p.Message);
        Assert.Equal("warning", p.Severity);
        Assert.Empty(Validate(layout, checks: new TemplateChecks(FontInstalled: _ => true)));
        Assert.Empty(Validate(layout));
    }

    // ---- LayoutJson ----

    private const string GoodJson = """
        {
          "page": { "size": "A4", "orientation": "landscape", "margins": 36, "font": "Lato", "baseSize": 10 },
          "styles": { "accent": "#112233", "tableStripe": false },
          "header": [ { "type": "text", "id": "b1", "props": { "text": "{site.name}" } } ],
          "body": [
            { "type": "summaryTable", "id": "b2", "props": { "title": "Summary", "columns": ["number", "result"] }, "when": "{session.overall} = \"Fail\"", "tags": ["internal"] },
            { "type": "columns", "id": "b3", "props": { "widths": [1, 2] }, "children": [ [ { "type": "spacer", "id": "b4" } ], [] ] }
          ],
          "footer": []
        }
        """;

    private static void AssertRefused(string json, string path, string? codeContains = null)
    {
        var result = LayoutJson.Read(json);
        Assert.Null(result.Layout);
        Assert.NotEmpty(result.Errors);
        Assert.Contains(result.Errors, e => e.Path == path && !string.IsNullOrWhiteSpace(e.Message));
        if (codeContains is not null) Assert.Contains(result.Errors, e => e.Code == codeContains);
    }

    [Fact]
    public void Read_GoodJson_GivesTheLayout()
    {
        var result = LayoutJson.Read(GoodJson);
        Assert.Empty(result.Errors);
        var layout = Assert.IsType<ReportLayout>(result.Layout);
        Assert.Equal("A4", layout.Page.Size);
        Assert.Equal(36, layout.Page.Margins);
        Assert.False(layout.Styles.TableStripe);
        Assert.Equal("#112233", layout.Styles.Accent);
        Assert.Equal(2, layout.Body.Count);
        Assert.Equal("{session.overall} = \"Fail\"", layout.Body[0].When);
        Assert.True(layout.Body[0].HasTag("internal"));
        Assert.Equal(2, layout.Body[1].Children!.Count);
        Assert.Equal("spacer", layout.Body[1].Children![0][0].Type);
    }

    [Fact]
    public void Read_MissingParts_UseDefaults()
    {
        var layout = LayoutJson.Read("{}").Layout!;
        Assert.Equal("Letter", layout.Page.Size);
        Assert.Equal("Lato", layout.Page.Font);
        Assert.Equal("#1F4E79", layout.Styles.Accent);
        Assert.Empty(layout.Body);

        var block = LayoutJson.Read("{\"body\":[{\"type\":\"spacer\"}]}").Layout!.Body[0];
        Assert.Equal(string.Empty, block.Id);
        Assert.Null(block.When);
        Assert.Empty(block.Tags);
        Assert.Null(block.Children);
        Assert.Empty(block.Props);
    }

    [Fact]
    public void Read_UnknownPropertyOnLayout_PageStylesAndBlock()
    {
        AssertRefused("{\"colour\":1}", "colour", "R607");
        AssertRefused("{\"page\":{\"paper\":1}}", "page.paper", "R607");
        AssertRefused("{\"styles\":{\"bold\":true}}", "styles.bold", "R607");
        AssertRefused("{\"body\":[{\"type\":\"spacer\",\"id\":\"b1\",\"colour\":1}]}", "body[0].colour", "R607");
    }

    [Fact]
    public void Read_UnknownBlockType()
    {
        var result = LayoutJson.Read("{\"body\":[{\"type\":\"spacer\",\"id\":\"b1\"},{\"type\":\"spacer\",\"id\":\"b2\"},{\"type\":\"summryTable\",\"id\":\"b3\"}]}");
        Assert.Null(result.Layout);
        var issue = Assert.Single(result.Errors);
        Assert.Equal("body[2].type", issue.Path);
        Assert.Equal("R601", issue.Code);
        Assert.Equal("Unknown block type 'summryTable'", issue.Message);
    }

    [Fact]
    public void Read_UnknownPropertyOnBlockProps_HasTheJsonPath()
    {
        var json = "{\"body\":[{\"type\":\"spacer\",\"id\":\"b1\"},{\"type\":\"spacer\",\"id\":\"b2\"},{\"type\":\"text\",\"id\":\"b3\",\"props\":{\"foo\":\"x\"}}]}";
        AssertRefused(json, "body[2].props.foo", "R607");
    }

    [Fact]
    public void Read_UnknownTypeInsideAColumn_HasTheJsonPath()
    {
        var json = "{\"body\":[{\"type\":\"columns\",\"id\":\"b1\",\"props\":{\"widths\":[1,1]},\"children\":[[],[{\"type\":\"nope\",\"id\":\"b2\"}]]}]}";
        AssertRefused(json, "body[0].children[1][0].type", "R601");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"page\":")]
    [InlineData("[1,2]")]
    [InlineData("null")]
    [InlineData("{\"a\":1,\"a\":2}")]
    public void Read_MalformedJson_GivesAnIssueNotAnException(string json)
    {
        var result = LayoutJson.Read(json);
        Assert.Null(result.Layout);
        Assert.NotEmpty(result.Errors);
        Assert.All(result.Errors, e => Assert.False(string.IsNullOrWhiteSpace(e.Message)));
    }

    [Fact]
    public void Read_WrongKindOfValue()
    {
        AssertRefused("{\"page\":{\"margins\":\"wide\"}}", "page.margins", "R607");
        AssertRefused("{\"page\":5}", "page", "R607");
        AssertRefused("{\"styles\":{\"tableStripe\":\"yes\"}}", "styles.tableStripe", "R607");
        AssertRefused("{\"body\":{}}", "body", "R607");
        AssertRefused("{\"body\":[\"spacer\"]}", "body[0]", "R607");
        AssertRefused("{\"body\":[{\"type\":\"spacer\",\"id\":7}]}", "body[0].id", "R607");
        AssertRefused("{\"body\":[{\"type\":\"spacer\",\"id\":\"b1\",\"tags\":\"internal\"}]}", "body[0].tags", "R607");
        AssertRefused("{\"body\":[{\"type\":\"spacer\",\"id\":\"b1\",\"when\":3}]}", "body[0].when", "R607");
        AssertRefused("{\"body\":[{\"type\":\"spacer\",\"id\":\"b1\",\"props\":{\"height\":\"tall\"}}]}", "body[0].props.height", "R607");
        AssertRefused("{\"body\":[{\"type\":\"summaryTable\",\"id\":\"b1\",\"props\":{\"columns\":\"number\"}}]}", "body[0].props.columns", "R607");
        AssertRefused("{\"body\":[{\"type\":\"summaryTable\",\"id\":\"b1\",\"props\":{\"groupBySection\":\"no\"}}]}", "body[0].props.groupBySection", "R607");
        AssertRefused("{\"body\":[{\"type\":\"heading\",\"id\":\"b1\",\"props\":{\"level\":1.5}}]}", "body[0].props.level", "R607");
        AssertRefused("{\"body\":[{\"type\":\"infoPanel\",\"id\":\"b1\",\"props\":{\"rows\":[{\"label\":\"a\",\"value\":3}]}}]}", "body[0].props.rows[0].value", "R607");
    }

    [Fact]
    public void Read_NewerSchema_IsRefused()
    {
        AssertRefused("{\"schemaVersion\":99}", "schemaVersion");
    }

    [Fact]
    public void Read_NeverReturnsAHalfReadLayout()
    {
        var result = LayoutJson.Read("{\"body\":[{\"type\":\"spacer\",\"id\":\"b1\"},{\"type\":\"nope\",\"id\":\"b2\"}]}");
        Assert.Null(result.Layout);
        Assert.NotEmpty(result.Errors);
        Assert.NotNull(LayoutJson.Read(GoodJson).Layout);
    }

    [Fact]
    public void Canonical_IsStableAndIndependentOfInputKeyOrder()
    {
        var reordered = """
            {
              "footer": [],
              "body": [
                { "children": null, "tags": ["internal"], "when": "{session.overall} = \"Fail\"", "props": { "columns": ["number", "result"], "title": "Summary" }, "id": "b2", "type": "summaryTable" },
                { "children": [ [ { "id": "b4", "type": "spacer" } ], [] ], "props": { "widths": [1, 2] }, "id": "b3", "type": "columns" }
              ],
              "header": [ { "props": { "text": "{site.name}" }, "id": "b1", "type": "text" } ],
              "styles": { "tableStripe": false, "accent": "#112233" },
              "page": { "baseSize": 10, "font": "Lato", "margins": 36, "orientation": "landscape", "size": "A4" }
            }
            """;
        var a = LayoutJson.Canonical(LayoutJson.Read(GoodJson).Layout!);
        var b = LayoutJson.Canonical(LayoutJson.Read(reordered).Layout!);
        Assert.Equal(a, b);

        var twice = LayoutJson.Canonical(LayoutJson.Read(a).Layout!);
        Assert.Equal(a, twice);
        Assert.DoesNotContain(' ', a.Replace("{session.overall} = \\\"Fail\\\"", string.Empty).Replace("#112233", string.Empty));
        Assert.True(a.IndexOf("\"body\"", StringComparison.Ordinal) < a.IndexOf("\"footer\"", StringComparison.Ordinal));
        Assert.True(a.IndexOf("\"columns\"", StringComparison.Ordinal) < a.IndexOf("\"title\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Canonical_KeepsDefaultValuesAsWritten()
    {
        var layout = new ReportLayout();
        layout.Body.Add(B("heading", "b1", "{\"text\":\"X\",\"level\":2}"));
        var canonical = LayoutJson.Canonical(layout);
        Assert.Contains("\"level\":2", canonical);
        Assert.Contains("\"margins\":43.2", canonical);
        Assert.Contains("\"when\":null", canonical);
    }

    [Fact]
    public void ComputeHash_IsLowerCaseHexSha256()
    {
        var hash = LayoutJson.ComputeHash("abc");
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
        Assert.Equal(64, LayoutJson.ComputeHash(LayoutJson.Canonical(LayoutJson.Read("{}").Layout!)).Length);
    }

    [Fact]
    public void Write_Read_Canonical_RoundTrips()
    {
        var original = LayoutJson.Read(GoodJson).Layout!;
        var written = LayoutJson.Write(original);
        Assert.Contains("\n", written);
        var again = LayoutJson.Read(written);
        Assert.Empty(again.Errors);
        Assert.Equal(LayoutJson.Canonical(original), LayoutJson.Canonical(again.Layout!));
        Assert.Equal(written, LayoutJson.Write(again.Layout!));
    }

    [Fact]
    public void R607_AccentThatIsNotAColour()
    {
        var layout = Layout(B("heading", "b1", "{\"text\":\"Results\"}"));
        layout.Styles.Accent = "banana";
        var p = Single(Validate(layout), "R607");
        Assert.Equal("styles.accent: 'banana' is not a colour", p.Message);

        layout.Styles.Accent = "#1f4E79";
        Assert.Empty(Validate(layout));
    }

    [Fact]
    public void R602_PageTokensOnlyInTextAndHeadingBlocks()
    {
        var layout = Layout(
            B("text", "b1", "{\"text\":\"Page {page.number} of {page.count}\"}"),
            B("heading", "b2", "{\"text\":\"Page {page.number}\"}"),
            B("signature", "b3", "{\"lines\":[\"Page {page.number}\"]}"),
            B("image", "b4", "{\"caption\":\"{page.count}\"}"));
        var problems = Validate(layout).Where(p => p.Code == "R602").ToList();
        Assert.Equal(new[] { "b3", "b4" }, problems.Select(p => p.BlockId));
        Assert.All(problems, p => Assert.Equal("Page tokens are only allowed in text and heading blocks", p.Message));
    }

    [Fact]
    public void R607_SizesBelowTheirMinimum()
    {
        var problems = Validate(Layout(
            B("spacer", "b1", "{\"height\":-5}"),
            B("chart", "b2", "{\"height\":10}"),
            B("rule", "b3", "{\"thickness\":0}"))).Where(p => p.Code == "R607").ToList();
        Assert.Equal(3, problems.Count);
        Assert.Empty(Validate(Layout(B("spacer", "b1", "{\"height\":0}"), B("rule", "b2", "{\"thickness\":0.25}"))));
    }

    [Fact]
    public void R603_NamesTheSuiteWhenTheCheckGivesItsName()
    {
        var p = Single(Validate(Layout(B("formula", "b14", "{\"testId\":\"hvl\"}")), "base", SuiteWith("kvp", "Tube"),
            new TemplateChecks(SuiteName: "CT annual survey v3 (draft)")), "R603");
        Assert.Equal("Block b14 names test 'hvl', which CT annual survey v3 (draft) doesn't have", p.Message);
    }

    [Fact]
    public void Write_Read_RoundTripsTheValidLayout()
    {
        var layout = ValidLayout();
        var read = LayoutJson.Read(LayoutJson.Write(layout));
        Assert.Empty(read.Errors);
        Assert.Equal(LayoutJson.Canonical(layout), LayoutJson.Canonical(read.Layout!));
        Assert.Empty(Validate(read.Layout!));
    }
}
