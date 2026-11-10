using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// Every block type in the block catalogue, rendered through the real block renderers in a client copy and an internal copy,
/// with and without the "internal" tag (spec section 5.3). The Theories read the catalogue, so a new block type joins them.
/// </summary>
public sealed class InternalBlocksTests
{
    private const string FailedBox = "could not be drawn";
    private const string MarkerText = "MARKER-TEXT-BLOCK";

    /// <summary>One row per block type in the catalogue, in catalogue order.</summary>
    public static IEnumerable<object[]> BlockTypes() => BlockCatalogue.All.Select(d => new object[] { d.Type });

    /// <summary>A block of the type with the minimal properties its catalogue entry needs; tagged internal when asked.</summary>
    private static ReportBlock Typed(string type, bool internalTag)
    {
        var props = type switch
        {
            "formula" or "chart" => "{\"testId\":\"kvp\"}",
            _ => "{}"
        };
        var block = ReportTestContext.Block(type, props, "under-test");
        if (type == "columns") block.Children = new() { new(), new() };
        if (internalTag) block.Tags.Add("internal");
        return block;
    }

    /// <summary>A plain text block: the marker that proves the rest of the page printed.</summary>
    private static ReportBlock Marker() => ReportTestContext.Block("text", "{\"text\":\"" + MarkerText + "\"}", "marker");

    private static ReportLayout Layout(params ReportBlock[] body)
    {
        var layout = new ReportLayout();
        layout.Body.AddRange(body);
        return layout;
    }

    /// <summary>The page text of a copy of the layout, rendered through the registered block renderers.</summary>
    private static string Copy(ReportLayout layout, bool clientCopy)
    {
        var pdf = ReportRenderer.Render(layout, ReportTestContext.Sample(), new RenderOptions(ClientCopy: clientCopy), BlockRenderers.ByType);
        return string.Join("\n", PdfText.PageTexts(pdf)).Replace("\r", " ").Replace("\n", " ");
    }

    [Theory]
    [MemberData(nameof(BlockTypes))]
    public void A_tagged_block_contributes_nothing_to_a_client_copy(string type)
    {
        var withoutBlock = Copy(Layout(Marker()), clientCopy: true);
        var tagged = Copy(Layout(Typed(type, internalTag: true), Marker()), clientCopy: true);

        Assert.Equal(withoutBlock, tagged);
        Assert.Contains(MarkerText, tagged);
        Assert.DoesNotContain(FailedBox, tagged);
    }

    [Theory]
    [MemberData(nameof(BlockTypes))]
    public void A_tagged_block_is_drawn_in_an_internal_copy_as_an_untagged_block_is(string type)
    {
        var internalCopy = Copy(Layout(Typed(type, internalTag: true), Marker()), clientCopy: false);
        var untaggedInternalCopy = Copy(Layout(Typed(type, internalTag: false), Marker()), clientCopy: false);

        Assert.DoesNotContain(FailedBox, internalCopy);
        Assert.Contains(MarkerText, internalCopy);
        Assert.Equal(untaggedInternalCopy, internalCopy);
    }

    [Theory]
    [MemberData(nameof(BlockTypes))]
    public void An_untagged_block_is_drawn_in_both_copies_without_a_failed_box(string type)
    {
        var layout = Layout(Typed(type, internalTag: false), Marker());
        var client = Copy(layout, clientCopy: true);
        var internalCopy = Copy(layout, clientCopy: false);

        Assert.DoesNotContain(FailedBox, client);
        Assert.DoesNotContain(FailedBox, internalCopy);
        Assert.Contains(MarkerText, client);
        Assert.Contains(MarkerText, internalCopy);
        // An untagged block is never left out, so both copies render it the same way.
        Assert.Equal(Copy(Layout(Typed(type, internalTag: true), Marker()), clientCopy: false), client);
        Assert.Equal(internalCopy, client);
    }

    [Fact]
    public void An_untagged_text_and_heading_print_their_text_in_a_client_copy()
    {
        var text = ReportTestContext.Block("text", "{\"text\":\"DIRECT-TEXT-VALUE\"}", "t1");
        var heading = ReportTestContext.Block("heading", "{\"text\":\"DIRECT-HEADING-VALUE\"}", "h1");

        var client = Copy(Layout(text, heading), clientCopy: true);

        Assert.Contains("DIRECT-TEXT-VALUE", client);
        Assert.Contains("DIRECT-HEADING-VALUE", client);
        Assert.DoesNotContain(FailedBox, client);
    }

    [Fact]
    public void An_untagged_summary_table_prints_its_title_in_a_client_copy()
    {
        var table = ReportTestContext.Block("summaryTable", "{\"title\":\"DIRECT-SUMMARY-TITLE\"}", "s1");

        var client = Copy(Layout(table), clientCopy: true);

        Assert.Contains("DIRECT-SUMMARY-TITLE", client);
        Assert.DoesNotContain(FailedBox, client);
    }

    [Fact]
    public void A_distinctive_internal_text_block_is_absent_from_a_client_copy_and_present_in_an_internal_copy()
    {
        var secret = ReportTestContext.Block("text", "{\"text\":\"DISTINCTIVE-INTERNAL-TEXT\"}", "secret");
        secret.Tags.Add("internal");
        var layout = Layout(secret, Marker());

        var client = Copy(layout, clientCopy: true);
        var internalCopy = Copy(layout, clientCopy: false);

        Assert.DoesNotContain("DISTINCTIVE-INTERNAL-TEXT", client);
        Assert.Contains(MarkerText, client);
        Assert.Contains("DISTINCTIVE-INTERNAL-TEXT", internalCopy);
    }
}
