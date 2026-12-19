using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>One line of a sheet section: a text, an optional muted detail and an optional result on the right.</summary>
public sealed record SheetLine(string Text, string? Detail = null, string? Result = null);

/// <summary>
/// A section of a sheet: a heading and either lines or a table (<see cref="Columns"/> with <see cref="Cells"/>, one list per row).
/// </summary>
public sealed record SheetSection(string Heading, IReadOnlyList<SheetLine>? Lines = null, IReadOnlyList<string>? Columns = null, IReadOnlyList<IReadOnlyList<string>>? Cells = null);

/// <summary>A one-record sheet: its kind (small caps over the title), title, subtitle, sections, an optional picture (PNG) and footnotes.</summary>
public sealed record Sheet(string Kind, string Title, string? Subtitle, IReadOnlyList<SheetSection> Sections, byte[]? Picture = null, IReadOnlyList<string>? Notes = null,
    bool Landscape = false);

/// <summary>
/// The PDF of one radiation or MR safety record (B3 G4): an MR implant check note, a technique chart for the room, a scatter map poster, an NM survey
/// or decay-in-storage record. The practice letterhead, the kind and title, the sections and the footnotes with their sources. Call it on the pool.
/// </summary>
public static class SafetySheet
{
    public static string FileName(string kind, DateTime day, params string?[] parts) => LetterDrafts.FileName(kind, day, parts);

    public static byte[] GeneratePdf(Sheet sheet, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(sheet.Landscape ? PageSizes.Letter.Landscape() : PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(10).FontColor(PdfStyle.Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text(sheet.Kind.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text(sheet.Title).FontSize(15).SemiBold();
                        if (!string.IsNullOrWhiteSpace(sheet.Subtitle)) col.Item().Text(sheet.Subtitle).FontColor(PdfStyle.Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(10);
                    if (sheet.Picture is { Length: > 0 } picture) col.Item().AlignCenter().MaxHeight(sheet.Landscape ? 330 : 380).Image(picture).FitArea();
                    foreach (var section in sheet.Sections) col.Item().Element(c => Section(c, section));
                    if (sheet.Notes is { Count: > 0 } notes)
                        col.Item().PaddingTop(4).Column(n =>
                        {
                            n.Spacing(2);
                            foreach (var note in notes) n.Item().Text(note).FontSize(7.5f).FontColor(PdfStyle.Muted);
                        });
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(PdfStyle.Muted);
                    row.AutoItem().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(PdfStyle.Muted));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" of ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = sheet.Title, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Section(IContainer container, SheetSection section) => container.Column(col =>
    {
        col.Spacing(3);
        col.Item().Text(section.Heading).SemiBold().FontSize(11.5f);
        if (section.Columns is { Count: > 0 } columns)
        {
            col.Item().Table(table =>
            {
                table.ColumnsDefinition(d =>
                {
                    d.RelativeColumn(2.2f);
                    for (var i = 1; i < columns.Count; i++) d.RelativeColumn();
                });
                table.Header(h =>
                {
                    foreach (var c in columns)
                        h.Cell().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingVertical(3).PaddingRight(4).Text(c).SemiBold().FontSize(8.5f).FontColor(PdfStyle.Muted);
                });
                foreach (var cells in section.Cells ?? [])
                    for (var i = 0; i < columns.Count; i++)
                        table.Cell().BorderBottom(0.4f).BorderColor(PdfStyle.Rule).PaddingVertical(3).PaddingRight(4).Text(i < cells.Count ? cells[i] : "").FontSize(9);
            });
        }

        foreach (var line in section.Lines ?? [])
            col.Item().BorderBottom(0.4f).BorderColor(PdfStyle.Rule).PaddingBottom(3).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(line.Text);
                    if (!string.IsNullOrWhiteSpace(line.Detail)) c.Item().Text(line.Detail).FontSize(8.5f).FontColor(PdfStyle.Muted);
                });
                if (!string.IsNullOrWhiteSpace(line.Result)) row.AutoItem().PaddingLeft(8).Text(line.Result).SemiBold();
            });
    });

    /// <summary>The cells of a row as one list (helper for <see cref="SheetSection.Cells"/>).</summary>
    public static IReadOnlyList<string> Row(params string?[] cells) => cells.Select(c => c ?? "").ToList();
}
