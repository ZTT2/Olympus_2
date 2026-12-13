using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Services.Reporting;

/// <summary>What the batch check found in one rendered report (RPT.15).</summary>
public enum BatchCheckIssueKind
{
    /// <summary>A page ends by itself after a block that does not flow over pages.</summary>
    Overflow,

    /// <summary>A block is printed although it has nothing to show (and is not set to hide then).</summary>
    EmptyBlock,

    /// <summary>A token is printed as typed, because the report does not know it.</summary>
    UnknownToken,

    /// <summary>The report is much longer or shorter than most of the others.</summary>
    PageCountJump,

    /// <summary>The report could not be made.</summary>
    Failed
}

/// <summary>One finding of the batch check, with the text the result list shows (such as "Empty block: Key Images").</summary>
public sealed record BatchCheckIssue(BatchCheckIssueKind Kind, string Text);

/// <summary>A test session the batch check renders the draft for: its id and the "site · unit · date" label.</summary>
public sealed record BatchCheckSession(int SessionId, string Label);

/// <summary>The batch check of one test session: its label, the page count (0 when it failed) and the findings (none when it is fine).</summary>
public sealed record BatchCheckResult(int SessionId, string Label, int PageCount, IReadOnlyList<BatchCheckIssue> Issues)
{
    /// <summary>True when nothing was found.</summary>
    public bool IsOk => Issues.Count == 0;
}

/// <summary>
/// The batch check of a draft template (RPT.15): renders the client copy for each of the latest Complete test sessions of the template's
/// modality and lists the ones with a page that ends by itself after a block that does not flow, a printed empty block, a token printed as
/// typed, or a page count far from the others. Advice only: it never blocks publishing.
/// </summary>
public static class TemplateBatchCheck
{
    /// <summary>How many of the latest Complete test sessions are checked.</summary>
    public const int SessionCount = 20;

    /// <summary>The block types that run over pages as a matter of course (long tables and lists), so a page ending in them is no finding.</summary>
    private static readonly HashSet<string> FlowingTypes = new(StringComparer.Ordinal)
    {
        "summaryTable", "readings", "pageData", "notes", "instruments", "followUps", "failedTests", "contents"
    };

    private static readonly Regex LeftoverToken = new(@"\{([A-Za-z][A-Za-z0-9_.]*)\}", RegexOptions.Compiled);

    /// <summary>
    /// Renders the draft for every session in turn (the context is built by <paramref name="buildContext"/>; the render runs on the thread
    /// pool), inspects each report and then marks the page-count jumps. A session that fails gets one <see cref="BatchCheckIssueKind.Failed"/>
    /// finding; the others still run. <paramref name="progress"/> gets the number of sessions done.
    /// </summary>
    public static async Task<IReadOnlyList<BatchCheckResult>> RunAsync(ReportLayout layout, IReadOnlyList<BatchCheckSession> sessions,
        Func<BatchCheckSession, ReportLayout, CancellationToken, Task<ReportContext>> buildContext,
        Func<ReportLayout, ReportContext, RenderOptions, byte[]>? render = null, Func<byte[], IReadOnlyList<string>>? pageTexts = null,
        IProgress<int>? progress = null, CancellationToken ct = default)
    {
        render ??= ReportRenderer.Render;
        pageTexts ??= PdfText.PageTexts;
        var options = new RenderOptions(ClientCopy: true, Anchors: true);
        var results = new List<BatchCheckResult>();
        foreach (var session in sessions)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var context = await buildContext(session, layout, ct);
                var (texts, prepared) = await Task.Run(() =>
                {
                    var pdf = render(layout, context, options);
                    return (pageTexts(pdf), ReportPageData.Prepare(context with { Layout = layout, Options = options }, layout));
                }, ct);
                results.Add(new BatchCheckResult(session.SessionId, session.Label, texts.Count, Inspect(layout, prepared, texts)));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                LogService.Warn($"The batch check could not render test session {session.SessionId}.", ex);
                results.Add(new BatchCheckResult(session.SessionId, session.Label, 0,
                    new[] { new BatchCheckIssue(BatchCheckIssueKind.Failed, "The report could not be made: " + ex.Message) }));
            }

            progress?.Report(results.Count);
        }

        return MarkPageJumps(results);
    }

    /// <summary>
    /// The findings in one rendered report: <paramref name="context"/> is the context the renderer used (prepared, with the layout and the
    /// options), <paramref name="pageTexts"/> the text of each page of a PDF made with anchors.
    /// </summary>
    public static IReadOnlyList<BatchCheckIssue> Inspect(ReportLayout layout, ReportContext context, IReadOnlyList<string> pageTexts)
    {
        var issues = new List<BatchCheckIssue>();

        var map = PageMap.From(pageTexts, layout);
        var byId = layout.Body.Where(b => !string.IsNullOrWhiteSpace(b.Id)).GroupBy(b => b.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var end in PageOverflow.Compute(layout, map))
        {
            if (!byId.TryGetValue(end.AfterBlockId, out var block) || FlowingTypes.Contains(block.Type)) continue;
            issues.Add(new BatchCheckIssue(BatchCheckIssueKind.Overflow, $"Page {end.PdfPage} ends by itself after the {LabelOf(block)} block"));
        }

        foreach (var block in EmptyShown(layout, context))
            issues.Add(new BatchCheckIssue(BatchCheckIssueKind.EmptyBlock, $"Empty block: {LabelOf(block)}"));

        var tokens = pageTexts.SelectMany(t => LeftoverToken.Matches(t ?? string.Empty).Select(m => m.Value)).Distinct(StringComparer.Ordinal);
        foreach (var token in tokens)
            issues.Add(new BatchCheckIssue(BatchCheckIssueKind.UnknownToken, $"Unknown token {token}"));

        return issues;
    }

    /// <summary>
    /// Adds a <see cref="BatchCheckIssueKind.PageCountJump"/> finding to each report whose page count is at least two pages and a third away
    /// from the median of the reports that were made. Fewer than three made reports give no jumps.
    /// </summary>
    public static IReadOnlyList<BatchCheckResult> MarkPageJumps(IReadOnlyList<BatchCheckResult> results)
    {
        var counts = results.Where(r => r.PageCount > 0).Select(r => r.PageCount).OrderBy(c => c).ToList();
        if (counts.Count < 3) return results;
        var median = counts[counts.Count / 2];
        return results.Select(r =>
        {
            if (r.PageCount == 0) return r;
            var difference = Math.Abs(r.PageCount - median);
            if (difference < 2 || difference * 3 < median) return r;
            var issue = new BatchCheckIssue(BatchCheckIssueKind.PageCountJump,
                $"{r.PageCount.Plural("page")}; most have {median.ToString(CultureInfo.CurrentCulture)}");
            return r with { Issues = r.Issues.Append(issue).ToList() };
        }).ToList();
    }

    /// <summary>The blocks, nested ones included, that are drawn although they have nothing to show (not hidden by a condition, the client copy or hide-when-empty).</summary>
    internal static IReadOnlyList<ReportBlock> EmptyShown(ReportLayout layout, ReportContext context)
    {
        var found = new List<ReportBlock>();

        void Walk(IEnumerable<ReportBlock> blocks)
        {
            foreach (var block in blocks)
            {
                if (block is null || ReportRenderer.LeftOut(block, context)) continue;
                if (block.Children is { } cells) Walk(cells.SelectMany(c => c));
                if (!BlockRenderers.ByType.TryGetValue(block.Type, out var renderer)) continue;
                try
                {
                    if (renderer.IsEmpty(block, context)) found.Add(block);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    LogService.Warn($"The batch check could not tell whether the {block.Type} block is empty.", ex);
                }
            }
        }

        Walk(layout.Body);
        return found;
    }

    private static string LabelOf(ReportBlock block) => BlockCatalogue.Find(block.Type)?.Label ?? block.Type;
}
