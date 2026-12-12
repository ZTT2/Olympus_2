using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using static Olympus_2.Services.Reporting.Blocks.ReportStyle;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>RPT.18: the blocks of the template kinds (dose report, annual summary): the Document Table.</summary>
public static class DocumentBlocks
{
    /// <summary>The renderers of this file, for the block registry.</summary>
    public static IReadOnlyList<IBlockRenderer> All { get; } = new IBlockRenderer[] { new DocumentTableBlock() };
}

/// <summary>
/// A table of a dose report or annual summary (<see cref="ReportContext.DocumentTables"/>) in one of six styles: a table with a header
/// row, label and value rows (facts), plain lines (list), larger semi-bold lines (emphasis), one tile per row (label, value, note) and
/// small muted lines (note). Cells the table marks print in the fail colour.
/// </summary>
internal sealed class DocumentTableBlock : IBlockRenderer
{
    public string Type => "documentTable";

    internal static ReportDocumentTable? TableOf(ReportBlock block, ReportContext context) =>
        block.Str("table") is { } name && context.DocumentTables.TryGetValue(name, out var table) ? table : null;

    public bool IsEmpty(ReportBlock block, ReportContext context) => TableOf(block, context) is not { Rows.Count: > 0 };

    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var table = TableOf(block, context);
        var title = block.Str("title");
        void Body(IContainer c)
        {
            if (table is not { Rows.Count: > 0 })
            {
                c.Text(table?.EmptyText ?? "Nothing to show.").FontColor(Muted);
                return;
            }

            switch (block.Str("style"))
            {
                case "facts": Facts(c, table); break;
                case "list": Lines(c, table, emphasis: false, note: false); break;
                case "emphasis": Lines(c, table, emphasis: true, note: false); break;
                case "note": Lines(c, table, emphasis: false, note: true); break;
                case "tiles": Tiles(c, table); break;
                default: Grid(c, table, context); break;
            }
        }

        if (string.IsNullOrWhiteSpace(title)) Body(container);
        else Section(container, ReportTokens.Expand(title, context), Body);
    }

    private static bool IsWarn(ReportDocumentTable table, int row, int column) => table.Warn.Contains((row, column));

    private static string CellText(IReadOnlyList<string> row, int column) => column < row.Count ? row[column] : string.Empty;

    private static void Grid(IContainer container, ReportDocumentTable table, ReportContext context) => container.Table(t =>
    {
        var columns = Math.Max(table.Headers.Count, table.Rows.Max(r => r.Count));
        t.ColumnsDefinition(c =>
        {
            for (var i = 0; i < columns; i++)
                c.RelativeColumn((float)(table.Widths is { } widths && i < widths.Count && widths[i] > 0 ? widths[i] : 1));
        });
        t.Header(h =>
        {
            for (var i = 0; i < columns; i++) h.Cell().Element(HeaderCell).Text(CellText(table.Headers, i)).SemiBold();
        });
        for (var r = 0; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            for (var i = 0; i < columns; i++)
            {
                var text = Cell(t, r % 2 == 1, context, r == table.Rows.Count - 1).Text(CellText(row, i));
                if (IsWarn(table, r, i)) text.FontColor(FailColor);
            }
        }
    });

    private static void Facts(IContainer container, ReportDocumentTable table) => container.Table(t =>
    {
        t.ColumnsDefinition(c =>
        {
            c.ConstantColumn(110);
            c.RelativeColumn();
        });
        for (var r = 0; r < table.Rows.Count; r++)
        {
            t.Cell().PaddingVertical(2).Text(CellText(table.Rows[r], 0)).FontColor(Muted);
            var value = t.Cell().PaddingVertical(2).Text(CellText(table.Rows[r], 1));
            if (IsWarn(table, r, 1)) value.FontColor(FailColor);
        }
    });

    private static void Lines(IContainer container, ReportDocumentTable table, bool emphasis, bool note) => container.Column(col =>
    {
        for (var r = 0; r < table.Rows.Count; r++)
        {
            var text = col.Item().PaddingTop(r == 0 ? 0 : 2).Text(string.Join(" · ", table.Rows[r].Where(c => c.Length > 0)));
            if (emphasis) text.SemiBold().FontSize(10);
            if (note) text.FontSize(8.5f).FontColor(Muted);
            if (Enumerable.Range(0, table.Rows[r].Count).Any(c => IsWarn(table, r, c))) text.FontColor(FailColor);
        }
    });

    private static void Tiles(IContainer container, ReportDocumentTable table) => container.Row(row =>
    {
        row.Spacing(8);
        for (var r = 0; r < table.Rows.Count; r++)
        {
            var cells = table.Rows[r];
            var index = r;
            row.RelativeItem().Border(0.75f).BorderColor(Rule).Padding(6).Column(c =>
            {
                c.Item().Text(CellText(cells, 0)).FontSize(7.5f).FontColor(Muted);
                var value = c.Item().Text(CellText(cells, 1)).FontSize(14).SemiBold();
                if (IsWarn(table, index, 1)) value.FontColor(FailColor);
                if (CellText(cells, 2) is { Length: > 0 } note) c.Item().Text(note).FontSize(7).FontColor(Muted);
            });
        }
    });
}
