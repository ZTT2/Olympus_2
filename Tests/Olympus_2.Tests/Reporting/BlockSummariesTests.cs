using System;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Tests.Reporting;

/// <summary>Checks the one-line canvas summaries of report blocks (spec §7.1, Canvas).</summary>
public class BlockSummariesTests
{
    private static readonly SampleFacts Sample = new(
        TestCount: 12,
        FailedCount: 1,
        ReadingCount: 5,
        KeyImageCount: 1,
        InstrumentCount: 3,
        FollowUpCount: 3,
        OpenFollowUpCount: 2,
        SiteName: "Riverside Clinic",
        UnitLabel: "CT-1",
        PhysicistName: "A. Physicist",
        ResultText: "Pass",
        SessionDate: new DateTime(2026, 11, 1));

    private static JsonArray Strings(params string[] values) =>
        new(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());

    private static ReportBlock Block(string type, JsonObject? props = null) => new()
    {
        Type = type,
        Id = "b1",
        Props = props ?? new JsonObject(),
    };

    private static string DetailOf(string summary)
    {
        var separator = summary.IndexOf(" · ", StringComparison.Ordinal);
        Assert.True(separator >= 0, $"No separator in '{summary}'.");
        return summary.Substring(separator + 3);
    }

    private static void AssertOneLine(string line)
    {
        Assert.False(string.IsNullOrEmpty(line));
        Assert.False(line.Contains((char)10));
        Assert.False(line.Contains((char)13));
        Assert.True(line.Length <= 80, $"Too long ({line.Length}): '{line}'.");
    }

    [Fact]
    public void EveryBlockType_WithoutSample_IsOneShortLine_StartingWithItsLabel()
    {
        foreach (var description in BlockCatalogue.All)
        {
            var line = BlockSummaries.Summarize(Block(description.Type), null);
            AssertOneLine(line);
            Assert.StartsWith(description.Label + " · ", line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryBlockType_WithSample_IsOneShortLine_StartingWithItsLabel()
    {
        foreach (var description in BlockCatalogue.All)
        {
            var line = BlockSummaries.Summarize(Block(description.Type), Sample);
            AssertOneLine(line);
            Assert.StartsWith(description.Label + " · ", line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryBlockType_WithEmptyProps_DoesNotThrow()
    {
        foreach (var description in BlockCatalogue.All)
        {
            var line = BlockSummaries.Summarize(Block(description.Type, new JsonObject()), null);
            AssertOneLine(line);
        }
    }

    [Fact]
    public void SummaryTable_WithSample_GivesTestsAndFailedCount()
    {
        var line = BlockSummaries.Summarize(Block("summaryTable"), Sample);

        Assert.Equal("Summary Table · 12 tests, 1 failed", line);
    }

    [Fact]
    public void SummaryTable_WithoutSample_ListsColumnsAndInventsNoNumbers()
    {
        var line = BlockSummaries.Summarize(Block("summaryTable"), null);

        Assert.Equal("Summary Table · columns: number, test, section, result, limits, status", line);
    }

    [Fact]
    public void SummaryTable_WithNamedColumns_ListsThemInOrder()
    {
        var props = new JsonObject
        {
            ["columns"] = Strings("name", "value", "limits"),
        };

        var line = BlockSummaries.Summarize(Block("summaryTable", props), null);

        Assert.Equal("Summary Table · columns: name, value, limits", line);
    }

    [Fact]
    public void Text_LongText_IsTruncatedWithEllipsis()
    {
        var props = new JsonObject
        {
            ["text"] = JsonValue.Create(new string((char)97, 100)),
        };

        var line = BlockSummaries.Summarize(Block("text", props), Sample);

        var detail = DetailOf(line);
        Assert.EndsWith("…", detail, StringComparison.Ordinal);
        Assert.True(detail.Length <= 40, $"Detail too long: '{detail}'.");
        AssertOneLine(line);
    }

    [Fact]
    public void Text_ShortText_IsShownAsWritten_WithTokensLeftAsWritten()
    {
        var props = new JsonObject
        {
            ["text"] = JsonValue.Create("{site.name} · {unit.modality}"),
        };

        var line = BlockSummaries.Summarize(Block("text", props), null);

        Assert.Equal("Text · {site.name} · {unit.modality}", line);
    }

    [Fact]
    public void Heading_UsesItsText()
    {
        var props = new JsonObject
        {
            ["text"] = JsonValue.Create("Results"),
        };

        Assert.Equal("Heading · Results", BlockSummaries.Summarize(Block("heading", props), null));
    }

    [Fact]
    public void Text_CollapsesLineBreaksIntoOneLine()
    {
        var props = new JsonObject
        {
            ["text"] = JsonValue.Create("First line\r\nSecond line"),
        };

        var line = BlockSummaries.Summarize(Block("text", props), null);

        Assert.Equal("Text · First line Second line", line);
    }

    [Fact]
    public void UnknownType_GivesUnknownBlockLine()
    {
        var line = BlockSummaries.Summarize(Block("zzz"), Sample);

        Assert.Equal("Unknown block 'zzz'", line);
    }

    [Fact]
    public void NullSample_ReadingsDescribeSetupOnly()
    {
        Assert.Equal("Readings · all tests", BlockSummaries.Summarize(Block("readings"), null));
        Assert.Equal("Readings · all tests, 5 readings", BlockSummaries.Summarize(Block("readings"), Sample));
    }

    [Fact]
    public void Readings_NamedSection_ShowsTheSectionName()
    {
        var props = new JsonObject
        {
            ["sections"] = Strings("Output"),
        };

        Assert.Equal("Readings · Output, 5 readings", BlockSummaries.Summarize(Block("readings", props), Sample));
    }

    [Fact]
    public void Image_ShowsFileNameOnly()
    {
        var props = new JsonObject
        {
            ["image"] = JsonValue.Create("ReportTemplates/images/logo-3f2a.png"),
        };

        Assert.Equal("Image · logo-3f2a.png", BlockSummaries.Summarize(Block("image", props), null));
    }

    [Fact]
    public void Spacer_ShowsHeightInPoints()
    {
        Assert.Equal("Spacer · 12 pt", BlockSummaries.Summarize(Block("spacer"), null));
    }

    [Fact]
    public void PageBreak_SaysItStartsANewPage()
    {
        Assert.Equal("Page Break · Starts a new page", BlockSummaries.Summarize(Block("pageBreak"), Sample));
    }

    [Fact]
    public void Columns_ShowsColumnCount_AndNoChildSummaries()
    {
        Assert.Equal("Columns · 2 columns", BlockSummaries.Summarize(Block("columns"), Sample));
    }

    [Fact]
    public void ResultBadge_WithSample_ShowsResultStatus()
    {
        Assert.Equal("Result Badge · Pass", BlockSummaries.Summarize(Block("resultBadge"), Sample));
    }

    [Fact]
    public void Instruments_WithSample_ShowsCountListed()
    {
        Assert.Equal("Instruments · 3 listed", BlockSummaries.Summarize(Block("instruments"), Sample));
    }

    [Fact]
    public void FollowUps_OpenFilter_CountsOpenOnly()
    {
        Assert.Equal("Follow-Ups · 2 open follow-ups", BlockSummaries.Summarize(Block("followUps"), Sample));
    }

    [Fact]
    public void Chart_PassRate_NamesTheTestSessionCount()
    {
        var props = new JsonObject
        {
            ["kind"] = JsonValue.Create("passRate"),
        };

        Assert.Equal("Chart · pass rate, last 10 test sessions", BlockSummaries.Summarize(Block("chart", props), null));
    }

    [Fact]
    public void Formula_ShowsTestIdAndWhetherWorkIsShown()
    {
        var props = new JsonObject
        {
            ["testId"] = JsonValue.Create("T-204"),
            ["showWork"] = JsonValue.Create(true),
        };

        Assert.Equal("Formula · T-204, work shown", BlockSummaries.Summarize(Block("formula", props), Sample));
    }

    [Fact]
    public void NullSample_NeverInventsNumbers()
    {
        var line = BlockSummaries.Summarize(Block("keyImages"), null);

        Assert.Equal("Key Images · 2 per row", line);
        Assert.DoesNotContain("image,", line, StringComparison.Ordinal);
    }

    [Fact]
    public void NullBlock_DoesNotThrow()
    {
        var line = BlockSummaries.Summarize(null!, Sample);

        AssertOneLine(line);
    }
}
