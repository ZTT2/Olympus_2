using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Reporting;

public class PanelBlocksTests
{
    private sealed class TextRenderer(string type, string text) : IBlockRenderer
    {
        public string Type => type;
        public void Compose(IContainer container, ReportBlock block, ReportContext context) => container.Text(text);
    }

    private sealed class PageBreakRenderer : IBlockRenderer
    {
        public string Type => "pageBreak";
        public void Compose(IContainer container, ReportBlock block, ReportContext context) => container.PageBreak();
    }

    private static ReportLayout Layout(params ReportBlock[] body)
    {
        var layout = new ReportLayout();
        layout.Body.AddRange(body);
        return layout;
    }

    /// <summary>Renders the layout with the panel blocks plus the extra renderers, and gives the text of each page.</summary>
    private static IReadOnlyList<string> Pages(ReportContext context, ReportLayout layout, params IBlockRenderer[] extra)
    {
        var renderers = PanelBlocks.All.Concat(extra).ToDictionary(r => r.Type);
        var pdf = ReportRenderer.Render(layout, context, new RenderOptions(), renderers);
        return PdfText.PageTexts(pdf);
    }

    [Fact]
    public void Letterhead_prints_on_the_first_page_only()
    {
        var context = ReportTestContext.Sample() with
        {
            Letterhead = new ReportLetterhead("Test Practice", new[] { "12 Clinic Road" }, null)
        };
        var layout = Layout(
            ReportTestContext.Block("letterhead", null, "lh"),
            ReportTestContext.Block("t", null, "t1"),
            ReportTestContext.Block("pageBreak", null, "pb"),
            ReportTestContext.Block("t", null, "t2"));
        var pages = Pages(context, layout, new TextRenderer("t", "FIRST-PAGE-TEXT"), new PageBreakRenderer());

        Assert.Equal(2, pages.Count);
        Assert.Contains("Test Practice", pages[0]);
        Assert.DoesNotContain("Test Practice", pages[1]);
    }

    [Fact]
    public void Result_badge_prints_the_overall_result_in_upper_case()
    {
        var context = ReportTestContext.Sample();
        context.Session.OverallResult = TestStatus.Fail;
        var text = string.Join("\n", Pages(context, Layout(ReportTestContext.Block("resultBadge"))));

        Assert.Contains("FAIL", text);
        Assert.DoesNotContain("Fail", text);
    }

    [Fact]
    public void Result_badge_prints_the_pass_and_fail_counts_when_asked()
    {
        var context = ReportTestContext.Sample();
        context.Session.OverallResult = TestStatus.Fail;
        var text = string.Join("\n", Pages(context,
            Layout(ReportTestContext.Block("resultBadge", "{\"showCounts\":true}"))));

        Assert.Contains("1 pass", text);
        Assert.Contains("1 fail", text);
    }

    [Fact]
    public void Result_badge_leaves_the_counts_out_by_default()
    {
        var context = ReportTestContext.Sample();
        var text = string.Join("\n", Pages(context, Layout(ReportTestContext.Block("resultBadge"))));

        Assert.Contains("INCOMPLETE", text);
        Assert.DoesNotContain("pass", text);
    }

    [Fact]
    public void Info_panel_prints_its_title_labels_and_expanded_tokens()
    {
        var context = ReportTestContext.Sample();
        var props = "{\"title\":\"Equipment\",\"rows\":[" +
                    "{\"label\":\"Site\",\"value\":\"{site.name}\"}," +
                    "{\"label\":\"Room\",\"value\":\"{unit.room}\"}," +
                    "{\"label\":\"Test type\",\"value\":\"{session.testType}\"}]}";
        var text = string.Join("\n", Pages(context, Layout(ReportTestContext.Block("infoPanel", props))));

        Assert.Contains("EQUIPMENT", text);
        Assert.Contains("Site", text);
        Assert.Contains("Riverside Imaging", text);
        Assert.Contains("Room 2", text);
        Assert.Contains("Test type", text);
        Assert.Contains("Annual survey", text);
    }

    [Fact]
    public void Info_panel_prints_a_dash_for_an_empty_value()
    {
        var context = ReportTestContext.Sample();
        var props = "{\"title\":\"Equipment\",\"rows\":[{\"label\":\"Serial number\",\"value\":\"\"}]}";
        var text = string.Join("\n", Pages(context, Layout(ReportTestContext.Block("infoPanel", props))));

        Assert.Contains("Serial number", text);
        Assert.Contains("—", text);
    }

    [Fact]
    public void Instruments_table_prints_a_due_date_and_Not_recorded()
    {
        var context = ReportTestContext.Sample();
        var due = new DateTime(2027, 1, 15);
        context.Session.Instruments.Add(new SessionInstrument(1, "Survey meter", "Ludlum 14C", "SN-77", due));
        context.Session.Instruments.Add(new SessionInstrument(2, "Phantom", null, null, null));
        var text = string.Join("\n", Pages(context, Layout(ReportTestContext.Block("instruments"))));

        Assert.Contains("TEST EQUIPMENT", text);
        Assert.Contains("Survey meter", text);
        Assert.Contains("Ludlum 14C", text);
        Assert.Contains("SN-77", text);
        Assert.Contains(due.ToString("d", CultureInfo.CurrentCulture), text);
        Assert.Contains("Phantom", text);
        Assert.Contains("Not recorded", text);
    }

    [Fact]
    public void Instruments_block_with_hide_when_empty_on_is_left_out_when_there_are_no_instruments()
    {
        var context = ReportTestContext.Sample();
        var layout = Layout(
            ReportTestContext.Block("instruments", "{\"hideWhenEmpty\":true}"),
            ReportTestContext.Block("t", null, "after"));
        var text = string.Join("\n", Pages(context, layout, new TextRenderer("t", "AFTER-PANEL")));

        Assert.DoesNotContain("TEST EQUIPMENT", text);
        Assert.Contains("AFTER-PANEL", text);
    }

    [Fact]
    public void Instruments_block_with_hide_when_empty_off_draws_the_header()
    {
        var context = ReportTestContext.Sample();
        var text = string.Join("\n", Pages(context,
            Layout(ReportTestContext.Block("instruments", "{\"hideWhenEmpty\":false}"))));

        Assert.Contains("TEST EQUIPMENT", text);
    }

    [Fact]
    public void Instruments_table_draws_without_stripes_when_table_stripe_is_off()
    {
        var context = ReportTestContext.Sample();
        context.Session.Instruments.Add(new SessionInstrument(1, "Survey meter", "Ludlum 14C", "SN-77", null));
        context.Session.Instruments.Add(new SessionInstrument(2, "Phantom", "Gammex 156", "SN-78", null));
        var layout = Layout(ReportTestContext.Block("instruments"));
        layout.Styles.TableStripe = false;
        var text = string.Join("\n", Pages(context, layout));

        Assert.DoesNotContain("could not be drawn", text);
        Assert.Contains("Survey meter", text);
        Assert.Contains("Phantom", text);
    }
}
