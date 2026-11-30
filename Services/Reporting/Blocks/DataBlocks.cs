using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using QuestPDF.Fluent;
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

/// <summary>A page table as the page data table block prints it: optional super-headers, the column headers and the rows of cell texts.</summary>
internal sealed record PrintedPageData(
    IReadOnlyList<PageDataGroupLine> Groups,
    IReadOnlyList<string> Headers,
    IReadOnlyList<bool> Wide,
    IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>
/// One input page table with chosen columns, as the practice's printed reports have it: accent header rows (super-headers, then the
/// column headers), striped rows, the values from the session's stored entries and calculated cells. A missing page or table prints nothing.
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
        var columns = new List<(PageDataColumnLine Line, PageColumn? Column)>();
        foreach (var line in lines)
        {
            if (line.IsRowLabel) { columns.Add((line, null)); continue; }
            if (definition.Columns.FirstOrDefault(c => c.Id == line.Id) is { } column) columns.Add((line, column));
        }

        var headers = columns.Select(c => c.Line.Header
            ?? (c.Column is { } col ? ReportContextBuilder.WithUnit(col.Label ?? col.Id, col.Unit) : definition.RowLabel ?? string.Empty)).ToList();
        var wide = columns.Select(c => c.Column is null || c.Column.Kind == PageColumn.Text).ToList();

        IEnumerable<int> rows = table.UsedRows;
        if (!block.Flag("skipUnusedRows", true))
        {
            var last = fixedRows ? table.RowCount : Math.Max(definition.Rows.Start ?? 0, table.UsedRows.Count > 0 ? table.UsedRows.Max : 0);
            rows = Enumerable.Range(1, Math.Max(0, last));
        }

        var printed = new List<IReadOnlyList<string>>();
        foreach (var row in rows)
        {
            var cells = new List<string>();
            foreach (var (line, column) in columns)
            {
                if (column is null)
                {
                    cells.Add(fixedRows
                        ? definition.Rows.Labels is { } labels && row <= labels.Count ? labels[row - 1] : string.Empty
                        : row.ToString(CultureInfo.InvariantCulture));
                    continue;
                }

                var text = ReportPageData.CellText(table.Cell(column.Id, row), column.Kind, decimals ?? column.Decimals,
                    fixedRows ? PageDemoData.At(column.Defaults, row) : null, forceDecimals: decimals is not null);
                cells.Add(text.Length > 0 && line.Suffix is { } suffix ? text + " " + suffix : text);
            }
            printed.Add(cells);
        }

        var groups = block.Strings("group").Select(ReportDataLines.Group).OfType<PageDataGroupLine>().ToList();
        return new PrintedPageData(groups, headers, wide, printed);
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
                decimals ?? cell.Decimals, null, forceDecimals: decimals is not null);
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
                var last = j == table.Rows.Count;
                for (var i = 0; i < row.Count; i++)
                {
                    if (shadeBlanks && string.IsNullOrWhiteSpace(row[i]))
                    {
                        t.Cell().Background(BlankFill).BorderBottom(last ? 0 : 0.5f).BorderColor(ReportStyle.Rule).PaddingVertical(4).PaddingHorizontal(5).Text(string.Empty).FontSize(8);
                        continue;
                    }
                    var cell = ReportStyle.Cell(t, shade, context, last);
                    cell.AlignCenter().Text(row[i]).FontSize(8);   // every cell centred, row labels included, as in the Excel
                }
            }
        });
    }

    private static IContainer HeaderCell(IContainer cell, string accent) =>
        cell.Background(accent).BorderBottom(0.5f).BorderColor("#FFFFFF").PaddingVertical(4).PaddingHorizontal(5);
}
