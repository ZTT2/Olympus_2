using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>What the annual protocol review PDF shows: the unit, the review compared with, and the comparison's rows.</summary>
public sealed record ProtocolReviewReport(
    string UnitLabel,
    string SiteName,
    ClinicalProtocolKind Kind,
    ProtocolReview? Baseline,
    IReadOnlyList<ProtocolReviewRow> Rows,
    DateTime Generated)
{
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;
}

/// <summary>
/// The annual protocol review PDF of one CT or MR unit (glossary: annual protocol review): a summary, then each protocol with
/// its values now, at the earlier review and in the reference set, the change and the flags. Call it on the pool.
/// </summary>
public static class ProtocolReviewReportService
{
    public const string Title = "Annual protocol review";

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string HeaderFill = "#F4F4F5";
    private const string Warn = "#B42318";

    /// <summary>e.g. "Main Hospital_GE Revolution_Protocol Review_2026-12-08.pdf".</summary>
    public static string DefaultFileName(string siteName, string unitLabel, DateTime day, string extension) =>
        $"{GlobalConfig.SafeFileName(siteName, "Site")}_{GlobalConfig.SafeFileName(unitLabel, "Unit")}_Protocol Review_{day.ToIsoDay()}.{extension}";

    public static byte[] GeneratePdf(ProtocolReviewReport data)
    {
        using var output = new MemoryStream();
        Generate(data, output);
        return output.ToArray();
    }

    public static void Generate(ProtocolReviewReport data, Stream output)
    {
        TestReportService.Configure();
        var compared = data.Baseline is { } b ? $"Compared with the review of {b.Label}" : "No earlier annual review to compare with";
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(0.5f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8.5f).FontColor(Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, data.Letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text($"{ClinicalProtocolFields.KindText(data.Kind)} {Title}".ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        col.Item().Text(data.UnitLabel).FontSize(14).SemiBold();
                        col.Item().Text($"{data.SiteName} · {compared}").FontColor(Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);
                    col.Item().Element(c => Summary(c, data));
                    if (data.Rows.Count == 0)
                        col.Item().Text("The unit has no protocols.").FontColor(Muted);
                    foreach (var row in data.Rows)
                        col.Item().ShowEntire().Element(c => Protocol(c, row));
                });
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {data.Generated.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata
            {
                Title = $"{Title} · {data.UnitLabel}", Creator = data.Letterhead.CreatorName, Producer = "Olympus (QuestPDF)"
            })
            .GeneratePdf(output);
    }

    private static void Heading(ColumnDescriptor col, string text) =>
        col.Item().Text(text.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);

    private static void Summary(IContainer container, ProtocolReviewReport data) => container.Column(col =>
    {
        Heading(col, "Summary");
        var rows = data.Rows;
        col.Item().PaddingTop(4).Row(row =>
        {
            row.Spacing(8);
            Tile(row, "Protocols", rows.Count(r => r.Change != ProtocolReviewChange.Removed), null);
            Tile(row, "Changed", rows.Count(r => r.Change == ProtocolReviewChange.Changed), null);
            Tile(row, "Added", rows.Count(r => r.Change == ProtocolReviewChange.Added), null);
            Tile(row, "Removed or retired", rows.Count(r => r.Change is ProtocolReviewChange.Removed or ProtocolReviewChange.Retired), null);
            var flagged = rows.Count(r => r.HasFlags);
            Tile(row, "Flagged", flagged, flagged > 0 ? Warn : null);
        });
        if (data.Baseline is { Notes: { } notes } && !string.IsNullOrWhiteSpace(notes))
            col.Item().PaddingTop(6).Text($"Notes of the {data.Baseline.ReviewDate.ToIsoDay()} review: {notes}").FontColor(Muted);
    });

    private static void Tile(RowDescriptor row, string label, int value, string? color) =>
        row.RelativeItem().Border(0.75f).BorderColor(Rule).Padding(6).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(Muted);
            var text = c.Item().Text(value.ToString(CultureInfo.CurrentCulture)).FontSize(14).SemiBold();
            if (color is not null) text.FontColor(color);
        });

    private static void Protocol(IContainer container, ProtocolReviewRow r) => container.Column(col =>
    {
        col.Item().Row(row =>
        {
            row.RelativeItem().Text(t =>
            {
                t.Span(r.Name).SemiBold().FontSize(10);
                if (r.Subtitle.Length > 0) t.Span("  " + r.Subtitle).FontColor(Muted);
            });
            row.AutoItem().Text(r.ChangeText).SemiBold();
        });
        foreach (var flag in r.Flags)
            col.Item().Text("Flag: " + flag.Text).FontColor(Warn);
        if (r.Values.Count == 0)
        {
            col.Item().PaddingTop(2).Text("No values recorded.").FontColor(Muted);
            return;
        }

        col.Item().PaddingTop(3).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2.2f); c.RelativeColumn(1.3f); c.RelativeColumn(1.3f); c.RelativeColumn(1f); c.RelativeColumn(0.9f);
                c.RelativeColumn(1.3f); c.RelativeColumn(1f);
            });
            table.Header(h =>
            {
                foreach (var title in new[] { "Value", "Now", "Last review", "Change", "%", "Reference", "vs reference" })
                    h.Cell().Element(HeaderCell).Text(title).SemiBold();
            });
            foreach (var v in r.Values)
            {
                table.Cell().Element(Cell).Text(v.LabelText);
                var now = table.Cell().Element(Cell).Text(v.CurrentText);
                if (v.IsChanged) now.SemiBold();
                table.Cell().Element(Cell).Text(v.LastText);
                table.Cell().Element(Cell).Text(v.DeltaText);
                table.Cell().Element(Cell).Text(v.PercentText);
                table.Cell().Element(Cell).Text(v.ReferenceText);
                table.Cell().Element(Cell).Text(v.ReferencePercentText);
            }
        });
    });

    private static IContainer HeaderCell(IContainer c) => c.Background(HeaderFill).BorderBottom(0.75f).BorderColor(Rule).Padding(4);
    private static IContainer Cell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Rule).Padding(4);
}
