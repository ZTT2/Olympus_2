using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// Which page of a rendered test report each top-level body block starts on, for the report designer's page-break markers.
/// It is built from the text of each page (<see cref="PdfText.PageTexts"/>) of a PDF made with <see cref="RenderOptions.Anchors"/>
/// set, where every top-level body block carries the hidden marker <c>@@blockId@@</c>, and from the layout the PDF was made from.
/// A block with no marker (left out by its <c>when</c>, the client copy or hide-when-empty, or a page break, which carries none) has no page.
/// Nothing here throws: an unknown block id gives null or an empty list.
/// </summary>
public sealed class PageMap
{
    private readonly Dictionary<string, List<int>> _pages;
    private readonly List<string> _order;           // ids of the blocks that have a marker, in layout order
    private readonly HashSet<string> _breakBefore;  // ids of the anchored blocks that follow a page break block in the layout

    private PageMap(int pageCount, Dictionary<string, List<int>> pages, List<string> order, HashSet<string> breakBefore)
    {
        PageCount = pageCount;
        _pages = pages;
        _order = order;
        _breakBefore = breakBefore;
    }

    /// <summary>The number of pages of the report.</summary>
    public int PageCount { get; }

    /// <summary>The marker text drawn for a block: <c>@@id@@</c>. Plain ASCII, because the report font has no glyph for brackets and symbols.</summary>
    public static string MarkerFor(string blockId) => "@@" + blockId + "@@";

    /// <summary>
    /// Finds the marker of each top-level body block of <paramref name="layout"/> in the page texts. A marker is matched whole, so
    /// <c>@@b1@@</c> is never found inside <c>@@b12@@</c>; white space in the extracted text (line breaks around the 1 pt marker) is ignored.
    /// </summary>
    public static PageMap From(IReadOnlyList<string> pageTexts, ReportLayout layout)
    {
        var texts = pageTexts ?? Array.Empty<string>();
        var squeezed = texts.Select(t => Regex.Replace(t ?? string.Empty, @"\s+", string.Empty)).ToList();
        var pages = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var order = new List<string>();
        var breakBefore = new HashSet<string>(StringComparer.Ordinal);
        var breakSeen = false;

        foreach (var block in layout?.Body ?? new List<ReportBlock>())
        {
            if (block is null) continue;
            if (string.Equals(block.Type, "pageBreak", StringComparison.Ordinal))
            {
                breakSeen = true;
                continue;
            }

            var id = block.Id;
            if (string.IsNullOrWhiteSpace(id) || pages.ContainsKey(id))
            {
                continue;
            }

            var marker = Regex.Replace(MarkerFor(id), @"\s+", string.Empty);
            var found = new List<int>();
            for (var i = 0; i < squeezed.Count; i++)
                if (squeezed[i].Contains(marker, StringComparison.Ordinal)) found.Add(i + 1);

            if (found.Count > 0)
            {
                pages[id] = found;
                order.Add(id);
                if (breakSeen) breakBefore.Add(id);
                breakSeen = false;
            }
        }

        return new PageMap(texts.Count, pages, order, breakBefore);
    }

    /// <summary>The page (counted from 1) the block starts on, or null when the block has no marker (it was not drawn).</summary>
    public int? FirstPage(string blockId) =>
        blockId is not null && _pages.TryGetValue(blockId, out var found) ? found[0] : null;

    /// <summary>Every page the block's marker was found on, normally just its first page. Empty when the block has no marker.</summary>
    public IReadOnlyList<int> Pages(string blockId) =>
        blockId is not null && _pages.TryGetValue(blockId, out var found) ? found : Array.Empty<int>();

    /// <summary>
    /// The page the block ends on, as far as the markers tell. The marker is drawn once, on the block's first page, so the end is worked out
    /// from the next marked block: if that block starts on a later page and was put there by a page break block, the block ends on the page
    /// before it; if it starts on a later page without a page break, the block is taken to run onto that page (it may in fact have ended
    /// just before, with the next block pushed whole onto the new page); if it starts on the same page, the block ends on its first page.
    /// The last marked block ends on <see cref="PageCount"/>. Null when the block has no marker.
    /// </summary>
    public int? LastPage(string blockId)
    {
        if (FirstPage(blockId) is not { } first) return null;
        var index = _order.IndexOf(blockId);
        if (index < 0) return null;
        if (index == _order.Count - 1) return Math.Max(first, PageCount);

        var nextId = _order[index + 1];
        var next = _pages[nextId][0];
        if (next <= first) return first;
        return _breakBefore.Contains(nextId) ? Math.Max(first, next - 1) : next;
    }

    /// <summary>True when the block runs over a page break: its last page is after its first (the canvas shows "continues on page N").</summary>
    public bool SpansPages(string blockId) =>
        FirstPage(blockId) is { } first && LastPage(blockId) is { } last && last > first;

    /// <summary>The marked blocks that start on a page, in layout order. Empty for a page with none (for example a page a long block runs through).</summary>
    public IReadOnlyList<string> BlocksStartingOn(int page) =>
        _order.Where(id => _pages[id][0] == page).ToList();

    /// <summary>True when the block is the first marked block to start on its page (the canvas shows "Page N" above it).</summary>
    public bool IsFirstOnPage(string blockId) =>
        FirstPage(blockId) is { } first && BlocksStartingOn(first) is { Count: > 0 } starting && starting[0] == blockId;
}
