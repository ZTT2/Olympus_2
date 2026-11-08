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

/// <summary>A dosimetry report laid out for reading: the facts, the results, and the working that produced them.</summary>
public sealed class DoseReportDisplay
{
    public DoseReportDisplay(DoseReport report, string? siteName, IReadOnlyList<Units> units)
    {
        Report = report;
        SiteName = siteName;
        UnitsText = units.Count == 0 ? "—" : string.Join("; ", units.Select(u => $"{ExportService.UnitLabel(u)} ({u.Modality}, S/N {u.SerialNumber})"));
        var fields = DoseWorksheet.FieldsFor(report.ExamType, report.Method);
        Inputs = fields.Where(f => report.Inputs.TryGetValue(f.Key, out var v) && !string.IsNullOrWhiteSpace(v))
            .Select(f => $"{f.Label}: {report.Inputs[f.Key]} {f.Unit}".TrimEnd()).ToList();
        var calc = DoseWorksheet.Calculate(report.ExamType, report.Method, report.Inputs);
        Steps = calc.Steps;
        Results = report.Results.Where(r => r.Value is not null).Select(r => $"{r.Key}: {DoseWorksheet.F(r.Value!.Value)}").ToList();
    }

    public DoseReport Report { get; }

    /// <summary>The practice brand printed at the top of the first page (glossary: report letterhead); none by default.</summary>
    public ReportLetterhead Letterhead { get; set; } = ReportLetterhead.None;
    public string? SiteName { get; }
    public string UnitsText { get; }
    public IReadOnlyList<string> Inputs { get; }
    public IReadOnlyList<string> Steps { get; }
    public IReadOnlyList<string> Results { get; }

    /// <summary>Exam date for list columns. TreeDataGrid can't parse a method call on a DateTime in a column, so format it here.</summary>
    public string ExamDateText => Report.ExamDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string Title => $"{Report.ExamType} · {Report.ExamDate:yyyy-MM-dd}";
    public string PatientText => string.IsNullOrWhiteSpace(Report.PatientName) ? $"MRN {Report.PatientMrn}" : $"{Report.PatientName} · MRN {Report.PatientMrn}";
    public string MethodText => Report.Method ?? "—";
    public string PhysicistText => Report.Physicist ?? "—";
    public bool HasNotes => !string.IsNullOrWhiteSpace(Report.Notes);
    public string ResultSummary => Results.FirstOrDefault() ?? "No result";
}

/// <summary>Builds the dosimetry report PDF (same look as the test reports).</summary>
public static class DoseReportService
{
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";

    public static string DefaultFileName(DoseReportDisplay d) =>
        string.Join("_", GlobalConfig.SafeFileName(d.SiteName, "Site"), "Dosimetry", GlobalConfig.SafeFileName(d.Report.ExamType, "Exam"),
            GlobalConfig.SafeFileName(d.Report.PatientMrn, "MRN"), d.Report.ExamDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) + ".pdf";

    public static byte[] GeneratePdf(DoseReportDisplay d)
    {
        TestReportService.Configure();
        using var ms = new MemoryStream();
        Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontSize(9).FontColor(Ink).FontFamily("Lato"));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(l => ReportLetterhead.Compose(l, d.Letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text("PATIENT DOSIMETRY REPORT · CONFIDENTIAL").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        col.Item().Text(d.Title).FontSize(13).SemiBold();
                        col.Item().Text(d.SiteName ?? "").FontColor(Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);
                    col.Item().Element(c => Facts(c, d));
                    col.Item().Element(c => List(c, "Results", d.Results, bold: true));
                    col.Item().Element(c => List(c, "Values used", d.Inputs));
                    col.Item().Element(c => List(c, "Calculation", d.Steps));
                    if (d.HasNotes) col.Item().Element(c => List(c, "Notes", new[] { d.Report.Notes! }));
                    col.Item().PaddingTop(16).Text($"Medical physicist: {d.PhysicistText}").FontSize(8).FontColor(Muted);
                    col.Item().Text("These are estimates from the values shown. The uncertainty of patient dose estimates is typically 20–50 %.")
                        .FontSize(7.5f).FontColor(Muted);
                });
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = d.Title, Author = d.PhysicistText, Creator = d.Letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(ms);
        return ms.ToArray();
    }

    private static void Facts(IContainer c, DoseReportDisplay d) => c.Table(t =>
    {
        t.ColumnsDefinition(cols =>
        {
            cols.ConstantColumn(110);
            cols.RelativeColumn();
        });
        foreach (var (k, v) in new[]
                 {
                     ("Patient", d.PatientText), ("Exam", d.Report.ExamType), ("Exam date", d.Report.ExamDate.ToString("D", CultureInfo.CurrentCulture)),
                     ("Units", d.UnitsText), ("Method", d.MethodText)
                 })
        {
            t.Cell().PaddingVertical(2).Text(k).FontColor(Muted);
            t.Cell().PaddingVertical(2).Text(v);
        }
    });

    private static void List(IContainer c, string title, IEnumerable<string> lines, bool bold = false) => c.Column(col =>
    {
        col.Item().Text(title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
        foreach (var line in lines)
        {
            var text = col.Item().PaddingTop(2).Text(line);
            if (bold) text.SemiBold().FontSize(10);
        }
    });
}
