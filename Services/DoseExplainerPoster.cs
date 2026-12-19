using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus.Sync.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The QR poster of a unit's patient dose page (B3.09): one page on the practice letterhead with a large QR code of the page's address, the
/// address under it, and the first exams of the page, for the waiting room or the control room door.
/// </summary>
public static class DoseExplainerPoster
{
    private const string Ink = "#111113", Muted = "#5F5F66";
    private const int PosterRows = 6;

    public static byte[] Pdf(DoseExplainerContent content, string address, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
        var qr = QrCodes.Png(address);
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.9f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(12).FontColor(Ink));
                page.Header().Element(c => ReportLetterhead.Compose(c, letterhead));
                page.Content().PaddingVertical(24).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().AlignCenter().Text("How much radiation is in my exam?").SemiBold().FontSize(24);
                    col.Item().AlignCenter().Text(content.Unit).FontSize(14).FontColor(Muted);
                    col.Item().PaddingTop(12).AlignCenter().Width(3.2f, Unit.Inch).Image(qr).FitArea();
                    col.Item().AlignCenter().Text("Scan with your phone's camera to see the typical dose of each exam, compared with natural background radiation.");
                    col.Item().AlignCenter().Text(address).FontSize(9).FontColor(Muted);
                    foreach (var row in content.Rows.Take(PosterRows))
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text(row.Exam);
                            r.ConstantItem(1.2f, Unit.Inch).AlignRight().Text(row.Dose).SemiBold();
                        });
                    if (!string.IsNullOrWhiteSpace(content.CheckedDate))
                        col.Item().PaddingTop(8).Text($"Last checked by a medical physicist: {content.CheckedDate}").FontSize(10).FontColor(Muted);
                });
                page.Footer().AlignRight().Text($"Printed {DateTime.Now.ToString("d", CultureInfo.CurrentCulture)}").FontSize(7).FontColor(Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = $"Radiation dose poster: {content.Unit}", Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }
}
