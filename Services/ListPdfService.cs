using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Lists;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// Print any list (QOL Q54): the list as shown, as a PDF on the practice letterhead: its title, its filters, its sort, the number of
/// rows and the date over a table with the shown columns. The header row repeats on every page; the page is landscape when the
/// columns are wide. Draws a <see cref="ListSnapshot"/> only; call it on the pool.
/// </summary>
public static class ListPdfService
{
    /// <summary>More columns than this, or more text across them than <see cref="WideTextLimit"/> characters, print landscape.</summary>
    public const int WideColumnLimit = 6;

    public const int WideTextLimit = 90;

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string HeaderFill = "#F4F4F5";
    private const int MaxCellChars = 400;

    /// <summary>"Units_2026-12-15.pdf".</summary>
    public static string FileName(ListSnapshot list) =>
        $"{GlobalConfig.SafeFileName(list.Title, "List")}_{list.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.pdf";

    /// <summary>True when the list needs the wide page: many columns, or long values across the page.</summary>
    public static bool IsWide(ListSnapshot list)
    {
        if (list.Headers.Count > WideColumnLimit) return true;
        var widest = 0;
        foreach (var row in list.Rows.Take(200))
            widest = Math.Max(widest, row.Sum(c => Math.Min(c?.Length ?? 0, 40)));
        return widest > WideTextLimit;
    }

    public static byte[] GeneratePdf(ListSnapshot list, ReportLetterhead letterhead)
    {
        using var output = new MemoryStream();
        TestReportService.Configure();
        var wide = IsWide(list);
        var numeric = Enumerable.Range(0, list.Headers.Count).Select(list.IsNumeric).ToArray();
        var weights = Weights(list);
        Document.Create(document => document.Page(page =>
            {
                page.Size(wide ? PageSizes.Letter.Landscape() : PageSizes.Letter);
                page.Margin(0.5f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(wide ? 8f : 9f).FontColor(Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text(list.Title).FontSize(14).SemiBold();
                        col.Item().Text($"{list.RowCountText} · {list.Date.ToString("D", CultureInfo.CurrentCulture)}").FontColor(Muted);
                        if (list.Filters.Count > 0) col.Item().Text("Filters: " + list.FilterText).FontColor(Muted);
                        if (list.Sort.Count > 0) col.Item().Text("Sorted by " + list.SortText).FontColor(Muted);
                    });
                });
                page.Content().PaddingVertical(8).Element(c => Table(c, list, numeric, weights));
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {list.Date.ToString("g", CultureInfo.CurrentCulture)} by {letterhead.CreatorName}")
                        .FontSize(7).FontColor(Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = list.Title, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    /// <summary>Each column's share of the width: its longest text (capped), at least the header's.</summary>
    private static float[] Weights(ListSnapshot list) => Enumerable.Range(0, list.Headers.Count).Select(c =>
    {
        var longest = Math.Max(list.Headers[c].Length, list.Rows.Take(200).Select(r => c < r.Count ? Math.Min(r[c]?.Length ?? 0, 40) : 0).DefaultIfEmpty(0).Max());
        return Math.Clamp(longest, 4, 40) + 2f;
    }).ToArray();

    private static void Table(IContainer container, ListSnapshot list, bool[] numeric, float[] weights)
    {
        if (list.Headers.Count == 0)
        {
            container.Text("This list has no columns.").FontColor(Muted);
            return;
        }

        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                foreach (var weight in weights) c.RelativeColumn(weight);
            });
            // The header row repeats on every page.
            table.Header(h =>
            {
                for (var c = 0; c < list.Headers.Count; c++)
                {
                    var cell = h.Cell().Background(HeaderFill).BorderBottom(0.75f).BorderColor(Rule).Padding(4);
                    (numeric[c] ? cell.AlignRight() : cell).Text(list.Headers[c]).SemiBold();
                }
            });
            foreach (var row in list.Rows)
                for (var c = 0; c < list.Headers.Count; c++)
                {
                    var text = c < row.Count ? row[c] ?? string.Empty : string.Empty;
                    if (text.Length > MaxCellChars) text = text[..MaxCellChars] + "…";
                    var cell = table.Cell().BorderBottom(0.5f).BorderColor(Rule).Padding(4);
                    (numeric[c] ? cell.AlignRight() : cell).Text(string.IsNullOrWhiteSpace(text) ? "—" : text);
                }
        });
    }
}
