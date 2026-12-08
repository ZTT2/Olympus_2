using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The renderers of the blocks that print session data the way a practice's own reports do: page table, data chart, cover page.</summary>
public static class DataBlocks
{
    /// <summary>Every data block renderer, for the block registry.</summary>
    public static IReadOnlyList<IBlockRenderer> All { get; } = new IBlockRenderer[]
    {
        new PageDataBlock(),
        new DataChartBlock(),
        new CoverPageBlock()
    };
}

/// <summary>
/// A page table as the page data table block prints it: optional super-headers, the column headers and the rows of cell texts.
/// <paramref name="Spans"/>, when set, gives each cell's row span: 1 for a plain cell, n for a cell merged with the n - 1 cells under
/// it, 0 for a cell covered by the merged cell above it (not drawn).
/// </summary>
internal sealed record PrintedPageData(
    IReadOnlyList<PageDataGroupLine> Groups,
    IReadOnlyList<string> Headers,
    IReadOnlyList<bool> Wide,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    IReadOnlyList<IReadOnlyList<int>>? Spans = null);

/// <summary>
/// One input page table with chosen columns, as the practice's printed reports have it: accent header rows (super-headers, then the
/// column headers), striped rows, the values from the session's stored entries and calculated cells. A missing page or table prints nothing.
/// Options: <c>row</c> prints one row only (nothing when that row is unused), so a template can print a block per row as an Excel
/// sheet does; a column line whose id starts with <c>=</c> prints that text on every row (a fixed "Pass Criteria" column);
/// <c>hideColumnWhen</c> (<c>columnId | condition</c>) leaves a column out when its condition is true, <c>hideBlankColumns</c> when
/// every printed cell of it is blank or N/A; <c>mergeRepeated</c> merges a
/// column's equal neighbouring cells into one, and <c>mergeBlanks</c> merges a column's blank cells into the filled cell above them.
/// </summary>
internal sealed class PageDataBlock : IBlockRenderer
{
    private const string HeaderInk = "#FFFFFF";

    /// <summary>The block type "pageData".</summary>
    public string Type => "pageData";

    /// <summary>True when the page or table is missing, so nothing would print.</summary>
    public bool IsEmpty(ReportBlock block, ReportContext context) => Build(block, context) is null;

    /// <summary>Draws the table under its title; nothing when the page or table is missing.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        if (Build(block, context) is not { } table) return;
        var title = ReportTokens.Expand(block.Str("title") ?? string.Empty, context).Trim();
        var shadeBlanks = block.Flag("shadeBlanks", true);
        if (title.Length == 0) Draw(container, table, context, shadeBlanks);
        else ReportStyle.Section(container, title, body => Draw(body, table, context, shadeBlanks));
    }

    /// <summary>The printed table, or null when the session has no such page or table.</summary>
    internal static PrintedPageData? Build(ReportBlock block, ReportContext context)
    {
        var pageId = block.Str("page") ?? string.Empty;
        var tableId = block.Str("table") ?? string.Empty;
        if (context.Slots is not { } slots || !slots.TryGetValue(pageId, out var page)) return null;
        var cellLines = block.Strings("cells").Select(ReportDataLines.Column).OfType<PageDataColumnLine>().Where(l => !l.IsRowLabel).ToList();
        if (cellLines.Count > 0) return BuildCells(block, page, cellLines);
        if (!page.Tables.TryGetValue(tableId, out var table)) return null;

        var definition = table.Definition;
        var fixedRows = definition.Rows.Mode == PageRows.Fixed;
        var lines = block.Strings("columns").Select(ReportDataLines.Column).OfType<PageDataColumnLine>().ToList();
        if (lines.Count == 0)
            lines = new[] { new PageDataColumnLine(PageDataColumnLine.RowId, null, null) }
                .Concat(definition.Columns.Select(c => new PageDataColumnLine(c.Id, null, null))).ToList();

        var decimals = block.Num("decimals") is { } d ? (int?)Math.Clamp((int)d, 0, 6) : null;
        var hidden = HiddenColumns(block, context);
        var groups = block.Strings("group").Select(ReportDataLines.Group).OfType<PageDataGroupLine>().ToList();
        var columns = new List<(PageDataColumnLine Line, PageColumn? Column)>();
        var dropped = new List<int>();   // positions (among the printable columns) of the hidden ones, to shrink their super-headers
        foreach (var line in lines)
        {
            PageColumn? column = null;
            if (!line.IsRowLabel && !line.IsLiteral && (column = definition.Columns.FirstOrDefault(c => c.Id == line.Id)) is null) continue;
            if (hidden.Contains(line.Id)) { dropped.Add(columns.Count + dropped.Count); continue; }
            columns.Add((line, column));
        }
        if (dropped.Count > 0) groups = ShrinkGroups(groups, dropped);

        var headers = columns.Select(c => c.Line.Header
            ?? (c.Column is { } col ? ReportContextBuilder.WithUnit(col.Label ?? col.Id, col.Unit)
                : c.Line.IsLiteral ? string.Empty : definition.RowLabel ?? string.Empty)).ToList();
        var wide = columns.Select(c => c.Column is null || c.Column.Kind == PageColumn.Text).ToList();

        IEnumerable<int> rows = table.UsedRows;
        if (!block.Flag("skipUnusedRows", true))
        {
            var last = fixedRows ? table.RowCount : Math.Max(definition.Rows.Start ?? 0, table.UsedRows.Count > 0 ? table.UsedRows.Max : 0);
            rows = Enumerable.Range(1, Math.Max(0, last));
        }
        if (block.Num("row") is { } only)
        {
            // One row only: a block per row, as an Excel sheet prints a block per transducer. An unused row prints nothing.
            var n = (int)only;
            if (!table.UsedRows.Contains(n)) return null;
            rows = new[] { n };
        }

        var printed = new List<IReadOnlyList<string>>();
        foreach (var row in rows)
        {
            var cells = new List<string>();
            foreach (var (line, column) in columns)
            {
                if (line.IsLiteral)
                {
                    cells.Add(line.Literal);
                    continue;
                }
                if (column is null)
                {
                    cells.Add(fixedRows
                        ? definition.Rows.Labels is { } labels && row <= labels.Count ? labels[row - 1] : string.Empty
                        : row.ToString(CultureInfo.InvariantCulture));
                    continue;
                }

                var text = ReportPageData.CellText(table.Cell(column.Id, row), column.Kind, decimals ?? column.Decimals,
                    fixedRows ? PageDemoData.At(column.Defaults, row) : null, forceDecimals: decimals is not null || block.Flag("readingDecimals"));
                cells.Add(text.Length > 0 && line.Suffix is { } suffix ? text + " " + suffix : text);
            }
            printed.Add(cells);
        }

        // hideBlankColumns: a column with nothing to show (every printed cell blank or N/A, e.g. Monitor 2 on a single-monitor
        // workstation) is left out.
        var blankIds = block.Strings("hideBlankColumns").Select(x => x.Trim()).ToHashSet(StringComparer.Ordinal);
        var ids = columns.Select(c => c.Line.Id).ToList();
        var blank = Enumerable.Range(0, ids.Count).Where(i => blankIds.Contains(ids[i])
            && printed.All(r => string.IsNullOrWhiteSpace(r[i]) || string.Equals(r[i].Trim(), "N/A", StringComparison.OrdinalIgnoreCase))).ToList();
        if (blank.Count > 0 && blank.Count < ids.Count)
        {
            // Map the positions among the printed columns back to positions among all printable columns (the hidden ones included).
            var all = Enumerable.Range(0, columns.Count + dropped.Count).Where(i => !dropped.Contains(i)).ToList();
            groups = ShrinkGroups(block.Strings("group").Select(ReportDataLines.Group).OfType<PageDataGroupLine>().ToList(),
                dropped.Concat(blank.Select(i => all[i])).ToList());
            bool Keep(int i) => !blank.Contains(i);
            headers = headers.Where((_, i) => Keep(i)).ToList();
            wide = wide.Where((_, i) => Keep(i)).ToList();
            printed = printed.Select(r => (IReadOnlyList<string>)r.Where((_, i) => Keep(i)).ToList()).ToList();
            ids = ids.Where((_, i) => Keep(i)).ToList();
        }

        if (block.Flag("transpose")) return Transpose(groups, headers, printed);
        var spans = Spans(printed, ids, block.Strings("mergeRepeated"), block.Strings("mergeBlanks"));
        return new PrintedPageData(groups, headers, wide, printed, spans);
    }

    /// <summary>
    /// A table turned on its side (<c>transpose</c>), as the practice's NM sheets print a metric per row and a detector per column:
    /// the first column's cells (the row labels) become the headers, after a blank corner, and every other column becomes a row
    /// led by its header. One super-header that spanned the whole table spans the whole turned table; other super-headers are dropped.
    /// </summary>
    internal static PrintedPageData Transpose(IReadOnlyList<PageDataGroupLine> groups, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var turnedHeaders = new List<string> { string.Empty };
        turnedHeaders.AddRange(rows.Select(r => r.Count > 0 ? r[0] : string.Empty));
        var turned = new List<IReadOnlyList<string>>();
        for (var c = 1; c < headers.Count; c++)
        {
            var row = new List<string> { headers[c] };
            row.AddRange(rows.Select(r => c < r.Count ? r[c] : string.Empty));
            turned.Add(row);
        }
        var turnedGroups = groups.Count == 1 && groups[0].Span == headers.Count
            ? new List<PageDataGroupLine> { groups[0] with { Span = turnedHeaders.Count } }
            : new List<PageDataGroupLine>();
        var wide = turnedHeaders.Select((_, i) => i == 0).ToList();
        return new PrintedPageData(turnedGroups, turnedHeaders, wide, turned);
    }

    /// <summary>The ids of the columns whose <c>hideColumnWhen</c> condition is true for this test session (a condition that fails keeps the column).</summary>
    private static HashSet<string> HiddenColumns(ReportBlock block, ReportContext context)
    {
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in block.Strings("hideColumnWhen"))
        {
            if (ReportDataLines.ColumnCondition(line) is not { } rule) continue;
            if (ReportRenderer.ConditionHolds(rule.Condition, context, block, fallback: false)) hidden.Add(rule.ColumnId);
        }
        return hidden;
    }

    /// <summary>The super-headers with each hidden column taken out of the span that covered it (a span left at 0 is dropped).</summary>
    internal static List<PageDataGroupLine> ShrinkGroups(IReadOnlyList<PageDataGroupLine> groups, IReadOnlyList<int> dropped)
    {
        var result = new List<PageDataGroupLine>();
        var start = 0;
        foreach (var group in groups)
        {
            var end = start + group.Span;
            var span = group.Span - dropped.Count(i => i >= start && i < end);
            if (span > 0) result.Add(group with { Span = span });
            start = end;
        }
        return result;
    }

    /// <summary>
    /// The row span of every cell, or null when no column merges. A <c>mergeRepeated</c> column merges a run of equal, non-blank
    /// cells; a <c>mergeBlanks</c> column merges the blank cells under a filled one into it.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<int>>? Spans(IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<string> columnIds,
        IReadOnlyList<string> mergeRepeated, IReadOnlyList<string> mergeBlanks)
    {
        var repeated = mergeRepeated.Select(x => x.Trim()).ToHashSet(StringComparer.Ordinal);
        var blanks = mergeBlanks.Select(x => x.Trim()).ToHashSet(StringComparer.Ordinal);
        if (rows.Count < 2 || !columnIds.Any(id => repeated.Contains(id) || blanks.Contains(id))) return null;
        var spans = rows.Select(r => Enumerable.Repeat(1, r.Count).ToArray()).ToArray();
        for (var c = 0; c < columnIds.Count; c++)
        {
            var byValue = repeated.Contains(columnIds[c]);
            var byBlank = blanks.Contains(columnIds[c]);
            if (!byValue && !byBlank) continue;
            var top = 0;
            for (var r = 1; r < rows.Count; r++)
            {
                var above = rows[top][c];
                var here = rows[r][c];
                var joins = !string.IsNullOrWhiteSpace(above)
                            && ((byValue && string.Equals(here, above, StringComparison.Ordinal)) || (byBlank && string.IsNullOrWhiteSpace(here)));
                if (joins) { spans[top][c]++; spans[r][c] = 0; }
                else top = r;
            }
        }
        return spans;
    }

    /// <summary>
    /// Page cells (not a table) as a printed table: one row with a column per cell (cellLayout "row", the default), or a
    /// Label | Value row per cell (cellLayout "column"). Null when none of the cells exists on the page.
    /// </summary>
    private static PrintedPageData? BuildCells(ReportBlock block, PageSlots page, IReadOnlyList<PageDataColumnLine> lines)
    {
        var decimals = block.Num("decimals") is { } d ? (int?)Math.Clamp((int)d, 0, 6) : null;
        var found = new List<(string Header, string Text)>();
        foreach (var line in lines)
        {
            if (page.Definition.Cells.FirstOrDefault(c => c.Id == line.Id) is not { } cell) continue;
            var text = ReportPageData.CellText(page.Cells.TryGetValue(cell.Id, out var slot) ? slot : new CellSlot(), cell.Kind,
                decimals ?? cell.Decimals, null, forceDecimals: decimals is not null || block.Flag("readingDecimals"));
            if (text.Length > 0 && line.Suffix is { } suffix) text += " " + suffix;
            found.Add((line.Header ?? ReportContextBuilder.WithUnit(cell.Label ?? cell.Id, cell.Unit), text));
        }
        if (found.Count == 0) return null;
        var groups = block.Strings("group").Select(ReportDataLines.Group).OfType<PageDataGroupLine>().ToList();
        if (block.Str("cellLayout") == "column")
            return new PrintedPageData(groups, new[] { block.Str("labelHeader") ?? "Item", block.Str("valueHeader") ?? "Value" }, new[] { true, false },
                found.Select(f => (IReadOnlyList<string>)new[] { f.Header, f.Text }).ToList());
        return new PrintedPageData(groups, found.Select(f => f.Header).ToList(), found.Select(_ => false).ToList(),
            new IReadOnlyList<string>[] { found.Select(f => f.Text).ToList() });
    }

    /// <summary>The background of a blank cell of a printed row, as the practice's own sheets grey out what was left empty.</summary>
    internal const string BlankFill = "#D9D9D9";

    private static void Draw(IContainer container, PrintedPageData table, ReportContext context, bool shadeBlanks)
    {
        if (table.Headers.Count == 0) return;
        var accent = context.Layout.Styles.Accent;
        container.Table(t =>
        {
            t.ColumnsDefinition(cols =>
            {
                foreach (var wide in table.Wide) cols.RelativeColumn(wide ? 1.6f : 1f);
            });
            t.Header(h =>
            {
                if (table.Groups.Count > 0)
                {
                    var used = 0;
                    foreach (var group in table.Groups)
                    {
                        if (used >= table.Headers.Count) break;
                        var span = Math.Min(group.Span, table.Headers.Count - used);
                        HeaderCell(h.Cell().ColumnSpan((uint)span), accent).AlignCenter().Text(group.Header).FontSize(7.5f).SemiBold().FontColor(HeaderInk);
                        used += span;
                    }
                    for (; used < table.Headers.Count; used++) HeaderCell(h.Cell(), accent);
                }
                foreach (var header in table.Headers)
                    HeaderCell(h.Cell(), accent).AlignCenter().Text(header).FontSize(7.5f).SemiBold().FontColor(HeaderInk);
            });
            var j = 0;
            foreach (var row in table.Rows)
            {
                var shade = ++j % 2 == 0;
                for (var i = 0; i < row.Count; i++)
                {
                    var span = table.Spans?[j - 1][i] ?? 1;
                    if (span == 0) continue;   // covered by the merged cell above
                    var last = j - 1 + span == table.Rows.Count;
                    // Placed explicitly: a merged cell above would otherwise shift the automatic placement of this row.
                    var slot = t.Cell().Row((uint)j).Column((uint)(i + 1));
                    if (span > 1) slot = slot.RowSpan((uint)span);
                    if (shadeBlanks && string.IsNullOrWhiteSpace(row[i]))
                    {
                        slot.Background(BlankFill).BorderBottom(last ? 0 : 0.5f).BorderColor(ReportStyle.Rule).PaddingVertical(4).PaddingHorizontal(5).Text(string.Empty).FontSize(8);
                        continue;
                    }
                    var cell = ((IContainer)slot).Background(shade && context.Layout.Styles.TableStripe ? ReportStyle.Fill : Colors.White)
                        .BorderBottom(last ? 0 : 0.5f).BorderColor(ReportStyle.Rule).PaddingVertical(4).PaddingHorizontal(5);
                    if (span > 1) cell = cell.AlignMiddle();
                    cell.AlignCenter().Text(row[i]).FontSize(8);   // every cell centred, row labels included, as in the Excel
                }
            }
        });
    }

    private static IContainer HeaderCell(IContainer cell, string accent) =>
        cell.Background(accent).BorderBottom(0.5f).BorderColor("#FFFFFF").PaddingVertical(4).PaddingHorizontal(5);
}
