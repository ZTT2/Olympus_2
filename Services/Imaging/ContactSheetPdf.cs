using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Imaging;

/// <summary>The paper of a contact sheet.</summary>
public enum ContactSheetPaper
{
    Letter,
    LetterLandscape,
    A4,
    A4Landscape,
}

/// <summary>One image of a contact sheet: its PNG bytes and the caption lines under it (at most <see cref="ContactSheetPdf.MaxCaptionLines"/> print).</summary>
public sealed record ContactSheetTile(byte[] Png, IReadOnlyList<string> Caption);

/// <summary>
/// What a contact sheet prints (DCM.18): a title, subtitle lines (study, series, unit…), the tiles in reading order, the number of
/// columns (<see cref="ContactSheetPdf.MinColumns"/> to <see cref="ContactSheetPdf.MaxColumns"/>), the paper and the practice letterhead
/// (null: none).
/// </summary>
public sealed record ContactSheet(string Title, IReadOnlyList<string> Subtitle, IReadOnlyList<ContactSheetTile> Tiles, int Columns = 3,
    ContactSheetPaper Paper = ContactSheetPaper.Letter, ReportLetterhead? Letterhead = null);

/// <summary>
/// A generic contact sheet of images as a PDF (DCM.18): the letterhead on the first page, the title and subtitle on every page, then the
/// tiles in a grid of square boxes (each image fitted, with its caption under it), as many pages as the tiles need. Call it on the pool.
/// </summary>
public static class ContactSheetPdf
{
    public const int MinColumns = 2, MaxColumns = 4, MaxCaptionLines = 3;

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const float MarginPt = 36, Gap = 8, CaptionLinePt = 10, HeaderPt = 64, LetterheadPt = 64, FooterPt = 24;

    /// <summary>e.g. "Contact sheet_2026-12-11.pdf" (the title made safe for a file name).</summary>
    public static string FileName(string title, DateTime made) => $"{GlobalConfig.SafeFileName(title, "Contact sheet")}_{made.ToIsoDay()}.pdf";

    /// <summary>The columns used: <see cref="ContactSheet.Columns"/> kept within 2–4.</summary>
    public static int ColumnsOf(ContactSheet sheet) => Math.Clamp(sheet.Columns, MinColumns, MaxColumns);

    /// <summary>The tiles that fit on one page (columns × rows).</summary>
    public static int TilesPerPage(ContactSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var (box, rows) = Layout(sheet);
        _ = box;
        return ColumnsOf(sheet) * rows;
    }

    /// <summary>The pages the sheet prints on (at least one).</summary>
    public static int PageCount(ContactSheet sheet) => Math.Max(1, (int)Math.Ceiling(sheet.Tiles.Count / (double)TilesPerPage(sheet)));

    public static byte[] GeneratePdf(ContactSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (sheet.Tiles.Count == 0) throw new InvalidOperationException("The contact sheet has no images.");
        var letterhead = sheet.Letterhead ?? ReportLetterhead.None;
        int columns = ColumnsOf(sheet), perPage = TilesPerPage(sheet);
        var (box, _) = Layout(sheet);
        var pages = sheet.Tiles.Chunk(perPage).ToList();
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document =>
            {
                for (int p = 0; p < pages.Count; p++)
                {
                    var tiles = pages[p];
                    bool first = p == 0;
                    document.Page(page =>
                    {
                        page.Size(Size(sheet.Paper));
                        page.Margin(MarginPt);
                        page.PageColor(Colors.White);
                        page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8).FontColor(Ink));
                        page.Header().Column(header =>
                        {
                            if (first) header.Item().Element(l => ReportLetterhead.Compose(l, letterhead));
                            header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(4).Column(col =>
                            {
                                col.Item().Text(sheet.Title).FontSize(13).SemiBold();
                                foreach (var line in sheet.Subtitle.Where(l => !string.IsNullOrWhiteSpace(l)).Take(2))
                                    col.Item().Text(line).FontSize(8.5f).FontColor(Muted);
                            });
                        });
                        page.Content().PaddingTop(Gap).Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                for (int i = 0; i < columns; i++) c.RelativeColumn();
                            });
                            foreach (var tile in tiles)
                                table.Cell().Padding(Gap / 2).Column(cell =>
                                {
                                    cell.Item().Height(box).Background(Colors.Black).AlignCenter().AlignMiddle().Image(tile.Png).FitArea();
                                    foreach (var line in tile.Caption.Take(MaxCaptionLines))
                                        cell.Item().Height(CaptionLinePt).Text(line).FontSize(7).FontColor(Muted).ClampLines(1);
                                });
                        });
                        page.Footer().Row(row =>
                        {
                            row.RelativeItem().Text($"Made {DateTime.Today.ToIsoDay()} by {letterhead.CreatorName}").FontSize(7).FontColor(Muted);
                            row.ConstantItem(60).AlignRight().Text(t =>
                            {
                                t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                                t.CurrentPageNumber();
                                t.Span(" / ");
                                t.TotalPages();
                            });
                        });
                    });
                }
            })
            .WithMetadata(new DocumentMetadata { Title = sheet.Title, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    /// <summary>The square image box (pt) and the rows per page: boxes as wide as a column, made smaller when not even one row would fit.</summary>
    private static (float Box, int Rows) Layout(ContactSheet sheet)
    {
        int columns = ColumnsOf(sheet);
        var size = Size(sheet.Paper);
        float width = size.Width - 2 * MarginPt, height = size.Height - 2 * MarginPt - HeaderPt - LetterheadPt - FooterPt - Gap;
        int captionLines = sheet.Tiles.Count == 0 ? 0 : sheet.Tiles.Max(t => Math.Min(t.Caption.Count, MaxCaptionLines));
        float extra = captionLines * CaptionLinePt + Gap + 2;   // captions, the cell's padding and a little slack
        float box = width / columns - Gap;
        box = Math.Min(box, height - extra);
        int rows = Math.Max(1, (int)Math.Floor(height / (box + extra)));
        return (box, rows);
    }

    private static PageSize Size(ContactSheetPaper paper) => paper switch
    {
        ContactSheetPaper.LetterLandscape => PageSizes.Letter.Landscape(),
        ContactSheetPaper.A4 => PageSizes.A4,
        ContactSheetPaper.A4Landscape => PageSizes.A4.Landscape(),
        _ => PageSizes.Letter,
    };
}
