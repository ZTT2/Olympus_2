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

/// <summary>One instrument on the shipment list: what the lab needs to find its last certificate.</summary>
public sealed record ShipmentLine(string Name, string? MakeModel, string? SerialNumber, string? Category, DateTime? LastCalibrated,
    string? LastCertificate, DateTime? Due)
{
    public static ShipmentLine Of(TestInstrument i) =>
        new(i.Name, string.IsNullOrWhiteSpace(i.MakeModel) ? null : i.MakeModel, i.SerialNumber, i.Category, i.CalibrationDate, i.CertificateNumber,
            i.CalibrationDue);
}

/// <summary>What the batch shipment list shows (TEQ.15): the lab, an RMA or reference number, the day and the instruments.</summary>
public sealed record ShipmentSheetData(string? Laboratory, string? Reference, DateTime Shipped, IReadOnlyList<ShipmentLine> Lines, string? Notes)
{
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;
}

/// <summary>
/// The calibration shipment list (TEQ.15): one sheet for the lab, listing each instrument sent with its serial number and the
/// certificate number and date of its last calibration, with a signature line for the lab's receipt. Call it on the pool.
/// </summary>
public static class CalibrationShipmentSheet
{
    public const string Title = "Calibration shipment";

    /// <summary>e.g. "Calibration Shipment_ADCL_2026-12-11.pdf".</summary>
    public static string FileName(string? laboratory, DateTime day) =>
        $"Calibration Shipment_{GlobalConfig.SafeFileName(string.IsNullOrWhiteSpace(laboratory) ? "Lab" : laboratory, "Lab")}_{day.ToIsoDay()}.pdf";

    /// <summary>The list as CSV (the same columns), for a lab that wants a spreadsheet.</summary>
    public static string Csv(ShipmentSheetData data) =>
        CsvWriter.Build(new[] { "Instrument", "Make / model", "Serial number", "Type", "Last calibrated", "Last certificate", "Due" },
            data.Lines.Select(l => new[] { l.Name, l.MakeModel, l.SerialNumber, l.Category, l.LastCalibrated?.ToIsoDay(), l.LastCertificate, l.Due?.ToIsoDay() }));

    public static byte[] GeneratePdf(ShipmentSheetData data)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(9).FontColor(PdfStyle.Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, data.Letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text(Title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text(string.IsNullOrWhiteSpace(data.Laboratory) ? "Calibration laboratory" : data.Laboratory).FontSize(14).SemiBold();
                        var line = $"Shipped {data.Shipped.ToIsoDay()} · {data.Lines.Count} instrument{(data.Lines.Count == 1 ? "" : "s")}";
                        if (!string.IsNullOrWhiteSpace(data.Reference)) line += $" · Reference {data.Reference}";
                        col.Item().Text(line).FontColor(PdfStyle.Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(18); c.RelativeColumn(2.2f); c.RelativeColumn(1.8f); c.RelativeColumn(1.3f); c.RelativeColumn(1f);
                            c.RelativeColumn(1.3f); c.RelativeColumn(1f);
                        });
                        table.Header(h =>
                        {
                            foreach (var title in new[] { "#", "Instrument", "Make / model", "Serial number", "Last calibrated", "Last certificate", "Due" })
                                h.Cell().Element(HeaderCell).Text(title).SemiBold();
                        });
                        var n = 0;
                        foreach (var l in data.Lines)
                        {
                            table.Cell().Element(Cell).Text((++n).ToString(CultureInfo.CurrentCulture));
                            table.Cell().Element(Cell).Text(l.Name);
                            table.Cell().Element(Cell).Text(l.MakeModel ?? "—");
                            table.Cell().Element(Cell).Text(l.SerialNumber ?? "—");
                            table.Cell().Element(Cell).Text(l.LastCalibrated?.ToIsoDay() ?? "—");
                            table.Cell().Element(Cell).Text(l.LastCertificate ?? "—");
                            table.Cell().Element(Cell).Text(l.Due?.ToIsoDay() ?? "—");
                        }
                    });
                    if (!string.IsNullOrWhiteSpace(data.Notes)) col.Item().Text(data.Notes);
                    col.Item().PaddingTop(24).Row(row =>
                    {
                        row.Spacing(24);
                        foreach (var label in new[] { "Packed by", "Received by (lab)", "Date received" })
                            row.RelativeItem().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(3).Text(label).FontSize(7.5f).FontColor(PdfStyle.Muted);
                    });
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(PdfStyle.Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(PdfStyle.Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = $"{Title} · {data.Laboratory}", Creator = data.Letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static IContainer HeaderCell(IContainer c) => c.Background(PdfStyle.HeaderFill).BorderBottom(0.75f).BorderColor(PdfStyle.Rule).Padding(4);
    private static IContainer Cell(IContainer c) => c.BorderBottom(0.5f).BorderColor(PdfStyle.Rule).Padding(4);
}
