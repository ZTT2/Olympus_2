using System;
using System.Collections.Generic;
using System.IO;
using Olympus_2.Data;
using Olympus_2.Models.Qc;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The weekly QC digest as a PDF (QC.12): one page per site with last week's done, missed and out-of-range checks per unit and
/// the open items, ready to hand to the chief technologist. Call it on the pool.
/// </summary>
public static class QcDigestPdfService
{
    public const string Title = "Weekly QC digest";

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";

    /// <summary>e.g. "North Clinic_Weekly QC digest_2026-12-07.pdf" ("All sites" for several).</summary>
    public static string FileName(string name, DateTime weekStart) =>
        $"{GlobalConfig.SafeFileName(name, "Sites")}_{Title}_{weekStart.ToIsoDay()}.pdf";

    public static byte[] GeneratePdf(IReadOnlyList<QcWeeklyDigest> digests)
    {
        if (digests.Count == 0) throw new InvalidOperationException("No site has QC checks for that week.");
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document =>
            {
                foreach (var digest in digests)
                    document.Page(page =>
                    {
                        page.Size(PageSizes.Letter);
                        page.Margin(0.6f, Unit.Inch);
                        page.PageColor(Colors.White);
                        page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(10).FontColor(Ink));
                        page.Header().Column(col =>
                        {
                            col.Item().Text($"{Title} · {digest.SiteName}").FontSize(16).SemiBold();
                            col.Item().Text($"{digest.WeekStart.ToIsoDay()} to {digest.WeekEnd.ToIsoDay()}").FontColor(Muted);
                            col.Item().PaddingTop(4).Text($"{digest.Done} done · {digest.Missed} missed · {digest.OutOfRange} out of range · {digest.OpenItems.Count} open").SemiBold();
                        });
                        page.Content().PaddingTop(12).Column(col =>
                        {
                            col.Spacing(10);
                            col.Item().Table(table =>
                            {
                                table.ColumnsDefinition(c =>
                                {
                                    c.RelativeColumn(3);
                                    c.RelativeColumn(1);
                                    c.RelativeColumn(1);
                                    c.RelativeColumn(4);
                                });
                                table.Header(h =>
                                {
                                    foreach (var head in new[] { "Unit", "Done", "Missed", "Out of range" })
                                        h.Cell().BorderBottom(1).BorderColor(Rule).PaddingBottom(4).Text(head).SemiBold();
                                });
                                foreach (var unit in digest.Units)
                                {
                                    table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4).Text(unit.UnitLabel);
                                    table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4).Text(unit.Done.ToString());
                                    table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4).Text(unit.Missed.ToString());
                                    table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4)
                                        .Text(unit.OutOfRange.Count == 0 ? "None" : string.Join("\n", unit.OutOfRange));
                                }
                            });
                            col.Item().Text("Open items").FontSize(12).SemiBold();
                            if (digest.OpenItems.Count == 0) col.Item().Text("None").FontColor(Muted);
                            foreach (var item in digest.OpenItems) col.Item().Text($"• {item}");
                        });
                        page.Footer().AlignRight().Text($"Made {DateTime.Today.ToIsoDay()} in Olympus").FontSize(8).FontColor(Muted);
                    });
            })
            .WithMetadata(new DocumentMetadata { Title = Title, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }
}
