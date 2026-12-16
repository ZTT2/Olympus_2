using System;
using System.Collections.Generic;
using System.IO;
using Olympus_2.Data;
using Olympus_2.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// A sheet of QR labels (glossary: QR label) as a PDF to print and cut: three labels across a Letter page, each with the QR code of
/// its record link, the record's name, where it is and its serial number. Scanning the code into the search box (Ctrl+K) opens the
/// record. Call it on the pool.
/// </summary>
public static partial class LabelSheetService
{
    public const string Title = "QR labels";

    /// <summary>Labels across the page.</summary>
    public const int Columns = 3;

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";

    /// <summary>e.g. "Main Hospital_QR labels_2026-12-09.pdf".</summary>
    public static string FileName(string name) => $"{GlobalConfig.SafeFileName(name, "Labels")}_{Title}_{DateTime.Today.ToIsoDay()}.pdf";

    public static byte[] GeneratePdf(IReadOnlyList<RecordLabel> labels)
    {
        if (labels.Count == 0) throw new InvalidOperationException("There is nothing to make a label for.");
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.5f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8).FontColor(Ink));
                page.Content().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        for (var i = 0; i < Columns; i++) columns.RelativeColumn();
                    });
                    foreach (var label in labels)
                        table.Cell().Border(0.5f).BorderColor(Rule).Padding(6).ShowEntire().Element(c => Label(c, label));
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = Title, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Label(IContainer container, RecordLabel label) => container.Row(row =>
    {
        row.Spacing(6);
        row.ConstantItem(64).Height(64).Image(QrCodes.Png(label.Link)).FitArea();
        row.RelativeItem().AlignMiddle().Column(col =>
        {
            col.Spacing(2);
            col.Item().Text(label.Title).FontSize(9).SemiBold();
            if (!string.IsNullOrWhiteSpace(label.Place)) col.Item().Text(label.Place).FontColor(Muted);
            if (label.SerialNumber is { } serial) col.Item().Text($"S/N {serial}");
            col.Item().Text("Scan in Olympus: Ctrl+K").FontSize(6).FontColor(Muted);
        });
    });
}
