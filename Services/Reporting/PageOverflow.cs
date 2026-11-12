using System;
using System.Collections.Generic;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Services.Reporting;

/// <summary>A place where a PDF page ends by itself (not at a Page Break block): after the top-level body block <paramref name="AfterBlockId"/>.</summary>
/// <param name="AfterBlockId">The top-level body block the page end is drawn after (the page may in fact end inside that block).</param>
/// <param name="PdfPage">The PDF page (from 1) that ends here.</param>
public sealed record PdfPageEnd(string AfterBlockId, int PdfPage);

/// <summary>
/// Where the content of a canvas sheet runs past the paper in the real PDF, worked out from a <see cref="PageMap"/> (exact, from the
/// last preview render, at block granularity). Pure; nothing here throws.
/// </summary>
public static class PageOverflow
{
    /// <summary>
    /// For each pair of neighbouring marked top-level body blocks A and B, the PDF pages from A's first page up to the page before B's
    /// start end after A, except the page a Page Break between them ends on purpose. After the last marked block, the pages up to the
    /// last page end after it. A block with no marker (hidden by its condition, say) is skipped. No map gives no ends.
    /// </summary>
    public static IReadOnlyList<PdfPageEnd> Compute(ReportLayout? layout, PageMap? map)
    {
        var result = new List<PdfPageEnd>();
        if (layout is null || map is null) return result;

        string? previous = null;
        var breakSince = false;
        foreach (var block in layout.Body)
        {
            if (block is null) continue;
            if (string.Equals(block.Type, "pageBreak", StringComparison.Ordinal))
            {
                breakSince = true;
                continue;
            }

            if (string.IsNullOrWhiteSpace(block.Id) || map.FirstPage(block.Id) is not { } start) continue;
            if (previous is not null) AddEnds(result, map, previous, start - 1, breakSince);
            previous = block.Id;
            breakSince = false;
        }

        if (previous is not null) AddEnds(result, map, previous, map.PageCount - 1, breakSince);
        return result;
    }

    /// <summary>Adds the ends of the pages from the block's first page to <paramref name="lastEndingPage"/>; with a Page Break after the block, the last of them is the break's own.</summary>
    private static void AddEnds(List<PdfPageEnd> result, PageMap map, string blockId, int lastEndingPage, bool breakAfter)
    {
        if (map.FirstPage(blockId) is not { } first) return;
        var last = breakAfter ? lastEndingPage - 1 : lastEndingPage;
        for (var page = first; page <= last; page++) result.Add(new PdfPageEnd(blockId, page));
    }
}
