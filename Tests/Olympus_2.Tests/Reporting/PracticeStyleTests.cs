using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Docnet.Core;
using Docnet.Core.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// The practice report styling (round 3): heading, text and test-name colours, the heading rule, grey blank page data cells,
/// markers on every chart series, number line labels on one row, and sections that keep together. DB-free; colours are
/// checked on the rendered page's pixels.
/// </summary>
public sealed class PracticeStyleTests
{
    private const string Accent = "#104378";

    private static ReportLayout Layout(params ReportBlock[] body)
    {
        var layout = new ReportLayout { Body = body.ToList() };
        layout.Styles.Accent = Accent;
        return layout;
    }

    private static byte[] Pdf(ReportLayout layout, ReportContext? context = null) =>
        ReportRenderer.Render(layout, context ?? ReportTestContext.Sample(), new RenderOptions());

    /// <summary>True when some pixel of the first page is within <paramref name="tolerance"/> of the colour on each channel.</summary>
    internal static bool HasColour(byte[] pdf, string hex, int tolerance = 6, int run = 1)
    {
        var r = System.Convert.ToInt32(hex.Substring(1, 2), 16);
        var g = System.Convert.ToInt32(hex.Substring(3, 2), 16);
        var b = System.Convert.ToInt32(hex.Substring(5, 2), 16);
        byte[] pixels;
        lock (PdfRenderer.Gate)
        {
            using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(3.0));
            using var page = reader.GetPageReader(0);
            pixels = page.GetImage();   // BGRA
        }
        // A run of matching pixels side by side, so a fill is told apart from the edge shades of anti-aliased text.
        var count = 0;
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            var hit = pixels[i + 3] > 0 && System.Math.Abs(pixels[i + 2] - r) <= tolerance && System.Math.Abs(pixels[i + 1] - g) <= tolerance
                      && System.Math.Abs(pixels[i] - b) <= tolerance;
            count = hit ? count + 1 : 0;
            if (count >= run) return true;
        }
        return false;
    }

    private static ReportBlock B(string type, string props, string id = "b1") => ReportTestContext.Block(type, props, id);

    // ------------------------------------------------------------------ colours

    [Fact]
    public void A_heading_is_ink_with_an_accent_rule_by_default_and_can_drop_the_rule_or_turn_accent()
    {
        Assert.True(HasColour(Pdf(Layout(B("heading", "{\"text\":\"Section\"}"))), Accent));
        Assert.False(HasColour(Pdf(Layout(B("heading", "{\"text\":\"Section\",\"rule\":false}"))), Accent));
        Assert.True(HasColour(Pdf(Layout(B("heading", "{\"text\":\"Section\",\"rule\":false,\"color\":\"accent\"}"))), Accent));
    }

    [Fact]
    public void A_text_block_takes_the_ink_accent_or_muted_colour()
    {
        Assert.False(HasColour(Pdf(Layout(B("text", "{\"text\":\"WWWWWWWW\",\"size\":20}"))), Accent));
        Assert.True(HasColour(Pdf(Layout(B("text", "{\"text\":\"WWWWWWWW\",\"size\":20,\"color\":\"accent\"}"))), Accent));
        Assert.True(HasColour(Pdf(Layout(B("text", "{\"text\":\"WWWWWWWW\",\"size\":20,\"color\":\"muted\"}"))), ReportStyle.Muted));
    }

    [Fact]
    public void The_summary_table_colours_the_test_names_when_asked()
    {
        Assert.False(HasColour(Pdf(Layout(B("summaryTable", "{}"))), Accent));
        Assert.True(HasColour(Pdf(Layout(B("summaryTable", "{\"testColor\":\"accent\"}"))), Accent));
    }

    [Fact]
    public void Blank_page_data_cells_are_grey_unless_turned_off()
    {
        var context = PracticeBlocksTests.Context();
        const string props = "\"page\":\"light\",\"table\":\"t\",\"columns\":[\"#row\",\"lux\",\"note\"]";
        Assert.True(HasColour(Pdf(Layout(B("pageData", "{" + props + "}")), context), PageDataBlock.BlankFill, 2, 30));
        Assert.False(HasColour(Pdf(Layout(B("pageData", "{" + props + ",\"shadeBlanks\":false}")), context), PageDataBlock.BlankFill, 2, 30));
    }

    // ------------------------------------------------------------------ charts

    [Theory]
    [InlineData("line")]
    [InlineData("dashed")]
    [InlineData("points")]
    public void Every_cartesian_series_marks_its_points(string style)
    {
        var block = B("dataChart", "{\"kind\":\"scatter\",\"series\":[\"S | {data.light.t.lux} | {data.light.t.calc} | " + style + "\"]}");
        var context = ReportPageData.Prepare(PracticeBlocksTests.Context(), new ReportLayout { Body = { block } });
        var svg = DataChartBlock.Svg(DataChartBlock.Plot(block, context), block, 400, 160);
        Assert.Equal(3, Regex.Matches(svg, "<circle").Count);
        Assert.Equal(style is "line" or "dashed", svg.Contains("<path"));
    }

    [Fact]
    public void Number_line_labels_share_one_row_and_drop_only_when_they_would_overlap()
    {
        Assert.Equal(new[] { 0, 0, 0 }, DataChartBlock.LabelRows(new[] { (50.0, "Min 24.09"), (200.0, "Balanced 25.36"), (350.0, "Max 26.63") }));
        Assert.Equal(new[] { 0, 1, 0 }, DataChartBlock.LabelRows(new[] { (50.0, "Min 24.09"), (60.0, "Balanced 25.36"), (350.0, "Max 26.63") }));
    }

    // ------------------------------------------------------------------ sections

    private static ReportBlock Text(string text, string id) => B("text", "{\"text\":\"" + text + "\"}", id);

    private static ReportBlock Spacer(double height, string id) => B("spacer", "{\"height\":" + height + "}", id);

    [Fact]
    public void A_section_ends_at_the_next_heading_of_its_level_or_higher_or_a_page_break()
    {
        var blocks = new List<ReportBlock>
        {
            B("heading", "{\"level\":2}", "b1"), Text("a", "b2"), B("heading", "{\"level\":3}", "b3"), Text("b", "b4"),
            B("heading", "{\"level\":1}", "b5"), Text("c", "b6"), B("pageBreak", "{}", "b7"), Text("d", "b8")
        };
        Assert.Equal(4, ReportRenderer.SectionEnd(blocks, 0));
        Assert.Equal(4, ReportRenderer.SectionEnd(blocks, 2));
        Assert.Equal(6, ReportRenderer.SectionEnd(blocks, 4));
    }

    [Fact]
    public void A_section_that_fits_on_a_page_moves_whole_to_the_next_page()
    {
        var pages = PdfText.PageTexts(Pdf(Layout(Spacer(480, "b1"), B("heading", "{\"text\":\"SECTIONHEAD\"}", "b2"),
            Text("SECTIONBODY", "b3"), Spacer(150, "b4"), Text("SECTIONTAIL", "b5"))));
        Assert.Equal(2, pages.Count);
        Assert.DoesNotContain("SECTIONHEAD", pages[0]);
        Assert.Contains("SECTIONHEAD", pages[1]);
        Assert.Contains("SECTIONTAIL", pages[1]);
    }

    [Fact]
    public void A_section_taller_than_a_page_flows_from_where_it_starts()
    {
        var blocks = new List<ReportBlock> { Spacer(480, "b1"), B("heading", "{\"text\":\"LONGHEAD\"}", "b2") };
        blocks.AddRange(Enumerable.Range(0, 60).Select(i => Text("line" + i, "b" + (10 + i))));
        var pages = PdfText.PageTexts(Pdf(Layout(blocks.ToArray())));
        Assert.Contains("LONGHEAD", pages[0]);
        Assert.Contains("line0", pages[0]);
        Assert.True(pages.Count >= 2);
    }

    // ------------------------------------------------------------------ catalogue

    [Fact]
    public void The_new_style_properties_are_in_the_catalogue_with_todays_look_as_default()
    {
        PropertyDescription P(string type, string name) => BlockCatalogue.Find(type)!.Properties.Single(p => p.Name == name);
        Assert.Equal(new[] { "ink", "accent" }, P("heading", "color").Choices);
        Assert.Equal("ink", P("heading", "color").Default!.GetValue<string>());
        Assert.True(P("heading", "rule").Default!.GetValue<bool>());
        Assert.Equal(new[] { "ink", "accent", "muted" }, P("text", "color").Choices);
        Assert.Equal(new[] { "ink", "accent" }, P("summaryTable", "testColor").Choices);
        Assert.True(P("pageData", "shadeBlanks").Default!.GetValue<bool>());
    }
}
