using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting.Blocks;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Services.Reporting;

/// <summary>The kind of part of an interactive report.</summary>
public enum InteractiveSectionKind
{
    /// <summary>A heading of the template: a title over the parts under it.</summary>
    Heading,

    /// <summary>A paragraph: a text, findings, shared text or notes block.</summary>
    Text,

    /// <summary>Test results: a summary table, readings or tests-that-need-attention block.</summary>
    Tests,

    /// <summary>The follow-ups of the report.</summary>
    FollowUps,

    /// <summary>A history chart with its points.</summary>
    Chart
}

/// <summary>One input of a test as the readings block prints it: label, target and entered value (with units).</summary>
public sealed record InteractiveReading(string Label, string Target, string Value);

/// <summary>One test result of an interactive report.</summary>
public sealed record InteractiveTest(
    string TestId,
    string Name,
    string? Section,
    string Status,
    string Result,
    string Limits,
    bool IsNearLimit,
    string? Finding,
    string? Recommendation,
    IReadOnlyList<InteractiveReading> Readings,
    string? FollowUp)
{
    public bool IsFailed => Status == TestStatus.Fail;
    public bool IsPass => Status is TestStatus.Pass or TestStatus.Recorded && !IsNearLimit;
    public bool IsNeutral => !IsFailed && !IsPass && !IsNearLimit;

    /// <summary>A failed test, or one near its limit: what Failed tests only keeps.</summary>
    public bool NeedsAttention => IsFailed || IsNearLimit;

    /// <summary>The status chip's words: the status, or "Near limit".</summary>
    public string StatusText => IsNearLimit && !IsFailed ? ReportInsights.NearLimitText : Status;

    /// <summary>The status chip's tone (<c>StatusBadgeCell</c> tones): Ok, Bad, Warn or Neutral.</summary>
    public string StatusTone => IsFailed ? "Bad" : IsNearLimit ? "Warn" : IsPass ? "Ok" : "Neutral";

    public bool HasDetails => Readings.Count > 0 || !string.IsNullOrWhiteSpace(Finding) || Recommendation is not null || FollowUp is not null;
}

/// <summary>The tests of one suite section in a tests part (Name null when the part is not split by section).</summary>
public sealed record InteractiveTestGroup(string? Name, IReadOnlyList<InteractiveTest> Tests);

/// <summary>One part of an interactive report, in the template's block order.</summary>
public sealed record InteractiveSection(string Id, InteractiveSectionKind Kind, string Title)
{
    public string Text { get; init; } = string.Empty;
    public IReadOnlyList<InteractiveTestGroup> Groups { get; init; } = Array.Empty<InteractiveTestGroup>();
    public IReadOnlyList<ReportFollowUp> FollowUps { get; init; } = Array.Empty<ReportFollowUp>();
    public byte[]? ChartPng { get; init; }
    public IReadOnlyList<ReportHistoryPoint> ChartPoints { get; init; } = Array.Empty<ReportHistoryPoint>();

    public IEnumerable<InteractiveTest> Tests => Groups.SelectMany(g => g.Tests);
}

/// <summary>
/// RPT.19: a test report as an on-screen, interactive report: the same published template version and the same report context the
/// PDF is made from (<see cref="ReportContextBuilder"/>), with the same blocks left out (a block's <c>when</c>, internal blocks in a
/// client copy, empty blocks that hide). No report content is copied: the parts read the block renderers' own rows and texts.
/// Blocks that only make sense on paper (pictures, QR code, page layout) stay in the PDF; <see cref="PdfOnlyCount"/> counts them.
/// </summary>
public sealed record InteractiveReport(
    string Title,
    string Subtitle,
    string OverallResult,
    string? SignedLine,
    IReadOnlyList<InteractiveSection> Sections,
    int PdfOnlyCount)
{
    /// <summary>Block types drawn only for the page (layout, letterhead, the signature picture): neither shown nor counted.</summary>
    private static readonly HashSet<string> PageOnly = new(StringComparer.Ordinal)
        { "spacer", "rule", "pageBreak", "letterhead", "resultBadge", "signature", "coverPage", "contents", "columns" };

    public IEnumerable<InteractiveTest> AllTests => Sections.SelectMany(s => s.Tests);

    /// <summary>
    /// Makes the interactive report of a test session from its template version (null means Standard version 1), with the context
    /// the PDF uses. Call it on the UI thread, as <see cref="TestReportService.GeneratePdfAsync"/>.
    /// </summary>
    public static async Task<InteractiveReport> CreateAsync(Sites site, Units unit, TestSession session, RenderOptions options, CancellationToken ct)
    {
        session = StoredReport.InPlaceOf(session).Session;
        var layout = ReportTemplateManager.LayoutFor(session.TemplateVersionID);
        var context = await ReportContextBuilder.CreateAsync(site, unit, session, layout, ct);
        return Build(layout, context, options);
    }

    /// <summary>Builds the interactive report of a prepared context: pure, no database access.</summary>
    public static InteractiveReport Build(ReportLayout layout, ReportContext context, RenderOptions options)
    {
        var ctx = ReportPageData.Prepare(context with { Layout = layout, Options = options }, layout);
        var sections = new List<InteractiveSection>();
        var pdfOnly = 0;
        foreach (var block in Flatten(layout.Body, ctx))
        {
            if (PageOnly.Contains(block.Type)) continue;
            var section = SectionOf(block, ctx);
            if (section is null)
            {
                pdfOnly++;
                continue;
            }

            if (!IsEmpty(section)) sections.Add(section);
        }

        var session = ctx.Session;
        var signed = session.IsSigned
            ? $"Signed by {session.SignedBy}{(session.SignedDate is { } d ? " on " + d.ToString("d", CultureInfo.CurrentCulture) : string.Empty)}"
            : null;
        return new InteractiveReport(
            $"{session.TestType} · {session.TestDate.ToString("d", CultureInfo.CurrentCulture)}",
            $"{ctx.Site.Name} · {ExportService.UnitLabel(ctx.Unit)}",
            string.IsNullOrWhiteSpace(session.OverallResult) ? TestStatus.Incomplete : session.OverallResult!,
            signed,
            sections,
            pdfOnly);
    }

    /// <summary>The body's blocks in reading order (a columns block's cells one after another), without those the PDF leaves out.</summary>
    private static IEnumerable<ReportBlock> Flatten(IEnumerable<ReportBlock> blocks, ReportContext context)
    {
        foreach (var block in blocks)
        {
            if (ReportRenderer.LeftOut(block, context)) continue;
            if (block.Children is { } cells)
            {
                foreach (var child in Flatten(cells.SelectMany(c => c), context)) yield return child;
                continue;
            }

            yield return block;
        }
    }

    private static bool IsEmpty(InteractiveSection section) => section.Kind switch
    {
        InteractiveSectionKind.Heading or InteractiveSectionKind.Text => string.IsNullOrWhiteSpace(section.Text),
        InteractiveSectionKind.Tests => !section.Tests.Any(),
        InteractiveSectionKind.FollowUps => section.FollowUps.Count == 0,
        InteractiveSectionKind.Chart => section.ChartPng is null && section.ChartPoints.Count == 0,
        _ => false
    };

    /// <summary>The part a block becomes on screen; null for a block that is only in the PDF.</summary>
    private static InteractiveSection? SectionOf(ReportBlock block, ReportContext context)
    {
        var title = block.Str("title");
        switch (block.Type)
        {
            case "heading":
                var heading = ReportTokens.Expand(block.Str("text") ?? string.Empty, context).Trim();
                return new InteractiveSection(block.Id, InteractiveSectionKind.Heading, heading) { Text = heading };
            case "text":
                return new InteractiveSection(block.Id, InteractiveSectionKind.Text, title ?? string.Empty)
                    { Text = ReportTokens.Expand(block.Str("text") ?? string.Empty, context).Trim() };
            case "findings":
                return new InteractiveSection(block.Id, InteractiveSectionKind.Text, title ?? "Findings") { Text = FindingsBlock.Text(block, context) };
            case "snippet":
                return new InteractiveSection(block.Id, InteractiveSectionKind.Text, title ?? string.Empty) { Text = SnippetBlock.Text(block, context) };
            case "notes":
                return new InteractiveSection(block.Id, InteractiveSectionKind.Text, title ?? "Notes") { Text = context.Session.Notes?.Trim() ?? string.Empty };
            case "summaryTable":
                return TestsSection(block, title ?? "Results", SummaryTableBlock.Rows(block, context), context, withReadings: false);
            case "readings":
                return TestsSection(block, title ?? "Readings", ReadingsBlock.Entries(block, context), context, withReadings: true);
            case "failedTests":
                return TestsSection(block, title ?? "Tests that need attention", FailedTestsBlock.Tests(block, context), context, withReadings: false);
            case "followUps":
                return new InteractiveSection(block.Id, InteractiveSectionKind.FollowUps, title ?? "Follow-ups") { FollowUps = FollowUpsBlock.Items(block, context) };
            case "chart":
                context.Bitmaps.TryGetValue("chart:" + block.Id, out var png);
                context.History.TryGetValue(block.Id, out var points);
                return new InteractiveSection(block.Id, InteractiveSectionKind.Chart, title ?? "Trend")
                    { ChartPng = png, ChartPoints = points ?? Array.Empty<ReportHistoryPoint>() };
            default:
                return null;
        }
    }

    private static InteractiveSection TestsSection(ReportBlock block, string title, IReadOnlyList<TestResult> results, ReportContext context, bool withReadings)
    {
        var tests = results.Select(r => TestOf(r, context, withReadings)).ToList();
        var sections = tests.Select(t => t.Section).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        IReadOnlyList<InteractiveTestGroup> groups = sections.Count > 1
            ? tests.GroupBy(t => t.Section ?? "Other", StringComparer.OrdinalIgnoreCase)
                .Select(g => new InteractiveTestGroup(g.Key, g.ToList())).ToList()
            : new[] { new InteractiveTestGroup(null, tests) };
        return new InteractiveSection(block.Id, InteractiveSectionKind.Tests, title) { Groups = groups };
    }

    private static InteractiveTest TestOf(TestResult r, ReportContext context, bool withReadings)
    {
        var (finding, recommendation) = ResultInsights.SplitNotes(r.Notes);
        var readings = withReadings
            ? TableBlocks.ReadingRows(r, context.Protocol?.Find(r.TestId), context.Suite).Select(x => new InteractiveReading(x.Label, x.Target, x.Value)).ToList()
            : new List<InteractiveReading>();
        var followUp = context.FollowUps.FirstOrDefault(f => string.Equals(f.TestId, r.TestId, StringComparison.OrdinalIgnoreCase)) is { } f
            ? $"{(string.IsNullOrWhiteSpace(f.Severity) ? "No severity" : f.Severity)} · {(f.IsOpen ? "Open" : "Closed")}"
            : null;
        var result = r.MissingFeature is { } missing ? UnitFeatures.NotApplicableText(missing) : r.ResultValue is null ? "—" : SummaryTableBlock.ResultText(r);
        return new InteractiveTest(r.TestId, r.TestName, r.Section, r.Status, result, TableBlocks.LimitText(r),
            ReportInsights.IsNearLimit(r, context), finding.Length > 0 ? finding : null, recommendation, readings, followUp);
    }
}
