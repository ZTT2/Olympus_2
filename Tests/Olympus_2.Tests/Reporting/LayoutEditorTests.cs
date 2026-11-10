using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>Tests of the report designer's edit functions (<see cref="LayoutEditor"/>): placement rules, unique ids, property checks and purity; in memory.</summary>
public class LayoutEditorTests
{
    private static ReportBlock B(string type, string id, string? propsJson = null) =>
        new() { Type = type, Id = id, Props = propsJson is null ? new JsonObject() : JsonNode.Parse(propsJson)!.AsObject() };

    private static ReportBlock Columns(string id, params List<ReportBlock>[] columns)
    {
        var block = B("columns", id, "{\"widths\":" + (columns.Length == 3 ? "[1,1,1]" : "[1,1]") + "}");
        block.Children = columns.ToList();
        return block;
    }

    private static List<ReportBlock> Col(params ReportBlock[] blocks) => blocks.ToList();

    /// <summary>header b1 b2; body b3, columns b4 [[b5 b6] [b7]], b8 page break, b9 signature; footer b10.</summary>
    private static ReportLayout Fixture() => new()
    {
        Header = { B("text", "b1"), B("rule", "b2") },
        Body =
        {
            B("heading", "b3"),
            Columns("b4", Col(B("infoPanel", "b5"), B("notes", "b6")), Col(B("summaryTable", "b7"))),
            B("pageBreak", "b8"),
            B("signature", "b9")
        },
        Footer = { B("text", "b10") }
    };

    /// <summary>body: columns b1 [[columns b2 [[text b3] []]] []], columns b4 [[] []].</summary>
    private static ReportLayout Nested() => new()
    {
        Body =
        {
            Columns("b1", Col(Columns("b2", Col(B("text", "b3")), Col())), Col()),
            Columns("b4", Col(), Col())
        }
    };

    private static string Canon(ReportLayout l) => LayoutJson.Canonical(l);

    private static IEnumerable<ReportBlock> Flat(IEnumerable<ReportBlock> blocks) =>
        blocks.SelectMany(b => new[] { b }.Concat(b.Children is null ? Enumerable.Empty<ReportBlock>() : Flat(b.Children.SelectMany(c => c))));

    private static List<string> AllIds(ReportLayout l) =>
        Flat(l.Header).Concat(Flat(l.Body)).Concat(Flat(l.Footer)).Select(b => b.Id).ToList();

    private static ReportBlock Get(ReportLayout l, string id) =>
        Flat(l.Header).Concat(Flat(l.Body)).Concat(Flat(l.Footer)).First(b => b.Id == id);

    private static string Ids(IEnumerable<ReportBlock> blocks) => string.Join(",", blocks.Select(b => b.Id));

    private static void AssertRefused(ReportLayout input, string before, LayoutEdit edit)
    {
        Assert.False(edit.Ok);
        Assert.False(string.IsNullOrWhiteSpace(edit.Problem));
        Assert.Null(edit.BlockId);
        Assert.Same(input, edit.Layout);
        Assert.Equal(before, Canon(input));
    }

    // ---- Insert ----

    [Fact]
    public void Insert_AddsBlockWithFreshIdAndCatalogueDefaults()
    {
        var l = Fixture();
        var before = Canon(l);

        var edit = LayoutEditor.Insert(l, "summaryTable", new BlockTarget("body", null, 0, 1));

        Assert.True(edit.Ok);
        Assert.Null(edit.Problem);
        Assert.Equal("b11", edit.BlockId);
        Assert.Equal("b3,b11,b4,b8,b9", Ids(edit.Layout.Body));
        var block = edit.Layout.Body[1];
        Assert.Equal("summaryTable", block.Type);
        Assert.Equal("Summary of results", block.Props["title"]!.GetValue<string>());
        Assert.Equal("all", block.Props["filter"]!.GetValue<string>());
        Assert.Equal(6, block.Props["columns"]!.AsArray().Count);
        Assert.False(block.Props.ContainsKey("section"));
        Assert.Null(block.Children);
        Assert.Equal(before, Canon(l));
        Assert.NotSame(l, edit.Layout);
    }

    [Fact]
    public void Insert_Columns_GetsTheCatalogueNumberOfEmptyColumns()
    {
        var edit = LayoutEditor.Insert(Fixture(), "columns", new BlockTarget("body", null, 99, 99));

        Assert.True(edit.Ok);
        var block = Get(edit.Layout, edit.BlockId!);
        Assert.Equal(2, block.Children!.Count);
        Assert.All(block.Children, c => Assert.Empty(c));
        Assert.Equal(2, block.Props["widths"]!.AsArray().Count);
    }

    [Theory]
    [InlineData(99, "b3,b4,b8,b9,b11")]
    [InlineData(-5, "b11,b3,b4,b8,b9")]
    [InlineData(2, "b3,b4,b11,b8,b9")]
    public void Insert_ClampsPositionToTheList(int position, string expectedBody)
    {
        var edit = LayoutEditor.Insert(Fixture(), "spacer", new BlockTarget("body", null, 0, position));

        Assert.True(edit.Ok);
        Assert.Equal(expectedBody, Ids(edit.Layout.Body));
    }

    [Fact]
    public void Insert_IntoAColumn()
    {
        var edit = LayoutEditor.Insert(Fixture(), "chart", new BlockTarget("body", "b4", 1, 0));

        Assert.True(edit.Ok);
        Assert.Equal("b11,b7", Ids(Get(edit.Layout, "b4").Children![1]));
        Assert.Equal("b5,b6", Ids(Get(edit.Layout, "b4").Children![0]));
    }

    [Fact]
    public void Insert_NewIdIsAboveEveryIdIncludingNestedOnes()
    {
        var l = new ReportLayout
        {
            Header = { B("text", "b2") },
            Body = { Columns("b1", Col(B("text", "b40")), Col()) },
            Footer = { B("text", "b7") }
        };

        var edit = LayoutEditor.Insert(l, "spacer", new BlockTarget("footer", null, 0, 0));

        Assert.Equal("b41", edit.BlockId);
        Assert.Equal(AllIds(edit.Layout).Count, AllIds(edit.Layout).Distinct().Count());
    }

    [Fact]
    public void Insert_IntoAnEmptyLayoutStartsAtB1()
    {
        var edit = LayoutEditor.Insert(new ReportLayout(), "text", new BlockTarget("header", null, 0, 0));

        Assert.True(edit.Ok);
        Assert.Equal("b1", edit.BlockId);
    }

    [Fact]
    public void Insert_RefusesAnUnknownType()
    {
        var l = Fixture();
        var before = Canon(l);
        AssertRefused(l, before, LayoutEditor.Insert(l, "hologram", new BlockTarget("body", null, 0, 0)));
    }

    [Theory]
    [InlineData("pageBreak", "header")]
    [InlineData("pageBreak", "footer")]
    [InlineData("summaryTable", "header")]
    [InlineData("signature", "footer")]
    [InlineData("readings", "header")]
    public void Insert_RefusesATypeTheRegionDoesNotAllow(string type, string region)
    {
        var l = Fixture();
        var before = Canon(l);
        var edit = LayoutEditor.Insert(l, type, new BlockTarget(region, null, 0, 0));
        AssertRefused(l, before, edit);
        Assert.Contains(region, edit.Problem);
    }

    [Fact]
    public void Insert_RefusesAPageBreakInAColumn()
    {
        var l = Fixture();
        var before = Canon(l);
        AssertRefused(l, before, LayoutEditor.Insert(l, "pageBreak", new BlockTarget("body", "b4", 0, 0)));
    }

    [Fact]
    public void Insert_AllowsColumnsInATopLevelColumnButNotTwoDeep()
    {
        var l = Nested();
        var before = Canon(l);

        var inOuter = LayoutEditor.Insert(l, "columns", new BlockTarget("body", "b4", 0, 0));
        Assert.True(inOuter.Ok);

        var tooDeep = LayoutEditor.Insert(l, "columns", new BlockTarget("body", "b2", 0, 0));
        AssertRefused(l, before, tooDeep);

        var textInDeepest = LayoutEditor.Insert(l, "text", new BlockTarget("body", "b2", 1, 0));
        Assert.True(textInDeepest.Ok);
    }

    [Fact]
    public void Insert_RefusesABadParentColumnsBlock()
    {
        var l = Fixture();
        var before = Canon(l);

        AssertRefused(l, before, LayoutEditor.Insert(l, "text", new BlockTarget("body", "b3", 0, 0)));
        AssertRefused(l, before, LayoutEditor.Insert(l, "text", new BlockTarget("body", "b99", 0, 0)));
        AssertRefused(l, before, LayoutEditor.Insert(l, "text", new BlockTarget("footer", "b4", 0, 0)));
        AssertRefused(l, before, LayoutEditor.Insert(l, "text", new BlockTarget("body", "b4", 2, 0)));
        AssertRefused(l, before, LayoutEditor.Insert(l, "text", new BlockTarget("body", "b4", -1, 0)));
    }

    [Fact]
    public void Insert_RefusesAnUnknownRegion()
    {
        var l = Fixture();
        var before = Canon(l);
        AssertRefused(l, before, LayoutEditor.Insert(l, "text", new BlockTarget("sidebar", null, 0, 0)));
    }

    // ---- Move ----

    [Theory]
    [InlineData(0, "b3,b4,b8,b9")]
    [InlineData(1, "b4,b3,b8,b9")]
    [InlineData(3, "b4,b8,b9,b3")]
    [InlineData(50, "b4,b8,b9,b3")]
    public void Move_PositionCountsTheListAfterTheBlockWasTakenOut(int position, string expectedBody)
    {
        var l = Fixture();
        var before = Canon(l);

        var edit = LayoutEditor.Move(l, "b3", new BlockTarget("body", null, 0, position));

        Assert.True(edit.Ok);
        Assert.Equal("b3", edit.BlockId);
        Assert.Equal(expectedBody, Ids(edit.Layout.Body));
        Assert.Equal(before, Canon(l));
    }

    [Fact]
    public void Move_BetweenRegionsKeepsTheIdAndRefusesWhatTheRegionForbids()
    {
        var l = Fixture();
        var before = Canon(l);

        var ok = LayoutEditor.Move(l, "b3", new BlockTarget("footer", null, 0, 0));
        Assert.True(ok.Ok);
        Assert.Equal("b3,b10", Ids(ok.Layout.Footer));
        Assert.DoesNotContain("b3", Ids(ok.Layout.Body).Split(','));

        var refused = LayoutEditor.Move(l, "b9", new BlockTarget("footer", null, 0, 0));
        AssertRefused(l, before, refused);
        Assert.Contains("footer", refused.Problem);

        AssertRefused(l, before, LayoutEditor.Move(l, "b8", new BlockTarget("header", null, 0, 0)));
    }

    [Fact]
    public void Move_IntoAndOutOfAColumn()
    {
        var l = Fixture();

        var into = LayoutEditor.Move(l, "b3", new BlockTarget("body", "b4", 1, 0));
        Assert.True(into.Ok);
        Assert.Equal("b3,b7", Ids(Get(into.Layout, "b4").Children![1]));
        Assert.Equal("b4,b8,b9", Ids(into.Layout.Body));

        var out1 = LayoutEditor.Move(l, "b7", new BlockTarget("body", null, 0, 0));
        Assert.True(out1.Ok);
        Assert.Equal("b7,b3,b4,b8,b9", Ids(out1.Layout.Body));
        Assert.Empty(Get(out1.Layout, "b4").Children![1]);

        var across = LayoutEditor.Move(l, "b5", new BlockTarget("body", "b4", 1, 1));
        Assert.True(across.Ok);
        Assert.Equal("b6", Ids(Get(across.Layout, "b4").Children![0]));
        Assert.Equal("b7,b5", Ids(Get(across.Layout, "b4").Children![1]));
    }

    [Fact]
    public void Move_WithinOneColumnReorders()
    {
        var edit = LayoutEditor.Move(Fixture(), "b5", new BlockTarget("body", "b4", 0, 1));

        Assert.True(edit.Ok);
        Assert.Equal("b6,b5", Ids(Get(edit.Layout, "b4").Children![0]));
    }

    [Fact]
    public void Move_CarriesTheChildrenAlong()
    {
        // The columns block holds an info panel and a summary table, which the footer refuses, so move it within the body.
        var edit = LayoutEditor.Move(Fixture(), "b4", new BlockTarget("body", null, 0, 0));

        Assert.True(edit.Ok);
        Assert.Equal("b4,b3,b8,b9", Ids(edit.Layout.Body));
        Assert.Equal("b5,b6", Ids(Get(edit.Layout, "b4").Children![0]));
    }

    [Fact]
    public void Move_RefusesAColumnsBlockIntoItselfOrItsOwnColumns()
    {
        var l = Fixture();
        var before = Canon(l);
        AssertRefused(l, before, LayoutEditor.Move(l, "b4", new BlockTarget("body", "b4", 0, 0)));

        var n = Nested();
        var nBefore = Canon(n);
        AssertRefused(n, nBefore, LayoutEditor.Move(n, "b1", new BlockTarget("body", "b2", 0, 0)));
    }

    [Fact]
    public void Move_RefusesAPageBreakIntoAColumnAndAnUnknownBlock()
    {
        var l = Fixture();
        var before = Canon(l);
        AssertRefused(l, before, LayoutEditor.Move(l, "b8", new BlockTarget("body", "b4", 0, 0)));
        AssertRefused(l, before, LayoutEditor.Move(l, "b99", new BlockTarget("body", null, 0, 0)));
        AssertRefused(l, before, LayoutEditor.Move(l, "b3", new BlockTarget("body", "b99", 0, 0)));
    }

    [Fact]
    public void Move_ChecksTheNestingDepthOfWhatIsMoved()
    {
        var l = Nested();
        var before = Canon(l);

        // b1 holds columns b2, so it already uses two levels and cannot go into a column.
        AssertRefused(l, before, LayoutEditor.Move(l, "b1", new BlockTarget("body", "b4", 0, 0)));

        var ok = LayoutEditor.Move(l, "b2", new BlockTarget("body", "b4", 0, 0));
        Assert.True(ok.Ok);
        Assert.Equal("b2", Ids(Get(ok.Layout, "b4").Children![0]));
    }

    // ---- Remove ----

    [Fact]
    public void Remove_TakesOutTheBlockAndItsNestedChildren()
    {
        var l = Fixture();
        var before = Canon(l);

        var edit = LayoutEditor.Remove(l, "b4");

        Assert.True(edit.Ok);
        Assert.Equal("b3,b8,b9", Ids(edit.Layout.Body));
        Assert.DoesNotContain(AllIds(edit.Layout), id => id is "b4" or "b5" or "b6" or "b7");
        Assert.Equal(before, Canon(l));
    }

    [Fact]
    public void Remove_ANestedBlockAndAnUnknownBlock()
    {
        var l = Fixture();
        var before = Canon(l);

        var nested = LayoutEditor.Remove(l, "b5");
        Assert.True(nested.Ok);
        Assert.Equal("b6", Ids(Get(nested.Layout, "b4").Children![0]));

        AssertRefused(l, before, LayoutEditor.Remove(l, "b99"));
    }

    // ---- Duplicate ----

    [Fact]
    public void Duplicate_AddsACopyRightAfterTheOriginalWithANewId()
    {
        var l = Fixture();
        var before = Canon(l);

        var edit = LayoutEditor.Duplicate(l, "b3");

        Assert.True(edit.Ok);
        Assert.Equal("b11", edit.BlockId);
        Assert.Equal("b3,b11,b4,b8,b9", Ids(edit.Layout.Body));
        Assert.Equal("heading", Get(edit.Layout, "b11").Type);
        Assert.Equal(before, Canon(l));
    }

    [Fact]
    public void Duplicate_AColumnsBlockGivesEveryNestedBlockAFreshUniqueId()
    {
        var l = Fixture();
        var edit = LayoutEditor.Duplicate(l, "b4");

        Assert.True(edit.Ok);
        Assert.Equal("b3,b4,b11,b8,b9", Ids(edit.Layout.Body));
        var copy = Get(edit.Layout, "b11");
        Assert.Equal("b12,b13", Ids(copy.Children![0]));
        Assert.Equal("b14", Ids(copy.Children![1]));
        var ids = AllIds(edit.Layout);
        Assert.Equal(14, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct().Count());

        // The copy is independent of the original.
        copy.Props["widths"] = new JsonArray(3, 4);
        copy.Children![0].Clear();
        Assert.Equal(2, Get(edit.Layout, "b4").Children![0].Count);
        Assert.Equal(1.0, Get(edit.Layout, "b4").Props["widths"]![0]!.GetValue<double>());
    }

    [Fact]
    public void Duplicate_ABlockInAColumnStaysInThatColumn()
    {
        var edit = LayoutEditor.Duplicate(Fixture(), "b5");

        Assert.True(edit.Ok);
        Assert.Equal("b5,b11,b6", Ids(Get(edit.Layout, "b4").Children![0]));
    }

    [Fact]
    public void Duplicate_RefusesAnUnknownBlock()
    {
        var l = Fixture();
        AssertRefused(l, Canon(l), LayoutEditor.Duplicate(l, "b99"));
    }

    // ---- SetProp ----

    [Fact]
    public void SetProp_SetsValuesOfEveryKind()
    {
        var l = Fixture();
        var before = Canon(l);

        var text = LayoutEditor.SetProp(l, "b3", "text", JsonValue.Create("Results"));
        Assert.True(text.Ok);
        Assert.Null(text.BlockId);
        Assert.Equal("Results", Get(text.Layout, "b3").Props["text"]!.GetValue<string>());

        var level = LayoutEditor.SetProp(l, "b3", "level", JsonValue.Create(3));
        Assert.Equal(3.0, Get(level.Layout, "b3").Num("level"));

        var flag = LayoutEditor.SetProp(l, "b6", "hideWhenEmpty", JsonValue.Create(false));
        Assert.False(Get(flag.Layout, "b6").Flag("hideWhenEmpty", true));

        var choice = LayoutEditor.SetProp(l, "b7", "filter", JsonValue.Create("failed"));
        Assert.Equal("failed", Get(choice.Layout, "b7").Str("filter"));

        var ordered = LayoutEditor.SetProp(l, "b7", "columns", JsonNode.Parse("[\"number\",\"test\"]"));
        Assert.Equal(new[] { "number", "test" }, Get(ordered.Layout, "b7").Strings("columns"));

        var oneSection = LayoutEditor.SetProp(l, "b7", "section", JsonValue.Create("CT"));
        var manySections = LayoutEditor.SetProp(l, "b7", "section", JsonNode.Parse("[\"CT\",\"MR\"]"));
        Assert.True(oneSection.Ok);
        Assert.True(manySections.Ok);

        var rows = LayoutEditor.SetProp(l, "b5", "rows", JsonNode.Parse("[{\"label\":\"Room\",\"value\":\"{unit.room}\"}]"));
        Assert.True(rows.Ok);
        Assert.Single(Get(rows.Layout, "b5").Rows("rows"));

        var lines = LayoutEditor.SetProp(l, "b9", "lines", JsonNode.Parse("[\"Physicist\",\"Date\"]"));
        Assert.True(lines.Ok);

        var number = LayoutEditor.SetProp(l, "b1", "size", JsonValue.Create(12.5));
        Assert.Equal(12.5, Get(number.Layout, "b1").Num("size"));
        Assert.Equal(6.0, Get(LayoutEditor.SetProp(l, "b1", "size", JsonValue.Create(6)).Layout, "b1").Num("size"));

        Assert.Equal(before, Canon(l));
    }

    [Fact]
    public void SetProp_ANullValueRemovesThePropertySoTheDefaultApplies()
    {
        var l = Fixture();
        var set = LayoutEditor.SetProp(l, "b7", "title", JsonValue.Create("Mine"));
        Assert.True(set.Layout.Body[1].Children![1][0].Props.ContainsKey("title"));

        var cleared = LayoutEditor.SetProp(set.Layout, "b7", "title", null);

        Assert.True(cleared.Ok);
        Assert.False(Get(cleared.Layout, "b7").Props.ContainsKey("title"));
        Assert.Equal("Summary of results", Get(cleared.Layout, "b7").Str("title"));
        Assert.True(Get(set.Layout, "b7").Props.ContainsKey("title"));
    }

    [Theory]
    [InlineData("b3", "nope", "1")]
    [InlineData("b3", "level", "5")]
    [InlineData("b3", "level", "0")]
    [InlineData("b3", "level", "2.5")]
    [InlineData("b3", "level", "\"two\"")]
    [InlineData("b3", "text", "5")]
    [InlineData("b3", "text", "[\"a\"]")]
    [InlineData("b1", "size", "5")]
    [InlineData("b1", "size", "37")]
    [InlineData("b1", "letterSpacing", "0.5")]
    [InlineData("b1", "style", "\"huge\"")]
    [InlineData("b1", "semibold", "\"yes\"")]
    [InlineData("b6", "hideWhenEmpty", "1")]
    [InlineData("b7", "filter", "\"sideways\"")]
    [InlineData("b7", "columns", "[\"number\",\"bogus\"]")]
    [InlineData("b7", "columns", "\"number\"")]
    [InlineData("b7", "section", "5")]
    [InlineData("b7", "section", "[1,2]")]
    [InlineData("b9", "lines", "\"not a list\"")]
    [InlineData("b5", "rows", "[{\"label\":1}]")]
    [InlineData("b5", "rows", "[{\"name\":\"x\"}]")]
    [InlineData("b5", "rows", "{\"label\":\"x\"}")]
    [InlineData("b4", "widths", "[1]")]
    [InlineData("b4", "widths", "[1,0]")]
    [InlineData("b4", "widths", "[1,1,1,1]")]
    [InlineData("b4", "widths", "[\"a\",\"b\"]")]
    [InlineData("b99", "text", "\"x\"")]
    public void SetProp_RefusesAnUnknownPropertyAValueOutOfRangeOrOfTheWrongKind(string blockId, string property, string json)
    {
        var l = Fixture();
        var before = Canon(l);

        AssertRefused(l, before, LayoutEditor.SetProp(l, blockId, property, JsonNode.Parse(json)));
    }

    [Fact]
    public void SetProp_WidthsWithAnotherLengthAddsOrDropsEmptyColumns()
    {
        var l = Fixture();

        var three = LayoutEditor.SetProp(l, "b4", "widths", JsonNode.Parse("[1,1,2]"));
        Assert.True(three.Ok);
        var block = Get(three.Layout, "b4");
        Assert.Equal(3, block.Children!.Count);
        Assert.Empty(block.Children[2]);
        Assert.Equal(3, block.Numbers("widths").Count);

        var filled = LayoutEditor.Insert(three.Layout, "text", new BlockTarget("body", "b4", 2, 0));
        Assert.True(filled.Ok);

        var shrinkBlocked = LayoutEditor.SetProp(filled.Layout, "b4", "widths", JsonNode.Parse("[1,1]"));
        Assert.False(shrinkBlocked.Ok);

        var shrunk = LayoutEditor.SetProp(three.Layout, "b4", "widths", JsonNode.Parse("[2,1]"));
        Assert.True(shrunk.Ok);
        Assert.Equal(2, Get(shrunk.Layout, "b4").Children!.Count);
    }

    // ---- SetWhen, SetInternal ----

    [Fact]
    public void SetWhen_SetsAndClearsTheCondition()
    {
        var l = Fixture();
        var before = Canon(l);

        var set = LayoutEditor.SetWhen(l, "b7", "session.failed > 0");
        Assert.True(set.Ok);
        Assert.Equal("session.failed > 0", Get(set.Layout, "b7").When);
        Assert.Equal(before, Canon(l));

        Assert.Null(Get(LayoutEditor.SetWhen(set.Layout, "b7", "").Layout, "b7").When);
        Assert.Null(Get(LayoutEditor.SetWhen(set.Layout, "b7", "   ").Layout, "b7").When);
        Assert.Null(Get(LayoutEditor.SetWhen(set.Layout, "b7", null).Layout, "b7").When);

        AssertRefused(l, before, LayoutEditor.SetWhen(l, "b99", "x"));
    }

    [Fact]
    public void SetInternal_AddsTheTagOnceAndRemovesItCaseInsensitively()
    {
        var l = Fixture();
        var before = Canon(l);

        var on = LayoutEditor.SetInternal(l, "b3", true);
        var twice = LayoutEditor.SetInternal(on.Layout, "b3", true);
        Assert.Equal(new[] { "internal" }, Get(twice.Layout, "b3").Tags);
        Assert.Equal(before, Canon(l));

        var off = LayoutEditor.SetInternal(twice.Layout, "b3", false);
        Assert.Empty(Get(off.Layout, "b3").Tags);

        Get(l, "b8").Tags.Add("Internal");
        var offMixed = LayoutEditor.SetInternal(l, "b8", false);
        Assert.Empty(Get(offMixed.Layout, "b8").Tags);
        var onMixed = LayoutEditor.SetInternal(l, "b8", true);
        Assert.Single(Get(onMixed.Layout, "b8").Tags);

        AssertRefused(l, Canon(l), LayoutEditor.SetInternal(l, "b99", true));
    }

    // ---- SetPage, SetStyle ----

    [Theory]
    [InlineData("size", "\"A4\"")]
    [InlineData("orientation", "\"landscape\"")]
    [InlineData("margins", "18")]
    [InlineData("margins", "72")]
    [InlineData("margins", "30.5")]
    [InlineData("font", "\"Arial\"")]
    [InlineData("baseSize", "8")]
    [InlineData("baseSize", "12")]
    public void SetPage_AcceptsAllowedValues(string setting, string json)
    {
        var l = Fixture();
        var before = Canon(l);

        var edit = LayoutEditor.SetPage(l, setting, JsonNode.Parse(json));

        Assert.True(edit.Ok);
        Assert.NotEqual(before, Canon(edit.Layout)); // every accepted value here differs from the default
        Assert.Equal(before, Canon(l));
    }

    [Fact]
    public void SetPage_StoresTheValue()
    {
        var l = Fixture();
        var edit = LayoutEditor.SetPage(LayoutEditor.SetPage(l, "size", JsonValue.Create("A4")).Layout, "margins", JsonValue.Create(50));
        Assert.Equal("A4", edit.Layout.Page.Size);
        Assert.Equal(50, edit.Layout.Page.Margins);
        Assert.Equal("Letter", l.Page.Size);
    }

    [Theory]
    [InlineData("size", "\"Legal\"")]
    [InlineData("size", "5")]
    [InlineData("orientation", "\"sideways\"")]
    [InlineData("orientation", "true")]
    [InlineData("margins", "17")]
    [InlineData("margins", "73")]
    [InlineData("margins", "\"wide\"")]
    [InlineData("font", "\"\"")]
    [InlineData("font", "\"   \"")]
    [InlineData("font", "5")]
    [InlineData("baseSize", "7")]
    [InlineData("baseSize", "13")]
    [InlineData("baseSize", "\"big\"")]
    [InlineData("colour", "\"red\"")]
    [InlineData("size", "null")]
    public void SetPage_RefusesValuesTheSettingCannotHold(string setting, string json)
    {
        var l = Fixture();
        var before = Canon(l);

        AssertRefused(l, before, LayoutEditor.SetPage(l, setting, JsonNode.Parse(json)));
    }

    [Fact]
    public void SetStyle_SetsAccentAndTableStripe()
    {
        var l = Fixture();
        var before = Canon(l);

        var accent = LayoutEditor.SetStyle(l, "accent", JsonValue.Create("#336699"));
        Assert.True(accent.Ok);
        Assert.Equal("#336699", accent.Layout.Styles.Accent);

        var stripe = LayoutEditor.SetStyle(l, "tableStripe", JsonValue.Create(false));
        Assert.True(stripe.Ok);
        Assert.False(stripe.Layout.Styles.TableStripe);
        Assert.True(l.Styles.TableStripe);
        Assert.Equal(before, Canon(l));
    }

    [Theory]
    [InlineData("accent", "\"red\"")]
    [InlineData("accent", "\"336699\"")]
    [InlineData("accent", "\"#12345\"")]
    [InlineData("accent", "\"#GG0000\"")]
    [InlineData("accent", "5")]
    [InlineData("accent", "null")]
    [InlineData("tableStripe", "\"yes\"")]
    [InlineData("tableStripe", "1")]
    [InlineData("tableStripe", "null")]
    [InlineData("shadow", "true")]
    public void SetStyle_RefusesValuesTheSettingCannotHold(string setting, string json)
    {
        var l = Fixture();
        var before = Canon(l);

        AssertRefused(l, before, LayoutEditor.SetStyle(l, setting, JsonNode.Parse(json)));
    }

    // ---- purity and round trip ----

    [Fact]
    public void EveryEditLeavesTheInputLayoutUntouched()
    {
        var l = Fixture();
        var before = Canon(l);

        LayoutEditor.Insert(l, "columns", new BlockTarget("body", null, 0, 0));
        LayoutEditor.Move(l, "b3", new BlockTarget("footer", null, 0, 0));
        LayoutEditor.Move(l, "b4", new BlockTarget("header", null, 0, 0));
        LayoutEditor.Remove(l, "b4");
        LayoutEditor.Duplicate(l, "b4");
        LayoutEditor.SetProp(l, "b7", "title", JsonValue.Create("x"));
        LayoutEditor.SetProp(l, "b4", "widths", JsonNode.Parse("[1,1,1]"));
        LayoutEditor.SetWhen(l, "b3", "x");
        LayoutEditor.SetInternal(l, "b3", true);
        LayoutEditor.SetPage(l, "size", JsonValue.Create("A4"));
        LayoutEditor.SetStyle(l, "accent", JsonValue.Create("#000000"));

        Assert.Equal(before, Canon(l));
    }

    [Fact]
    public void ResultsRoundTripThroughLayoutJsonAndStayValid()
    {
        var layout = Fixture();
        layout = LayoutEditor.Insert(layout, "text", new BlockTarget("header", null, 0, 0)).Layout;
        layout = LayoutEditor.Move(layout, "b3", new BlockTarget("body", "b4", 1, 0)).Layout;
        layout = LayoutEditor.Duplicate(layout, "b4").Layout;
        layout = LayoutEditor.SetProp(layout, "b7", "filter", JsonValue.Create("failed")).Layout;
        layout = LayoutEditor.SetInternal(layout, "b9", true).Layout;
        layout = LayoutEditor.SetPage(layout, "orientation", JsonValue.Create("landscape")).Layout;
        layout = LayoutEditor.SetStyle(layout, "accent", JsonValue.Create("#AA5500")).Layout;

        var read = LayoutJson.Read(LayoutJson.Write(layout));

        Assert.NotNull(read.Layout);
        Assert.Equal(Canon(layout), Canon(read.Layout!));
        var errors = TemplateValidator.Validate(layout, "base", null).Where(p => p.Severity == ProblemSeverity.Error).ToList();
        Assert.Empty(errors);
    }
}
