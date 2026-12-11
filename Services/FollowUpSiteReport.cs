using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>One open follow-up line of the site's open-items PDF.</summary>
public sealed record FollowUpSiteItem(string Severity, string TestName, string UnitText, DateTime Opened, int DaysOpen, string Status,
    DateTime? Told, DateTime Due, string? ClinicalImpact);

/// <summary>What the open-items PDF of a site shows (FUP.09).</summary>
public sealed record FollowUpSiteReportData(string SiteName, IReadOnlyList<FollowUpSiteItem> Items, DateTime Generated)
{
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;
}

/// <summary>
/// The open follow-ups of one site as a branded PDF for a client meeting (FUP.09): counts first, then the follow-ups grouped by
/// severity (Critical, Major, Minor), each with its unit, age, status, the day the site was told, the fix-by day and the clinical
/// impact. Call it on the pool.
/// </summary>
public static class FollowUpSiteReport
{
    public const string Title = "Open follow-ups";

    /// <summary>e.g. "North Clinic_Open Follow-ups_2026-12-11.pdf".</summary>
    public static string FileName(string siteName, DateTime day) => $"{GlobalConfig.SafeFileName(siteName, "Site")}_Open Follow-ups_{day.ToIsoDay()}.pdf";

    public static byte[] GeneratePdf(FollowUpSiteReportData data)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(0.5f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8.5f).FontColor(PdfStyle.Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, data.Letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text(Title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text(data.SiteName).FontSize(14).SemiBold();
                        col.Item().Text($"As of {data.Generated.ToIsoDay()} · {data.Items.Count} open").FontColor(PdfStyle.Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);
                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        foreach (var severity in TestIssues.Severities.Reverse())
                            Tile(row, severity, data.Items.Count(i => i.Severity == severity), severity == TestIssues.Critical ? PdfStyle.Bad : null);
                        Tile(row, "Not told", data.Items.Count(i => i.Told is null), null);
                        Tile(row, "Past fix-by day", data.Items.Count(i => i.Due < data.Generated.Date), PdfStyle.Warn);
                    });
                    if (data.Items.Count == 0) col.Item().Text("The site has no open follow-ups.").FontColor(PdfStyle.Muted);
                    foreach (var severity in TestIssues.Severities.Reverse())
                    {
                        var items = data.Items.Where(i => i.Severity == severity).OrderByDescending(i => i.DaysOpen).ToList();
                        if (items.Count > 0) col.Item().Element(c => Group(c, severity, items, data.Generated));
                    }
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {data.Generated.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(PdfStyle.Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(PdfStyle.Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = $"{Title} · {data.SiteName}", Creator = data.Letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Tile(RowDescriptor row, string label, int value, string? color) =>
        row.RelativeItem().Border(0.75f).BorderColor(PdfStyle.Rule).Padding(6).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(PdfStyle.Muted);
            var text = c.Item().Text(value.ToString(CultureInfo.CurrentCulture)).FontSize(14).SemiBold();
            if (color is not null && value > 0) text.FontColor(color);
        });

    private static void Group(IContainer container, string severity, IReadOnlyList<FollowUpSiteItem> items, DateTime now) => container.Column(col =>
    {
        col.Item().Text($"{severity.ToUpperInvariant()} · {items.Count}").FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
        col.Item().PaddingTop(3).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2.6f); c.RelativeColumn(2.2f); c.RelativeColumn(1f); c.RelativeColumn(0.7f); c.RelativeColumn(1.5f);
                c.RelativeColumn(1f); c.RelativeColumn(1f); c.RelativeColumn(1.4f);
            });
            table.Header(h =>
            {
                foreach (var title in new[] { "Failed test", "Unit", "Opened", "Age", "Status", "Site told", "Fix by", "Clinical impact" })
                    h.Cell().Element(HeaderCell).Text(title).SemiBold();
            });
            foreach (var i in items)
            {
                table.Cell().Element(Cell).Text(i.TestName);
                table.Cell().Element(Cell).Text(i.UnitText);
                table.Cell().Element(Cell).Text(i.Opened.ToIsoDay());
                table.Cell().Element(Cell).Text($"{i.DaysOpen} d");
                table.Cell().Element(Cell).Text(i.Status);
                table.Cell().Element(Cell).Text(i.Told?.ToIsoDay() ?? "Not told");
                var due = table.Cell().Element(Cell).Text(i.Due.ToIsoDay());
                if (i.Due < now.Date) due.FontColor(PdfStyle.Bad).SemiBold();
                table.Cell().Element(Cell).Text(i.ClinicalImpact ?? "—");
            }
        });
    });

    private static IContainer HeaderCell(IContainer c) => c.Background(PdfStyle.HeaderFill).BorderBottom(0.75f).BorderColor(PdfStyle.Rule).Padding(4);
    private static IContainer Cell(IContainer c) => c.BorderBottom(0.5f).BorderColor(PdfStyle.Rule).Padding(4);
}
