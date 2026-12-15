using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>
/// The line under a block of a test report that shows values of an imported test (Q37): a previous column, what changed since the last
/// visit, a text that names the previous visit, or a trend chart. It says that those values were not measured in Olympus, who imported
/// them and when, so a report never passes them off as Olympus's own.
/// </summary>
internal static class ImportedMarks
{
    /// <summary>Draws the block, with the line under it when the block shows imported values.</summary>
    public static void Compose(IContainer container, IBlockRenderer renderer, ReportBlock block, ReportContext context)
    {
        if (NoteFor(block, context) is not { } note)
        {
            renderer.Compose(container, block, context);
            return;
        }

        container.Column(col =>
        {
            col.Item().Element(c => renderer.Compose(c, block, context));
            col.Item().PaddingTop(3).Text(note).FontSize(7.5f).FontColor(ReportStyle.Muted);
        });
    }

    /// <summary>The line for this block, or null when it shows no imported value.</summary>
    public static string? NoteFor(ReportBlock block, ReportContext context)
    {
        if (block.Type == "chart")
            return context.History.TryGetValue(block.Id, out var points) ? ChartNote(points) : null;
        return context.Previous is { IsImported: true } previous && ShowsPrevious(block, context) ? PreviousNote(previous) : null;
    }

    /// <summary>"The previous values (2021-03-04) were not measured in Olympus. Imported by Dr Test on 2026-12-15."</summary>
    internal static string PreviousNote(TestSession previous) =>
        $"The previous values ({previous.TestDate.ToIsoDay()}) were not measured in Olympus. {previous.ImportedText}.";

    /// <summary>The line of a trend with imported points, which the chart draws as grey squares; null without one.</summary>
    internal static string? ChartNote(IReadOnlyList<ReportHistoryPoint> points)
    {
        var marks = points.Where(p => p.ImportedText is not null).Select(p => p.ImportedText!).Distinct().ToList();
        return marks.Count == 0 ? null : $"The grey squares were not measured in Olympus. {string.Join(". ", marks)}.";
    }

    private static bool ShowsPrevious(ReportBlock block, ReportContext context) => block.Type switch
    {
        // Without a columns list the table prints its default columns, which hold no previous value.
        "summaryTable" => block.Strings("columns").Any(c => c.Trim().ToLowerInvariant() is "previous" or "change"),
        "readings" => block.Flag("showPrevious"),
        "sinceLastVisit" => true,
        "findings" => Uses(block.Str("someFail")) || Uses(block.Str("allPass")) || Uses(block.Str("extra")),
        "text" or "heading" => Uses(block.Str("text")),
        "snippet" => Uses(block.Str(ReportSnippets.FrozenTextProperty).NullIfBlank() ?? (block.Str("snippet") is { } name ? context.Snippets.GetValueOrDefault(name.Trim()) : null)),
        _ => false
    };

    private static bool Uses(string? text) =>
        text is not null && new[] { "{previous.", "{findings.worst", "{findings.newFail", "{findings.recovered" }.Any(t => text.Contains(t, StringComparison.Ordinal));
}
