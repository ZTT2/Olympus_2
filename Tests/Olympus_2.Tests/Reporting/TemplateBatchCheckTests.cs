using System.Text;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>The batch check of a template draft over recent test sessions (RPT.15).</summary>
public class TemplateBatchCheckTests
{
    private static ReportLayout Layout()
    {
        var layout = new ReportLayout();
        layout.Body.Add(ReportTestContext.Block("text", """{"text":"Room {unit.rooom}"}""", "b1"));
        layout.Body.Add(ReportTestContext.Block("keyImages", """{"hideWhenEmpty":false}""", "b2"));
        layout.Body.Add(ReportTestContext.Block("keyImages", """{"hideWhenEmpty":true}""", "b3"));
        layout.Body.Add(ReportTestContext.Block("summaryTable", null, "b4"));
        return layout;
    }

    private static ReportContext Prepared(ReportLayout layout) =>
        ReportPageData.Prepare(ReportTestContext.Sample() with { Layout = layout, Options = new RenderOptions(ClientCopy: true, Anchors: true) }, layout);

    [Fact]
    public void Inspect_finds_a_token_printed_as_typed_and_an_empty_block_that_does_not_hide()
    {
        var layout = Layout();
        var texts = new[] { "@@b1@@ Room {unit.rooom} @@b2@@ @@b4@@ Summary" };

        var issues = TemplateBatchCheck.Inspect(layout, Prepared(layout), texts);

        Assert.Contains(issues, i => i.Kind == BatchCheckIssueKind.UnknownToken && i.Text == "Unknown token {unit.rooom}");
        var empty = Assert.Single(issues, i => i.Kind == BatchCheckIssueKind.EmptyBlock);   // b3 hides when empty, so only b2
        Assert.Equal("Empty block: " + BlockCatalogue.Find("keyImages")!.Label, empty.Text);
        Assert.DoesNotContain(issues, i => i.Kind == BatchCheckIssueKind.Overflow);
    }

    [Fact]
    public void A_page_that_ends_after_a_block_that_does_not_flow_is_an_overflow_but_one_inside_a_table_is_not()
    {
        var layout = new ReportLayout();
        layout.Body.Add(ReportTestContext.Block("text", """{"text":"Intro"}""", "t1"));
        layout.Body.Add(ReportTestContext.Block("summaryTable", null, "s1"));
        layout.Body.Add(ReportTestContext.Block("text", """{"text":"Outro"}""", "t2"));
        // t1 on page 1, the table on page 2 (page 1 ends after t1), the table runs to page 3 where t2 starts (page 2 ends inside it)
        var texts = new[] { "@@t1@@ Intro", "@@s1@@ table", "rows @@t2@@ Outro" };

        var issues = TemplateBatchCheck.Inspect(layout, Prepared(layout), texts);

        var overflow = Assert.Single(issues, i => i.Kind == BatchCheckIssueKind.Overflow);
        Assert.Equal("Page 1 ends by itself after the Text block", overflow.Text);
    }

    [Fact]
    public void A_page_count_far_from_the_median_is_a_jump()
    {
        var results = new[] { 4, 4, 5, 4, 12, 0 }
            .Select((pages, i) => new BatchCheckResult(i, "S" + i, pages, Array.Empty<BatchCheckIssue>())).ToList();

        var marked = TemplateBatchCheck.MarkPageJumps(results);

        var jump = Assert.Single(marked, r => !r.IsOk);
        Assert.Equal(12, jump.PageCount);
        Assert.Equal("12 pages; most have 4", jump.Issues.Single().Text);
        Assert.True(marked.Single(r => r.PageCount == 0).IsOk);   // a failed render is not compared
    }

    [Fact]
    public async Task Run_renders_every_session_and_keeps_going_after_one_fails()
    {
        var layout = Layout();
        var sessions = new[] { new BatchCheckSession(1, "North · CT 1 · 2026-11-02"), new BatchCheckSession(2, "East · MR 1 · 2026-11-03") };

        var results = await TemplateBatchCheck.RunAsync(layout, sessions,
            (s, _, _) => s.SessionId == 2 ? throw new InvalidOperationException("No unit") : Task.FromResult(ReportTestContext.Sample()),
            render: (_, _, _) => Encoding.ASCII.GetBytes("%PDF-fake"),
            pageTexts: _ => new[] { "@@b1@@ Room 2 @@b2@@ @@b4@@" }, ct: TestContext.Current.CancellationToken);

        Assert.Equal(2, results.Count);
        Assert.Equal(1, results[0].PageCount);
        Assert.Contains(results[0].Issues, i => i.Kind == BatchCheckIssueKind.EmptyBlock);
        var failed = Assert.Single(results[1].Issues);
        Assert.Equal(BatchCheckIssueKind.Failed, failed.Kind);
        Assert.Contains("No unit", failed.Text);

        var rows = PublishTemplateViewModel.RowsOf(results);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.False(r.IsOk));
        Assert.Equal("1 page", rows.Single(r => r.Label.StartsWith("North", StringComparison.Ordinal)).PagesText);
    }

    [Fact]
    public void A_real_render_of_the_sample_has_no_unknown_tokens_and_reads_its_pages()
    {
        var layout = new ReportLayout();
        layout.Body.Add(ReportTestContext.Block("text", """{"text":"Site {site.name} and {nope.token}"}""", "b1"));
        var context = ReportTestContext.Sample();
        var options = new RenderOptions(ClientCopy: true, Anchors: true);
        var pdf = ReportRenderer.Render(layout, context, options);

        var issues = TemplateBatchCheck.Inspect(layout, ReportPageData.Prepare(context with { Layout = layout, Options = options }, layout),
            Olympus_2.Services.PdfText.PageTexts(pdf));

        var unknown = Assert.Single(issues);
        Assert.Equal("Unknown token {nope.token}", unknown.Text);
    }
}
