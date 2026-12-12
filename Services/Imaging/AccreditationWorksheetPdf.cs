using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Imaging;

/// <summary>What the accreditation worksheet PDF prints: the practice letterhead, the field list, the accepted series and when it was made.</summary>
public sealed record AccreditationWorksheetDocument(ReportLetterhead Letterhead, WorksheetDefinition Definition, IReadOnlyList<AcceptedSeries> Series,
    DateTime Made, string? Subject = null);

/// <summary>
/// The accreditation worksheet as a PDF (DCM.20): a summary page (series against modules, with each module's state), then one page per
/// module in the ACR's order (it runs on when many series are accepted) with every series' values, limits and verdicts and the station slices with the analysis ROIs. Every page
/// names the field list version and asks for a check against the current ACR form. Call it on the pool.
/// </summary>
public static class AccreditationWorksheetPdf
{
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string Bad = "#B42318";
    private const float ImageBox = 150, ContentWidth = 525, ImageGap = 8;
    private const int ImagesPerRow = 4;

    /// <summary>e.g. "ACR CT accreditation worksheet_2026-12-11.pdf".</summary>
    public static string FileName(WorksheetDefinition definition, DateTime made) =>
        $"{GlobalConfig.SafeFileName(definition.Name, "Accreditation worksheet")}_{made.ToIsoDay()}.pdf";

    public static byte[] GeneratePdf(AccreditationWorksheetDocument d)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (d.Series.Count == 0) throw new InvalidOperationException("Accept at least one series for the worksheet first.");
        var definition = d.Definition;
        var rows = AccreditationWorksheet.Build(definition, d.Series);
        var statuses = AccreditationWorksheet.Statuses(definition, d.Series);
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document =>
            {
                document.Page(page =>
                {
                    Setup(page, d, "Summary");
                    page.Content().PaddingVertical(10).Column(col => Summary(col, d, statuses));
                });
                foreach (var module in definition.Modules)
                    document.Page(page =>
                    {
                        Setup(page, d, module.Title);
                        page.Content().PaddingVertical(10).Column(col => Module(col, d, module, rows.Where(r => r.ModuleId == module.Id).ToList()));
                    });
            })
            .WithMetadata(new DocumentMetadata { Title = definition.Name, Creator = d.Letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Setup(PageDescriptor page, AccreditationWorksheetDocument d, string heading)
    {
        page.Size(PageSizes.Letter);
        page.Margin(0.6f, Unit.Inch);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(9).FontColor(Ink));
        page.Header().Column(header =>
        {
            header.Item().ShowOnce().Element(l => ReportLetterhead.Compose(l, d.Letterhead));
            header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
            {
                col.Item().Text(d.Definition.Name).FontSize(9).SemiBold().FontColor(Muted);
                col.Item().Text(heading).FontSize(14).SemiBold();
                col.Item().Text(d.Subject is { Length: > 0 } s ? $"{d.Definition.Phantom} · {s}" : d.Definition.Phantom).FontColor(Muted);
            });
        });
        page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
        {
            row.RelativeItem().Text($"{d.Definition.FieldListCaption} Made {d.Made.ToIsoDay()} by {d.Letterhead.CreatorName}.")
                .FontSize(7).FontColor(Muted);
            row.ConstantItem(60).AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                t.CurrentPageNumber();
                t.Span(" / ");
                t.TotalPages();
            });
        });
    }

    private static void Summary(ColumnDescriptor col, AccreditationWorksheetDocument d, IReadOnlyList<WorksheetModuleStatus> statuses)
    {
        col.Spacing(10);
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2);
                c.RelativeColumn(3);
                c.RelativeColumn(2);
            });
            table.Header(h =>
            {
                foreach (var head in new[] { d.Definition.SeriesLabel, "Description", "Accepted" })
                    h.Cell().BorderBottom(1).BorderColor(Rule).PaddingBottom(4).Text(head).SemiBold();
            });
            foreach (var s in d.Series)
            {
                Cell(table).Text(s.Label).SemiBold();
                Cell(table).Text(string.IsNullOrWhiteSpace(s.CriteriaText) ? s.Description : $"{s.Description}\n{s.CriteriaText}");
                Cell(table).Text(s.AcceptedAt.ToString("g", CultureInfo.CurrentCulture));
            }
        });
        col.Item().Text("Modules").FontSize(11).SemiBold();
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(4);
                foreach (var _ in d.Series) c.RelativeColumn(2);
            });
            table.Header(h =>
            {
                h.Cell().BorderBottom(1).BorderColor(Rule).PaddingBottom(4).Text("Module").SemiBold();
                foreach (var s in d.Series) h.Cell().BorderBottom(1).BorderColor(Rule).PaddingBottom(4).Text(s.Label).SemiBold();
            });
            foreach (var module in d.Definition.Modules)
            {
                Cell(table).Text(module.Title);
                foreach (var s in d.Series)
                {
                    var state = statuses.First(x => x.ModuleId == module.Id && x.Series == s.Label).State;
                    var text = Cell(table).Text(AccreditationWorksheet.StateText(state));
                    if (state == WorksheetModuleState.Fail) text.FontColor(Bad).SemiBold();
                }
            }
        });
        col.Item().Text("Ok: every judged value passes · Confirm: a value to read by eye, judge or measure · Fail: a value outside its limit · Info: values recorded only.")
            .FontSize(8).FontColor(Muted);
        if (d.Definition.Note.Length > 0) col.Item().Text(d.Definition.Note).FontSize(8).FontColor(Muted);
    }

    private static void Module(ColumnDescriptor col, AccreditationWorksheetDocument d, WorksheetModule module, IReadOnlyList<WorksheetRow> rows)
    {
        col.Spacing(10);
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2);
                c.RelativeColumn(3);
                c.RelativeColumn(2);
                c.RelativeColumn(3);
                c.RelativeColumn(1.4f);
            });
            table.Header(h =>
            {
                foreach (var head in new[] { d.Definition.SeriesLabel, "Field", "Value", "Limit", "Result" })
                    h.Cell().BorderBottom(1).BorderColor(Rule).PaddingBottom(4).Text(head).SemiBold();
            });
            foreach (var r in rows)
            {
                Cell(table).Text(r.Series);
                Cell(table).Column(c =>
                {
                    c.Item().Text(r.Field);
                    if (r.Note.Length > 0) c.Item().Text(r.Note).FontSize(7.5f).FontColor(Muted);
                });
                Cell(table).Text(r.ValueText);
                Cell(table).Text(r.Limit);
                var verdict = Cell(table).Text(r.VerdictText);
                if (r.Verdict == WorksheetVerdict.Fail) verdict.FontColor(Bad).SemiBold();
            }
        });
        // The module's slices of every series (series by series, stations in the module's order), up to four in a row.
        var images = d.Series.SelectMany(s => module.Stations.Select(st => s.Images.FirstOrDefault(i => i.Station == st)))
            .OfType<AcceptedImage>().Where(i => i.Png.Length > 0).ToList();
        if (images.Count == 0) return;
        int perRow = Math.Min(ImagesPerRow, images.Count);
        float box = Math.Min(ImageBox, (ContentWidth - ImageGap * (perRow - 1)) / perRow);
        foreach (var chunk in images.Chunk(ImagesPerRow))
            col.Item().ShowEntire().Row(row =>
            {
                row.Spacing(ImageGap);
                foreach (var image in chunk)
                    row.ConstantItem(box).Column(tile =>
                    {
                        tile.Item().Height(box).Background(Colors.Black).Image(image.Png).FitArea();
                        tile.Item().Text(image.Caption).FontSize(7).FontColor(Muted);
                    });
            });
    }

    private static IContainer Cell(TableDescriptor table) => table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3).PaddingRight(4);
}
