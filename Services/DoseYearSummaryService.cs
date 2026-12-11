using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>One exam type of a site's yearly dose summary: its reports, the median level quantity, how many were above a level and notified.</summary>
public sealed record DoseYearRow(string ExamType, int Count, string QuantityText, string MedianText, int Above, int Notified)
{
    public string NotifiedText => Above == 0 ? "—" : $"{Notified} of {Above}";
}

/// <summary>A site's yearly dose summary (DOS.10): one row per exam type with reports, and the totals.</summary>
public sealed record DoseYearSummary(string SiteName, int Year, IReadOnlyList<DoseYearRow> Rows)
{
    public int Total => Rows.Sum(r => r.Count);
    public int TotalAbove => Rows.Sum(r => r.Above);
    public int TotalNotified => Rows.Sum(r => r.Notified);

    public bool IsEmpty => Total == 0;

    /// <summary>"Cedar Ridge · 2026: 14 reports, 3 above a level, 2 of them notified".</summary>
    public string Text => IsEmpty ? $"{SiteName} · {Year}: no dose reports."
        : $"{SiteName} · {Year}: {Total.Plural("report")}, {TotalAbove} above a level" + (TotalAbove > 0 ? $", {TotalNotified} of them notified." : ".");
}

/// <summary>Builds the yearly dose summary of a site (pure) and its PDF (DOS.10).</summary>
public static class DoseYearSummaryService
{
    /// <summary>The summary of the site's reports of <paramref name="year"/>: each exam type in the usual order, the median of its level quantity.</summary>
    public static DoseYearSummary Build(string siteName, int year, IEnumerable<DoseReportDisplay> reports)
    {
        var ofYear = reports.Where(r => r.Report.ExamDate.Year == year).ToList();
        var rows = DoseReport.ExamTypes.Select(type =>
            {
                var list = ofYear.Where(r => r.Report.ExamType == type).ToList();
                var quantity = DoseNotificationLevels.QuantityFor(type);
                var values = list.Select(r => quantity.ValueOf(r.Report)).OfType<double>().ToList();
                var median = DoseMonitoringStats.Percentile(values, 50);
                var above = list.Where(r => r.Level?.IsAbove == true).ToList();
                return new DoseYearRow(type, list.Count, quantity.Label, median is { } m ? quantity.Format(m) : "—", above.Count,
                    above.Count(r => r.Notifications.Count > 0));
            })
            .Where(r => r.Count > 0)
            .ToList();
        return new DoseYearSummary(siteName, year, rows);
    }

    public static string FileName(DoseYearSummary s) =>
        $"{GlobalConfig.SafeFileName(s.SiteName, "Site")}_Dose_summary_{s.Year.ToString(CultureInfo.InvariantCulture)}.pdf";

    public static byte[] GeneratePdf(DoseYearSummary s, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
        const string ink = "#111113", muted = "#5F5F66", rule = "#D4D4D8";
        using var ms = new MemoryStream();
        Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontSize(9).FontColor(ink).FontFamily("Lato"));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(l => ReportLetterhead.Compose(l, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text("YEARLY DOSE SUMMARY").FontSize(7.5f).SemiBold().FontColor(muted).LetterSpacing(0.08f);
                        col.Item().Text($"{s.SiteName} · {s.Year.ToString(CultureInfo.InvariantCulture)}").FontSize(13).SemiBold();
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text(s.Text);
                    if (!s.IsEmpty)
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.2f);
                                c.ConstantColumn(50);
                                c.RelativeColumn(1.6f);
                                c.RelativeColumn();
                                c.ConstantColumn(70);
                                c.ConstantColumn(70);
                            });
                            foreach (var h in new[] { "Exam type", "Reports", "Level quantity", "Median", "Above level", "Notified" })
                                t.Cell().BorderBottom(0.75f).BorderColor(rule).PaddingVertical(3).Text(h).FontSize(7.5f).SemiBold().FontColor(muted);
                            foreach (var r in s.Rows)
                            {
                                t.Cell().PaddingVertical(3).Text(r.ExamType);
                                t.Cell().PaddingVertical(3).Text(r.Count.ToString(CultureInfo.CurrentCulture));
                                t.Cell().PaddingVertical(3).Text(r.QuantityText);
                                t.Cell().PaddingVertical(3).Text(r.MedianText);
                                t.Cell().PaddingVertical(3).Text(r.Above.ToString(CultureInfo.CurrentCulture));
                                t.Cell().PaddingVertical(3).Text(r.NotifiedText);
                            }
                        });
                    col.Item().PaddingTop(8).Text("Above level: compared with the notification levels in force for the site. Notified: reports above a level " +
                                                  "with a recorded notification. No patient details are in this summary.").FontSize(7.5f).FontColor(muted);
                });
                page.Footer().BorderTop(0.75f).BorderColor(rule).PaddingTop(5)
                    .Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = $"{s.SiteName} dose summary {s.Year}", Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(ms);
        return ms.ToArray();
    }
}
