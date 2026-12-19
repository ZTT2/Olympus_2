using System;
using System.Collections.Generic;
using System.IO;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The repeat and reject analysis as a PDF (B3.23): the overall rate against the TG-151 range and the breakdowns by reason, body part,
/// technologist and room. It holds counts only, never a patient detail. Call it on the pool.
/// </summary>
public static class RejectAnalysisPdf
{
    public const string Title = "Repeat and reject analysis";

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";

    public static string FileName(string siteName, DateTime day) => $"{GlobalConfig.SafeFileName(siteName, "Site")}_{Title}_{day.ToIsoDay()}.pdf";

    public static byte[] GeneratePdf(string siteName, string sourceFile, RejectSummary summary)
    {
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(10).FontColor(Ink));
                page.Header().Column(col =>
                {
                    col.Item().Text($"{Title} · {siteName}").FontSize(16).SemiBold();
                    col.Item().Text($"{summary.PeriodText} · {sourceFile}").FontColor(Muted);
                    col.Item().PaddingTop(4).Text($"{summary.Rejected} rejected of {summary.Taken} images taken: {summary.RateText}").SemiBold();
                    col.Item().Text(summary.Verdict);
                });
                page.Content().PaddingTop(12).Column(col =>
                {
                    col.Spacing(10);
                    Section(col, "By reason (share of rejects)", summary.ByReason);
                    Section(col, "By body part", summary.ByBodyPart);
                    Section(col, "By technologist", summary.ByTechnologist);
                    Section(col, "By room or station", summary.ByRoom);
                    col.Item().Text(
                            $"Targets from AAPM Task Group 151 (Jones et al., Med Phys 42(11), 2015), for adult radiography: overall reject rate target {RejectAnalysis.TargetPercent:0} % for DR, " +
                            $"investigate above {RejectAnalysis.UpperPercent:0} % or below {RejectAnalysis.LowerPercent:0} %. Lines marked * are above " +
                            $"{RejectAnalysis.UpperPercent:0} % on at least {RejectAnalysis.MinGroupImages} images." +
                            (summary.TakenTyped ? " The log lists rejects only, so the breakdowns give counts without rates." : string.Empty))
                        .FontSize(8).FontColor(Muted);
                });
                page.Footer().AlignRight().Text($"Made {DateTime.Today.ToIsoDay()} in Olympus").FontSize(8).FontColor(Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = Title, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Section(ColumnDescriptor col, string title, IReadOnlyList<RejectGroup> groups)
    {
        if (groups.Count == 0) return;
        col.Item().Text(title).FontSize(12).SemiBold();
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(4);
                c.RelativeColumn(2);
                c.RelativeColumn(1);
            });
            table.Header(h =>
            {
                foreach (var head in new[] { "", "Rejected", "Rate" })
                    h.Cell().BorderBottom(1).BorderColor(Rule).PaddingBottom(4).Text(head).SemiBold();
            });
            foreach (var g in groups)
            {
                table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3).Text(g.Flagged ? g.Name + " *" : g.Name);
                table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3).Text(g.CountText);
                table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3).Text(g.RateText);
            }
        });
    }
}
