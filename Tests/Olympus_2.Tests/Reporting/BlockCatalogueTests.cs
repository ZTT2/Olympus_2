using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Tests.Reporting;

/// <summary>Checks the block catalogue entries against the block catalogue table (spec §3.1).</summary>
public class BlockCatalogueTests
{
    private static readonly string[] ExpectedTypes =
    [
        "text", "heading", "image", "columns", "letterhead", "infoPanel", "instruments", "resultBadge",
        "summaryTable", "readings", "formula", "chart", "keyImages", "followUps", "notes", "signature",
        "spacer", "rule", "pageBreak", "pageData", "dataChart", "coverPage",
        // Ideas wave RPT
        "contents", "findings", "failedTests", "sinceLastVisit", "verifyQr", "documentTable", "snippet",
    ];

    private static BlockDescription Block(string type)
    {
        var block = BlockCatalogue.Find(type);
        Assert.NotNull(block);
        return block!;
    }

    private static PropertyDescription Prop(string type, string name) =>
        Block(type).Properties.Single(p => p.Name == name);

    private static string[] StringsOf(PropertyDescription property) =>
        property.Default!.AsArray().Select(n => n!.GetValue<string>()).ToArray();

    [Fact]
    public void Catalogue_HasExactly22TypesInTableOrder()
    {
        Assert.Equal(29, BlockCatalogue.All.Count);
        Assert.Equal(ExpectedTypes, BlockCatalogue.All.Select(d => d.Type).ToArray());
    }

    [Fact]
    public void Find_IsExact_AndNullForUnknown()
    {
        Assert.Equal("summaryTable", BlockCatalogue.Find("summaryTable")?.Type);
        Assert.Null(BlockCatalogue.Find("SummaryTable"));
        Assert.Null(BlockCatalogue.Find("unknown"));
        Assert.Null(BlockCatalogue.Find(""));
    }

    [Fact]
    public void SummaryTable_Defaults()
    {
        Assert.Equal("Summary of results", Prop("summaryTable", "title").Default!.GetValue<string>());

        var columns = Prop("summaryTable", "columns");
        Assert.Equal(PropertyKind.OrderedChoices, columns.Kind);
        Assert.Equal(new[] { "number", "test", "section", "result", "limits", "status" }, StringsOf(columns));
        Assert.Equal(
            new[] { "number", "test", "section", "result", "limits", "status", "verdicts", "previous", "change", "notes" },
            columns.Choices);

        var filter = Prop("summaryTable", "filter");
        Assert.Equal("all", filter.Default!.GetValue<string>());
        Assert.Equal(new[] { "all", "failed", "section" }, filter.Choices);

        var section = Prop("summaryTable", "section");
        Assert.Equal(PropertyKind.Section, section.Kind);
        Assert.Null(section.Default);

        Assert.False(Prop("summaryTable", "groupBySection").Default!.GetValue<bool>());
    }

    [Fact]
    public void Readings_Defaults()
    {
        Assert.Equal("Readings", Prop("readings", "title").Default!.GetValue<string>());

        var sections = Prop("readings", "sections");
        Assert.Equal(PropertyKind.Section, sections.Kind);
        Assert.Null(sections.Default);

        Assert.False(Prop("readings", "groupBySection").Default!.GetValue<bool>());
        Assert.True(Prop("readings", "showTargets").Default!.GetValue<bool>());
        Assert.True(Prop("readings", "showCriteria").Default!.GetValue<bool>());
        Assert.True(Prop("readings", "showNotes").Default!.GetValue<bool>());
        Assert.False(Prop("readings", "showFormula").Default!.GetValue<bool>());
        Assert.False(Prop("readings", "showWork").Default!.GetValue<bool>());
        Assert.False(Prop("readings", "showStepImages").Default!.GetValue<bool>());
        Assert.False(Prop("readings", "skipNotPerformed").Default!.GetValue<bool>());
    }

    [Fact]
    public void Signature_Defaults()
    {
        var lines = Prop("signature", "lines");
        Assert.Equal(PropertyKind.TokenTextList, lines.Kind);
        Assert.Equal(new[] { "Medical physicist[[: {session.physicist}]]", "Date" }, StringsOf(lines));
        Assert.True(Prop("signature", "showSigned").Default!.GetValue<bool>());
    }

    [Fact]
    public void Chart_Defaults()
    {
        var kind = Prop("chart", "kind");
        Assert.Equal("history", kind.Default!.GetValue<string>());
        Assert.Equal(new[] { "history", "passRate" }, kind.Choices);

        Assert.Equal(PropertyKind.TestId, Prop("chart", "testId").Kind);
        Assert.Null(Prop("chart", "testId").Default);

        var sessions = Prop("chart", "sessions");
        Assert.Equal(10, sessions.Default!.GetValue<int>());
        Assert.Equal(2, sessions.Min);
        Assert.Equal(30, sessions.Max);

        var height = Prop("chart", "height");
        Assert.Equal(PropertyKind.Number, height.Kind);
        Assert.Equal(160, height.Default!.GetValue<double>());
    }

    [Fact]
    public void KeyImages_Defaults()
    {
        Assert.Equal("Images", Prop("keyImages", "title").Default!.GetValue<string>());

        var perRow = Prop("keyImages", "perRow");
        Assert.Equal(2, perRow.Default!.GetValue<int>());
        Assert.Equal(1, perRow.Min);
        Assert.Equal(3, perRow.Max);

        Assert.True(Prop("keyImages", "showCaptions").Default!.GetValue<bool>());
        Assert.True(Prop("keyImages", "hideWhenEmpty").Default!.GetValue<bool>());
    }

    [Fact]
    public void Heading_LevelRange_IsOneToThree()
    {
        var level = Prop("heading", "level");
        Assert.Equal(PropertyKind.Integer, level.Kind);
        Assert.Equal(1, level.Min);
        Assert.Equal(3, level.Max);
        Assert.Equal(2, level.Default!.GetValue<int>());
    }

    [Fact]
    public void Spacer_And_Rule_Defaults()
    {
        Assert.Equal(12, Prop("spacer", "height").Default!.GetValue<double>());
        Assert.Equal(0.75, Prop("rule", "thickness").Default!.GetValue<double>());
        Assert.Equal("muted", Prop("rule", "color").Default!.GetValue<string>());
    }

    [Fact]
    public void PageBreak_IsBodyOnly()
    {
        Assert.Equal(BlockPlacement.Body, Block("pageBreak").Placement);
    }

    [Fact]
    public void Letterhead_IsPlacedInHeaderFooterBodyAndColumn()
    {
        Assert.Equal(
            BlockPlacement.Header | BlockPlacement.Footer | BlockPlacement.Body | BlockPlacement.Column,
            Block("letterhead").Placement);
    }

    [Fact]
    public void SummaryTable_IsPlacedInBodyAndColumn()
    {
        Assert.Equal(BlockPlacement.Body | BlockPlacement.Column, Block("summaryTable").Placement);
    }

    [Fact]
    public void PropertyNames_AreUniqueWithinEachBlock()
    {
        foreach (var block in BlockCatalogue.All)
        {
            var names = block.Properties.Select(p => p.Name).ToArray();
            Assert.Equal(names.Length, names.Distinct().Count());
        }
    }

    [Fact]
    public void EveryChoiceDefault_IsOneOfItsChoices()
    {
        foreach (var block in BlockCatalogue.All)
        {
            foreach (var property in block.Properties.Where(p => p.Kind == PropertyKind.Choice))
            {
                Assert.NotNull(property.Choices);
                Assert.NotNull(property.Default);
                Assert.Contains(property.Default!.GetValue<string>(), property.Choices!);
            }
        }
    }

    [Fact]
    public void Sizes_have_minimums_and_the_chart_session_count_is_labelled_Test_sessions()
    {
        Assert.Equal(0, Prop("spacer", "height").Min);
        Assert.Equal(40, Prop("chart", "height").Min);
        Assert.Equal(0.25, Prop("rule", "thickness").Min);
        Assert.Equal("Test sessions", Prop("chart", "sessions").Label);
    }
}
