using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using static Olympus_2.Services.Reporting.Blocks.ReportStyle;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>
/// The blocks that explain a report to its reader (ideas wave RPT): Contents (RPT.01), Findings Narrative (RPT.05), Failed Test
/// Sections (RPT.06), Since Last Visit (RPT.13), Verification QR (RPT.04) and Shared Text (RPT.07).
/// </summary>
public static class InsightBlocks
{
    /// <summary>The renderers of this file, for the block registry.</summary>
    public static IReadOnlyList<IBlockRenderer> All { get; } = new IBlockRenderer[]
    {
        new ContentsBlock(), new FindingsBlock(), new FailedTestsBlock(), new SinceLastVisitBlock(), new VerifyQrBlock(), new SnippetBlock()
    };

    /// <summary>The amber of a near-limit mark.</summary>
    internal const string NearLimitColor = ReportInsights.NearLimitColor;
}

/// <summary>RPT.01: the body's headings with their page numbers; each line links to its heading.</summary>
internal sealed class ContentsBlock : IBlockRenderer
{
    public string Type => "contents";

    /// <summary>The headings the contents lists: top-level body headings up to the chosen level that this report draws.</summary>
    internal static List<(int Level, string Text, string Id)> Entries(ReportBlock block, ReportContext context)
    {
        var levels = (int)Math.Clamp(block.Num("levels") ?? 2, 1, 3);
        return context.Layout.Body
            .Where(b => b.Type == "heading" && !string.IsNullOrWhiteSpace(b.Id) && !ReportRenderer.LeftOut(b, context))
            .Select(b => (Level: (int)(b.Num("level") ?? 2), Text: ReportTokens.Expand(b.Str("text") ?? string.Empty, context).Trim(), b.Id))
            .Where(e => e.Level <= levels && e.Text.Length > 0)
            .ToList();
    }

    public bool IsEmpty(ReportBlock block, ReportContext context) => Entries(block, context).Count == 0;

    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var entries = Entries(block, context);
        var pageNumbers = block.Flag("pageNumbers", true) && ReportRenderer.HeadingSectionsKnown;
        // With a cover page the body's own numbering starts after it, as the page tokens do.
        var offset = context.PageSection is null ? context.PageOffset : 1;
        ReportStyle.Section(container, block.Str("title") ?? "Contents", body => body.Column(col =>
        {
            col.Spacing(3);
            var numbers = new int[4];
            foreach (var (level, text, id) in entries)
            {
                numbers[level]++;
                for (var deeper = level + 1; deeper < numbers.Length; deeper++) numbers[deeper] = 0;
                var label = string.Join(".", numbers.Skip(1).Take(level).Select(n => Math.Max(n, 1).ToString(CultureInfo.InvariantCulture)));
                var section = ReportRenderer.HeadingSection(id);
                var line = col.Item().PaddingLeft((level - 1) * 12);
                if (pageNumbers) line = line.SectionLink(section);
                line.Row(row =>
                {
                    row.RelativeItem().Text($"{label}  {text}").FontSize(level == 1 ? 9.5f : 9f);
                    if (pageNumbers)
                        row.ConstantItem(36).AlignRight().Text(t =>
                        {
                            t.DefaultTextStyle(x => x.FontColor(Muted));
                            t.BeginPageNumberOfSection(section).Format(n => n is { } page ? (page - offset).ToString(CultureInfo.CurrentCulture) : "-");
                        });
                });
            }
        }));
    }
}

/// <summary>RPT.05: a paragraph written from the results: one wording when every test passes, another when tests need attention.</summary>
internal sealed class FindingsBlock : IBlockRenderer
{
    public string Type => "findings";

    /// <summary>The narrative's text for this report: the chosen wording, then the "always" text.</summary>
    internal static string Text(ReportBlock block, ReportContext context)
    {
        var attention = ReportInsights.NeedingAttention(context).Count > 0;
        var wording = ReportTokens.Expand(block.Str(attention ? "someFail" : "allPass") ?? string.Empty, context).Trim();
        var extra = ReportTokens.Expand(block.Str("extra") ?? string.Empty, context).Trim();
        return string.Join(" ", new[] { wording, extra }.Where(s => s.Length > 0));
    }

    public bool IsEmpty(ReportBlock block, ReportContext context) => Text(block, context).Length == 0;

    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var text = Text(block, context);
        var title = block.Str("title");
        void Paragraph(IContainer c)
        {
            if (block.Str("style") == "body") c.Text(text);
            else c.Background(Fill).BorderLeft(2.5f).BorderColor(context.Layout.Styles.Accent).Padding(8).Text(text);
        }

        if (string.IsNullOrWhiteSpace(title)) Paragraph(container);
        else ReportStyle.Section(container, title, Paragraph);
    }
}

/// <summary>RPT.06: a short section per failed (or near-limit) test: result against limits, finding, recommendation, standard text and follow-up.</summary>
internal sealed class FailedTestsBlock : IBlockRenderer
{
    public string Type => "failedTests";

    internal static IReadOnlyList<TestResult> Tests(ReportBlock block, ReportContext context) =>
        block.Str("include") == "failedAndNearLimit"
            ? ReportInsights.NeedingAttention(context)
            : context.Session.Results.Where(r => r.Status == TestStatus.Fail).ToList();

    public bool IsEmpty(ReportBlock block, ReportContext context) => Tests(block, context).Count == 0;

    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var tests = Tests(block, context);
        var showFinding = block.Flag("showFinding", true);
        var showRecommendation = block.Flag("showRecommendation", true);
        var showStandard = block.Flag("showStandardText");
        var showFollowUp = block.Flag("showFollowUp", true);
        ReportStyle.Section(container, block.Str("title") ?? "Tests that need attention", body => body.Column(col =>
        {
            col.Spacing(10);
            foreach (var r in tests)
            {
                var near = r.Status != TestStatus.Fail;
                col.Item().ShowEntire().BorderLeft(2.5f).BorderColor(near ? ReportInsights.NearLimitColor : FailColor).PaddingLeft(8).Column(test =>
                {
                    test.Spacing(2);
                    test.Item().Text(t =>
                    {
                        t.Span(r.TestName).SemiBold();
                        t.Span(near ? "   " + ReportInsights.NearLimitText : "   " + r.Status).SemiBold().FontColor(near ? ReportInsights.NearLimitColor : FailColor);
                    });
                    var result = r.ResultValue is null ? null : $"{r.ResultDisplay} {r.ResultUnit}".Trim();
                    var limits = TableBlocks.LimitText(r);
                    if (result is not null || limits != "—")
                        test.Item().Text($"Result {result ?? "—"} · Limits {limits}").FontSize(8).FontColor(Muted);
                    var (finding, recommendation) = ResultInsights.SplitNotes(r.Notes);
                    if (showFinding && finding.Length > 0) test.Item().Text(t => { t.Span("Finding: ").SemiBold(); t.Span(finding); });
                    if (showRecommendation && recommendation is not null) test.Item().Text(t => { t.Span("Recommendation: ").SemiBold(); t.Span(recommendation); });
                    if (showStandard && context.StandardTexts.TryGetValue(r.TestId, out var standard))
                    {
                        test.Item().Text(standard.Finding).FontSize(8.5f);
                        if (!string.IsNullOrWhiteSpace(standard.Recommendation) && recommendation is null)
                            test.Item().Text(t => { t.Span("Recommendation: ").SemiBold(); t.Span(standard.Recommendation); });
                    }
                    if (showFollowUp && context.FollowUps.FirstOrDefault(f => string.Equals(f.TestId, r.TestId, StringComparison.OrdinalIgnoreCase)) is { } followUp)
                        test.Item().Text($"Follow-up: {(string.IsNullOrWhiteSpace(followUp.Severity) ? "No severity" : followUp.Severity)} · {(followUp.IsOpen ? "Open" : "Closed")}")
                            .FontSize(8).FontColor(Muted);
                });
            }
        }));
    }
}

/// <summary>RPT.13: what changed since the previous test session: new fails, recovered tests, follow-ups opened and closed, units added.</summary>
internal sealed class SinceLastVisitBlock : IBlockRenderer
{
    public string Type => "sinceLastVisit";

    public bool IsEmpty(ReportBlock block, ReportContext context) => context.Previous is null;

    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var title = ReportTokens.Expand(block.Str("title") ?? "Since the last visit", context).Trim();
        if (context.Previous is null)
        {
            ReportStyle.Section(container, title, body => body.Text("There is no earlier test session of this unit to compare with.").FontColor(Muted));
            return;
        }

        var changes = ReportInsights.Changes(context);
        var since = context.SinceLastVisit;
        var tiles = new List<(string Label, int Count, string Color)>
        {
            ("New fails", changes.NewFails.Count, FailColor),
            ("Recovered", changes.Recovered.Count, PassColor)
        };
        if (since is not null)
        {
            tiles.Add(("Follow-ups opened", since.FollowUpsOpened, Ink));
            tiles.Add(("Follow-ups closed", since.FollowUpsClosed, Ink));
            if (since.UnitsAdded > 0) tiles.Add(("Units added at the site", since.UnitsAdded, Ink));
        }

        ReportStyle.Section(container, title, body => body.Column(col =>
        {
            col.Spacing(6);
            col.Item().Row(row =>
            {
                row.Spacing(6);
                foreach (var (label, count, color) in tiles)
                    row.RelativeItem().Background(Fill).Padding(6).Column(tile =>
                    {
                        tile.Item().Text(label).FontSize(8).FontColor(Muted);
                        tile.Item().Text(count.ToString(CultureInfo.CurrentCulture)).FontSize(14).Bold().FontColor(count > 0 ? color : Muted);
                    });
            });
            if (!block.Flag("showLists", true)) return;
            if (changes.NewFails.Count > 0)
                col.Item().Text(t => { t.Span("New fails: ").SemiBold(); t.Span(string.Join(", ", changes.NewFails.Select(r => r.TestName))); });
            if (changes.Recovered.Count > 0)
                col.Item().Text(t => { t.Span("Recovered: ").SemiBold(); t.Span(string.Join(", ", changes.Recovered.Select(r => r.TestName))); });
        }));
    }
}

/// <summary>
/// RPT.04: a QR code a printed report can be checked with: the record link of the signed report and its verification code
/// (<see cref="RecordLinks.ReportLink"/>, scanned into the search box), or the code alone. An unsigned report prints a note instead.
/// </summary>
internal sealed class VerifyQrBlock : IBlockRenderer
{
    public string Type => "verifyQr";

    /// <summary>What the QR code holds for this report, or null when the session is not signed.</summary>
    internal static string? Payload(ReportBlock block, ReportContext context)
    {
        if (ReportVerification.Code(context.Session) is not { } code) return null;
        if (block.Str("content") == "code" || string.IsNullOrWhiteSpace(context.SessionUid))
            return $"Olympus test report {context.Session.TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} verification code {code}";
        return RecordLinks.ReportLink(context.SessionUid!, code);
    }

    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var size = (float)Math.Clamp(block.Num("size") ?? 64, 36, 160);
        var caption = ReportTokens.Expand(block.Str("caption") ?? string.Empty, context).Trim();
        var aligned = SimpleBlocks.Aligned(container, block.Str("align") ?? "right");
        if (Payload(block, context) is not { } payload)
        {
            aligned.Text("Not signed: no verification code yet").FontSize(7.5f).FontColor(Muted);
            return;
        }

        var png = QrCodes.Png(payload);
        aligned.Width(Math.Max(size, 90)).Column(col =>
        {
            col.Item().AlignCenter().Width(size).Height(size).Image(png).FitArea();
            if (caption.Length > 0) col.Item().AlignCenter().Text(caption).FontSize(7).FontColor(Muted);
        });
    }
}

/// <summary>RPT.07: a shared text (<see cref="ReportSnippets"/>): the text a published version froze, else the shared text now.</summary>
internal sealed class SnippetBlock : IBlockRenderer
{
    public string Type => "snippet";

    internal static string Text(ReportBlock block, ReportContext context)
    {
        var raw = block.Str(ReportSnippets.FrozenTextProperty);
        if (string.IsNullOrWhiteSpace(raw) && block.Str("snippet") is { } name)
            context.Snippets.TryGetValue(name.Trim(), out raw);
        return ReportTokens.Expand(raw ?? string.Empty, context).Trim();
    }

    public bool IsEmpty(ReportBlock block, ReportContext context) => Text(block, context).Length == 0;

    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var text = Text(block, context);
        if (text.Length == 0)
        {
            // A draft whose shared text is missing shows it, so it is fixed before publishing.
            container.Text(string.IsNullOrWhiteSpace(block.Str("snippet")) ? "" : $"Shared text \"{block.Str("snippet")}\" is missing").FontSize(8).FontColor(Muted);
            return;
        }

        container.Text(t =>
        {
            var style = block.Str("style");
            t.DefaultTextStyle(s => style switch
            {
                "caption" => s.FontSize(8f).FontColor(Muted),
                "small" => s.FontSize(7.5f).FontColor(Muted),
                _ => s.FontColor(Ink)
            });
            SimpleBlocks.Write(t, text, (target, value) => target.Span(value), context.PageSection, context.PageOffset);
        });
    }
}
