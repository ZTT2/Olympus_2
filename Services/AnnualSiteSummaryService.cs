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

/// <summary>
/// The annual summary PDF of one site (glossary: annual summary): the units with their latest test and due state at the end of
/// the period, a summary block and the period's test sessions. Draws <see cref="AnnualSiteSummary"/> only; call it on the pool.
/// </summary>
public static class AnnualSiteSummaryService
{
    public const string Title = "Annual site summary";

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string HeaderFill = "#F4F4F5";
    private const string Warn = "#B42318";

    /// <summary>e.g. "Prov Test_Annual Summary_2025.pdf".</summary>
    public static string DefaultFileName(Sites site, AnnualPeriod period) =>
        $"{GlobalConfig.SafeFileName(site.Name, "Site")}_Annual Summary_{GlobalConfig.SafeFileName(period.FileLabel, "Period")}.pdf";

    public static byte[] GeneratePdf(AnnualSiteSummary data)
    {
        using var output = new MemoryStream();
        Generate(data, output);
        return output.ToArray();
    }

    public static void Generate(AnnualSiteSummary data, Stream output)
    {
        TestReportService.Configure();
        Document.Create(document => document.Page(page => Page(page, Title, data.Site.Name.TextOr("Site"), data.Period, data.Generated, data.Letterhead, col => Content(col, data))))
            .WithMetadata(new DocumentMetadata
            {
                Title = $"{Title} · {data.Site.Name} · {data.Period.Label}", Creator = data.Letterhead.CreatorName, Producer = "Olympus (QuestPDF)"
            })
            .GeneratePdf(output);
    }

    /// <summary>The summary block, the units and the period's test sessions of one site.</summary>
    internal static void Content(ColumnDescriptor col, AnnualSiteSummary data)
    {
        col.Item().Element(c => Summary(c, data.Counts));
        col.Item().Element(c => UnitTable(c, data.Units));
        if (data.Downtime.Count > 0) col.Item().Element(c => DowntimeTable(c, data.Downtime, data.Period.Label));
        col.Item().Element(c => SessionTable(c, data.Sessions));
    }

    /// <summary>One section of an annual summary: the letterhead, the heading with the period, and the page numbers (also used by <see cref="HealthSystemSummary"/>).</summary>
    internal static void Page(PageDescriptor page, string title, string name, AnnualPeriod period, DateTime generated, ReportLetterhead letterhead, Action<ColumnDescriptor> content)
    {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(0.5f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8.5f).FontColor(Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text(title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        col.Item().Text(name).FontSize(14).SemiBold();
                        col.Item().Text($"{period.Label} · {period.RangeText} · Due states as of {period.To.ToIsoDay()}").FontColor(Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);
                    content(col);
                });
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {generated.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
    }

    internal static void Heading(ColumnDescriptor col, string text) =>
        col.Item().Text(text.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);

    internal static void Summary(IContainer container, AnnualSummaryCounts counts) => container.Column(col =>
    {
        Heading(col, "Summary");
        col.Item().PaddingTop(4).Row(row =>
        {
            row.Spacing(8);
            Tile(row, "Units", counts.Units.ToString(CultureInfo.CurrentCulture), null);
            Tile(row, "Tested in period", counts.Tested.ToString(CultureInfo.CurrentCulture), null);
            Tile(row, "Due in 30 days", counts.DueSoon.ToString(CultureInfo.CurrentCulture), null);
            Tile(row, "Overdue", counts.Overdue.ToString(CultureInfo.CurrentCulture), counts.Overdue > 0 ? Warn : null);
            Tile(row, "Failed tests", counts.FailedTests.ToString(CultureInfo.CurrentCulture),
                counts.FailedTests > 0 ? Warn : null, $"in {counts.SessionsWithFailures.Plural("test session")}");
            Tile(row, "Open follow-ups", counts.OpenFollowUps.ToString(CultureInfo.CurrentCulture), null,
                string.Join(" · ", counts.OpenBySeverity.Select(s => $"{s.Severity} {s.Count}")));
        });
    });

    private static void Tile(RowDescriptor row, string label, string value, string? color, string? note = null) =>
        row.RelativeItem().Border(0.75f).BorderColor(Rule).Padding(6).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(Muted);
            var text = c.Item().Text(value).FontSize(14).SemiBold();
            if (color is not null) text.FontColor(color);
            if (note is not null) c.Item().Text(note).FontSize(7).FontColor(Muted);
        });

    private static void UnitTable(IContainer container, IReadOnlyList<AnnualUnitRow> units) => container.Column(col =>
    {
        Heading(col, "Units");
        if (units.Count == 0)
        {
            col.Item().PaddingTop(4).Text("No units at this site in the period.").FontColor(Muted);
            return;
        }

        col.Item().PaddingTop(4).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(1.1f); c.RelativeColumn(2f); c.RelativeColumn(0.9f); c.RelativeColumn(1.1f); c.RelativeColumn(1.6f);
                c.RelativeColumn(1.3f); c.RelativeColumn(0.7f); c.RelativeColumn(1f); c.RelativeColumn(1.3f);
            });
            table.Header(h =>
            {
                foreach (var title in new[] { "Modality", "Make / model", "Room", "Last test", "Result", "Signed by", "Open items", "Next due", "Status" })
                    h.Cell().Element(HeaderCell).Text(title).SemiBold();
            });
            foreach (var u in units)
            {
                table.Cell().Element(Cell).Text(u.Modality);
                table.Cell().Element(Cell).Text(string.IsNullOrEmpty(u.SerialNumber) ? u.MakeModel : $"{u.MakeModel}\nS/N {u.SerialNumber}");
                table.Cell().Element(Cell).Text(u.Room ?? "—");
                table.Cell().Element(Cell).Text(u.LastTestDate?.ToIsoDay() ?? "—");
                var result = table.Cell().Element(Cell).Text(u.LastResult);
                if (u.LastResult.StartsWith("Fail", StringComparison.Ordinal)) result.FontColor(Warn);
                table.Cell().Element(Cell).Text(u.SignedBy);
                table.Cell().Element(Cell).Text(u.OpenFollowUps.ToString(CultureInfo.CurrentCulture));
                table.Cell().Element(Cell).Text(u.NextDue?.ToIsoDay() ?? "—");
                table.Cell().Element(Cell).Text(u.Status);
            }
        });
    });

    /// <summary>Days out of service per unit (B3.06), only when some unit had any.</summary>
    private static void DowntimeTable(IContainer container, IReadOnlyList<UnitDowntimeSummary> units, string period) => container.Column(col =>
    {
        Heading(col, $"Days out of service, {period}");
        col.Item().PaddingTop(4).Table(table =>
        {
            table.ColumnsDefinition(c => { c.RelativeColumn(2.5f); c.RelativeColumn(0.8f); c.RelativeColumn(4f); });
            table.Header(h =>
            {
                foreach (var title in new[] { "Unit", "Days", "Periods" }) h.Cell().Element(HeaderCell).Text(title).SemiBold();
            });
            foreach (var u in units)
            {
                table.Cell().Element(Cell).Text(u.UnitLabel);
                table.Cell().Element(Cell).Text(u.Days.ToString(CultureInfo.CurrentCulture));
                table.Cell().Element(Cell).Text(string.Join("; ", u.Periods.Take(6).Select(p => $"{p.RangeText} ({p.SourceText.ToLowerInvariant()})")) + (u.Periods.Count > 6 ? $"; and {u.Periods.Count - 6} more" : ""));
            }
        });
        col.Item().PaddingTop(2).Text($"Whole calendar days; total {units.Sum(u => u.Days)} unit-days.").FontSize(7).FontColor(Muted);
    });

    private static void SessionTable(IContainer container, IReadOnlyList<AnnualSessionRow> sessions) => container.Column(col =>
    {
        Heading(col, $"Test sessions in the period ({sessions.Count})");
        if (sessions.Count == 0)
        {
            col.Item().PaddingTop(4).Text("No completed test sessions in the period.").FontColor(Muted);
            return;
        }

        col.Item().PaddingTop(4).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(1f); c.RelativeColumn(2.2f); c.RelativeColumn(1.4f); c.RelativeColumn(1.6f); c.RelativeColumn(1.4f); c.RelativeColumn(1.8f);
            });
            table.Header(h =>
            {
                foreach (var title in new[] { "Test date", "Unit", "Test type", "Result", "Physicist", "Signed" })
                    h.Cell().Element(HeaderCell).Text(title).SemiBold();
            });
            foreach (var s in sessions)
            {
                table.Cell().Element(Cell).Text(s.TestDate.ToIsoDay());
                table.Cell().Element(Cell).Text(s.Unit);
                table.Cell().Element(Cell).Text(s.TestType);
                var result = table.Cell().Element(Cell).Text(s.Result);
                if (s.Result.StartsWith("Fail", StringComparison.Ordinal)) result.FontColor(Warn);
                table.Cell().Element(Cell).Text(s.Physicist);
                table.Cell().Element(Cell).Text(s.Signed);
            }
        });
    });

    internal static IContainer HeaderCell(IContainer c) => c.Background(HeaderFill).BorderBottom(0.75f).BorderColor(Rule).Padding(4);
    internal static IContainer Cell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Rule).Padding(4);
}
