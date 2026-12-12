using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Xunit;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>The report template ideas wave (RPT.01-08, 12-14, 16-17): page settings, the new blocks and their pure helpers.</summary>
public class ReportIdeasTests
{
    private static byte[] Pdf(ReportLayout layout, ReportContext context, bool clientCopy = false) =>
        ReportRenderer.Render(layout, context, new RenderOptions(ClientCopy: clientCopy));

    private static string Text(byte[] pdf) => string.Join(" ", PdfText.PageTexts(pdf)).Replace("\r", " ").Replace("\n", " ");

    private static string Render(ReportContext context, params ReportBlock[] blocks) =>
        Text(Pdf(new ReportLayout { Body = blocks.ToList() }, context));

    private static ReportContext Signed()
    {
        var context = ReportTestContext.Sample();
        context.Session.SignedBy = "Pat Physicist";
        context.Session.SignedDate = new DateTime(2026, 3, 3, 10, 0, 0, DateTimeKind.Utc);
        return context;
    }

    private static TestSession Previous(params (string TestId, string Status, double Value)[] results) => new()
    {
        Id = 9, TestDate = new DateTime(2025, 3, 1),
        Results = results.Select(r => new TestResult { TestId = r.TestId, TestName = r.TestId, Status = r.Status, ResultValue = r.Value, Decimals = 1 }).ToList()
    };

    // ---- RPT.03 watermark ----

    [Fact]
    public void Draft_watermark_prints_on_an_unsigned_report_only()
    {
        var layout = new ReportLayout { Page = { DraftWatermark = true }, Body = { ReportTestContext.Block("text", "{\"text\":\"Body\"}") } };
        Assert.Equal("DRAFT", ReportRenderer.WatermarkText(layout.Page, ReportTestContext.Sample()));
        Assert.Null(ReportRenderer.WatermarkText(layout.Page, Signed()));
        Assert.Contains("DRAFT", Text(Pdf(layout, ReportTestContext.Sample())));
        Assert.DoesNotContain("DRAFT", Text(Pdf(layout, Signed())));
    }

    [Fact]
    public void Internal_watermark_is_left_off_the_client_copy()
    {
        var page = new PageSettings { InternalWatermark = true };
        var context = Signed();
        Assert.Equal("INTERNAL", ReportRenderer.WatermarkText(page, context with { Options = new RenderOptions(ClientCopy: false) }));
        Assert.Null(ReportRenderer.WatermarkText(page, context with { Options = new RenderOptions(ClientCopy: true) }));
    }

    [Fact]
    public void Page_flags_round_trip_and_are_left_out_of_the_json_when_off()
    {
        var off = LayoutJson.Write(new ReportLayout());
        Assert.DoesNotContain("draftWatermark", off);
        Assert.DoesNotContain("nearLimitPercent", off);

        var on = new ReportLayout { Page = { DraftWatermark = true, ArchivePdf = true, Bookmarks = true, InternalWatermark = true }, Styles = { NearLimitPercent = 10 } };
        var read = LayoutJson.Read(LayoutJson.Write(on)).Layout!;
        Assert.True(read.Page.DraftWatermark && read.Page.ArchivePdf && read.Page.Bookmarks && read.Page.InternalWatermark);
        Assert.Equal(10, read.Styles.NearLimitPercent);
        Assert.Contains("draftWatermark", TemplateDiff.Compare(new ReportLayout(), on).PageChanges);
    }

    [Fact]
    public void Layout_editor_sets_the_page_flags_and_refuses_a_band_out_of_range()
    {
        var edit = LayoutEditor.SetPage(new ReportLayout(), "bookmarks", System.Text.Json.Nodes.JsonValue.Create(true));
        Assert.True(edit.Ok);
        Assert.True(edit.Layout.Page.Bookmarks);
        Assert.False(LayoutEditor.SetStyle(new ReportLayout(), "nearLimitPercent", System.Text.Json.Nodes.JsonValue.Create(80.0)).Ok);
        Assert.Equal(15, LayoutEditor.SetStyle(new ReportLayout(), "nearLimitPercent", System.Text.Json.Nodes.JsonValue.Create(15.0)).Layout.Styles.NearLimitPercent);
    }

    // ---- RPT.17 archive PDF ----

    [Fact]
    public void Archive_pdf_is_marked_pdf_a()
    {
        var layout = new ReportLayout { Page = { ArchivePdf = true }, Body = { ReportTestContext.Block("text", "{\"text\":\"Archived\"}") } };
        var pdf = Pdf(layout, Signed());
        Assert.Contains("pdfaid", Encoding.Latin1.GetString(pdf));
        Assert.DoesNotContain("pdfaid", Encoding.Latin1.GetString(Pdf(new ReportLayout { Body = { ReportTestContext.Block("text", "{\"text\":\"x\"}") } }, Signed())));
    }

    // ---- RPT.01 contents ----

    [Fact]
    public void Contents_lists_the_headings_with_numbers()
    {
        var text = Render(ReportTestContext.Sample(),
            ReportTestContext.Block("contents", null, "toc"),
            ReportTestContext.Block("heading", "{\"text\":\"Summary\",\"level\":1}", "h1"),
            ReportTestContext.Block("text", "{\"text\":\"Some text\"}", "t1"),
            ReportTestContext.Block("heading", "{\"text\":\"Image quality\",\"level\":2}", "h2"),
            ReportTestContext.Block("heading", "{\"text\":\"Deep detail\",\"level\":3}", "h3"));
        Assert.Contains("CONTENTS", text);
        Assert.Contains("1 Summary", text.Replace("  ", " "));
        Assert.Contains("1.1 Image quality", text.Replace("  ", " "));
        Assert.DoesNotContain("1.1.1", text);
        Assert.DoesNotContain("could not be drawn", text);
    }

    [Fact]
    public void Bookmarks_render_without_failing()
    {
        var layout = new ReportLayout
        {
            Page = { Bookmarks = true },
            Body = { ReportTestContext.Block("heading", "{\"text\":\"Summary\",\"level\":1}", "h1"), ReportTestContext.Block("text", "{\"text\":\"x\"}", "t") }
        };
        var text = Text(Pdf(layout, Signed()));
        Assert.Contains("Summary", text);
        Assert.DoesNotContain("could not be drawn", text);
    }

    // ---- RPT.05 findings, RPT.12 near limit ----

    [Fact]
    public void Findings_choose_the_wording_by_the_results()
    {
        var failing = ReportTestContext.Sample() with { Previous = Previous(("output", TestStatus.Pass, 6.0), ("kvp", TestStatus.Pass, 80.0)) };
        var text = Render(failing, ReportTestContext.Block("findings"));
        Assert.Contains("1 of 2 tests need attention.", text);
        Assert.Contains("The largest change since the last visit is Output repeatability (+20 %).", text);

        var passing = ReportTestContext.Sample();
        passing.Session.Results.RemoveAll(r => r.Status == TestStatus.Fail);
        Assert.Contains("All 1 tests meet their criteria.", Render(passing, ReportTestContext.Block("findings")));
    }

    [Theory]
    [InlineData(83.5, 76.0, 84.0, 10.0, true)]
    [InlineData(80.0, 76.0, 84.0, 10.0, false)]
    [InlineData(4.8, null, 5.0, 10.0, true)]
    [InlineData(4.0, null, 5.0, 10.0, false)]
    [InlineData(83.5, 76.0, 84.0, 0.0, false)]
    [InlineData(85.0, 76.0, 84.0, 10.0, false)]
    public void Near_limit_band(double value, double? min, double? max, double percent, bool near) =>
        Assert.Equal(near, ResultInsights.IsNearLimit(value, min, max, percent));

    [Fact]
    public void Near_limit_pass_is_marked_in_the_summary_and_counts_as_attention()
    {
        var context = ReportTestContext.Sample();
        context.Session.Results[0].ResultValue = 83.6;
        context = context with { Layout = new ReportLayout { Styles = { NearLimitPercent = 10 } } };
        var layout = new ReportLayout { Styles = { NearLimitPercent = 10 }, Body = { ReportTestContext.Block("summaryTable") } };
        var printed = Text(Pdf(layout, context));
        Assert.Contains("Near limit", System.Text.RegularExpressions.Regex.Replace(printed, @"\s+", " "));
        Assert.Equal(2, ReportInsights.NeedingAttention(context).Count);
    }

    // ---- RPT.06 failed tests ----

    [Fact]
    public void Failed_test_sections_print_finding_and_recommendation()
    {
        var context = ReportTestContext.Sample() with { FollowUps = new[] { new ReportFollowUp("Output repeatability", "High", true, "output") } };
        context.Session.Results[1].Notes = "Output varies by 7 %. Recommendation: Service the generator.";
        var text = Render(context, ReportTestContext.Block("failedTests"));
        Assert.Contains("Output repeatability", text);
        Assert.Contains("Finding: Output varies by 7 %.", text);
        Assert.Contains("Recommendation: Service the generator.", text);
        Assert.Contains("Follow-up: High · Open", text);
        Assert.DoesNotContain("kVp accuracy", text);
    }

    [Fact]
    public void Notes_split_at_the_recommendation_label() =>
        Assert.Equal(("A", "B"), ResultInsights.SplitNotes("A Recommendation: B"));

    // ---- RPT.13 since last visit, RPT.02 previous ----

    [Fact]
    public void Since_last_visit_counts_new_fails_and_recovered_tests()
    {
        var context = ReportTestContext.Sample() with
        {
            Previous = Previous(("output", TestStatus.Pass, 4.0), ("hvl", TestStatus.Fail, 2.0)),
            SinceLastVisit = new ReportSinceLastVisit(new DateTime(2025, 3, 1), 2, 1, 0)
        };
        context.Session.Results[2].Status = TestStatus.Pass;
        var changes = ReportInsights.Changes(context);
        Assert.Equal(new[] { "output" }, changes.NewFails.Select(r => r.TestId));
        Assert.Equal(new[] { "hvl" }, changes.Recovered.Select(r => r.TestId));
        var text = Render(context, ReportTestContext.Block("sinceLastVisit"));
        Assert.Contains("New fails: Output repeatability", text);
        Assert.Contains("Follow-ups opened", text);
    }

    [Fact]
    public void Since_last_visit_hides_without_an_earlier_session() =>
        Assert.DoesNotContain("SINCE THE LAST VISIT", Render(ReportTestContext.Sample(), ReportTestContext.Block("sinceLastVisit")));

    [Fact]
    public void Summary_previous_column_can_carry_the_year()
    {
        var context = ReportTestContext.Sample() with { Previous = Previous(("kvp", TestStatus.Pass, 80.0)) };
        var text = Render(context, ReportTestContext.Block("summaryTable", "{\"columns\":[\"test\",\"result\",\"previous\",\"change\"],\"previousYear\":true}"));
        Assert.Contains("2025", text);
        Assert.Contains("+0.5", text);
    }

    [Fact]
    public void Readings_can_show_the_previous_visit()
    {
        var previous = Previous(("kvp", TestStatus.Pass, 80.0));
        previous.Results[0].Inputs["measured"] = "79.0";
        var context = ReportTestContext.Sample() with { Previous = previous };
        var text = Render(context, ReportTestContext.Block("readings", "{\"showPrevious\":true}"));
        Assert.Contains("2025", text);
        Assert.Contains("79.0", text);
    }

    // ---- RPT.04 verification ----

    [Fact]
    public void Verification_code_exists_only_for_signed_sessions_and_changes_with_a_result()
    {
        Assert.Null(ReportVerification.Code(ReportTestContext.Sample().Session));
        var context = Signed();
        var code = ReportVerification.Code(context.Session)!;
        Assert.Matches("^[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}$", code);
        Assert.True(ReportVerification.Matches(context.Session, code.ToLowerInvariant()));
        context.Session.Results[0].ResultValue = 81;
        Assert.False(ReportVerification.Matches(context.Session, code));
    }

    [Fact]
    public void Verification_code_covers_notes_and_overall_result_and_ignores_the_signed_date_kind()
    {
        var context = Signed();
        var code = ReportVerification.Code(context.Session)!;
        // A reload reads the stored UTC sign date back without a kind: the code must not move with the time zone.
        context.Session.SignedDate = DateTime.SpecifyKind(context.Session.SignedDate!.Value, DateTimeKind.Unspecified);
        Assert.Equal(code, ReportVerification.Code(context.Session));
        context.Session.Notes = "edited after signing";
        Assert.NotEqual(code, ReportVerification.Code(context.Session));
        context = Signed();
        context.Session.OverallResult = "Changed after signing";
        Assert.NotEqual(code, ReportVerification.Code(context.Session));
    }

    [Fact]
    public void Report_link_parses_with_its_code()
    {
        var link = RecordLinks.Parse("olympus://report/ab12-cd/7F3A-91C2-0B5D");
        Assert.NotNull(link);
        Assert.Equal(RecordLinkKind.Report, link!.Kind);
        Assert.Equal("ab12-cd", link.Uid);
        Assert.Equal("7F3A-91C2-0B5D", link.Code);
        Assert.Equal("olympus://report/ab12-cd/7F3A-91C2-0B5D", link.Text);
    }

    [Fact]
    public void Verification_qr_prints_the_code_on_a_signed_report()
    {
        var context = Signed() with { SessionUid = "abc123" };
        var block = ReportTestContext.Block("verifyQr");
        Assert.StartsWith("olympus://report/abc123/", Olympus_2.Services.Reporting.Blocks.VerifyQrBlock.Payload(block, context));
        Assert.Contains(ReportVerification.Code(context.Session)!, Render(context, block));
        Assert.Contains("Not signed", Render(ReportTestContext.Sample(), block));
    }

    // ---- RPT.07 shared texts ----

    [Fact]
    public void Shared_text_prints_live_text_and_freezes_on_publish()
    {
        var block = ReportTestContext.Block("snippet", "{\"snippet\":\"Scope\"}");
        var context = ReportTestContext.Sample() with { Snippets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["scope"] = "Tests at {site.name}." } };
        Assert.Contains("Tests at Riverside Imaging.", Render(context, block));

        var layout = new ReportLayout { Body = { block } };
        var frozen = ReportSnippets.Freeze(layout, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Scope"] = "Frozen words." });
        Assert.Equal("Frozen words.", frozen.Body[0].Str(ReportSnippets.FrozenTextProperty));
        Assert.Contains("Frozen words.", Render(context, frozen.Body[0]));
        Assert.True(string.IsNullOrEmpty(ReportSnippets.Thaw(frozen).Body[0].Str(ReportSnippets.FrozenTextProperty)));
        Assert.Equal(1, ReportSnippets.UseCounts(new[] { (1, layout), (1, frozen) })["scope"]);
    }

    [Fact]
    public void Shared_text_problems()
    {
        Assert.NotNull(ReportSnippets.Problem(new ReportSnippet(null, "", "x"), Array.Empty<ReportSnippet>()));
        Assert.NotNull(ReportSnippets.Problem(new ReportSnippet(null, "A", "{site.nam}"), Array.Empty<ReportSnippet>()));
        Assert.NotNull(ReportSnippets.Problem(new ReportSnippet(null, "a", "x"), new[] { new ReportSnippet(1, "A", "y") }));
        Assert.Null(ReportSnippets.Problem(new ReportSnippet(null, "B", "At {site.name}."), new[] { new ReportSnippet(1, "A", "y") }));
    }

    // ---- RPT.08 orientation ----

    [Fact]
    public void A_turning_page_break_starts_a_landscape_run()
    {
        var layout = new ReportLayout
        {
            Body =
            {
                ReportTestContext.Block("text", "{\"text\":\"Portrait part\"}", "a"),
                ReportTestContext.Block("pageBreak", "{\"orientation\":\"landscape\"}", "b"),
                ReportTestContext.Block("text", "{\"text\":\"Wide part\"}", "c"),
                ReportTestContext.Block("pageBreak", "{\"orientation\":\"portrait\"}", "d"),
                ReportTestContext.Block("text", "{\"text\":\"Back\"}", "e")
            }
        };
        var runs = ReportRenderer.OrientationRuns(layout);
        Assert.Equal(new[] { "portrait", "landscape", "portrait" }, runs.Select(r => r.Orientation));
        var pages = PdfText.PageTexts(Pdf(layout, Signed()));
        Assert.Equal(3, pages.Count);
        Assert.Contains("Wide part", pages[1]);
        Assert.Single(ReportRenderer.OrientationRuns(new ReportLayout { Body = { ReportTestContext.Block("pageBreak") } }));
    }

    // ---- RPT.14 presets ----

    [Fact]
    public void Chart_presets_insert()
    {
        foreach (var key in new[] { "chartCtLinearity", "chartKvpAccuracy", "chartMrSnrCoils", "chartHvl", "chartHvlTrend" })
        {
            var edit = BlockPresets.Insert(new ReportLayout(), BlockPresets.PresetPrefix + key, new BlockTarget(BlockTarget.Body, null, 0, 0));
            Assert.True(edit.Ok, key + ": " + edit.Problem);
        }
    }

    // ---- tokens ----

    [Fact]
    public void Findings_tokens_expand_and_are_known()
    {
        var context = ReportTestContext.Sample() with { Previous = Previous(("kvp", TestStatus.Pass, 80.0)) };
        Assert.Equal("1 of 2", ReportTokens.Expand("{findings.attentionCount} of {findings.testCount}", context));
        Assert.Empty(ReportTokenNames.UnknownTokens("{findings.worstName} {previous.date} {site.contactName} {report.verificationCode}"));
    }
}
