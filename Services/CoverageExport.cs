using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// What a coverage matrix export prints (SUI.04): the suite and which version, the requirement set and its source with edition and link,
/// the dataset's verification text (the draft label until verified), the rows and the counts.
/// </summary>
public sealed record CoverageDocument(string SuiteName, string VersionText, RequirementSet Set, RequirementSource Source, string VerificationText,
    IReadOnlyList<CoverageRow> Rows, DateTime Made, ReportLetterhead? Letterhead = null)
{
    public CoverageSummary Summary => SuiteCoverage.Summarise(Rows);
}

/// <summary>The coverage matrix as CSV and as a PDF on the practice letterhead (SUI.04). Pure apart from the fonts; call the PDF on the pool.</summary>
public static class CoverageExport
{
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string Bad = "#B42318";
    private const string Warn = "#B54708";
    private const string Ok = "#067647";

    public static readonly IReadOnlyList<string> Headers =
        ["State", "Group", "Requirement", "Frequency", "Tolerance", "Source", "Reference", "Tests", "Requirement id", "Dataset"];

    /// <summary>e.g. "CT coverage - ACR CT annual physicist survey_2026-12-13.csv".</summary>
    public static string FileName(CoverageDocument d, string extension) =>
        $"{GlobalConfig.SafeFileName($"{d.SuiteName} coverage - {d.Set.Name}", "Coverage")}_{d.Made.ToIsoDay()}.{extension}";

    public static string BuildCsv(CoverageDocument d) =>
        CsvWriter.Build(Headers, d.Rows.Select(r => new[]
        {
            r.StateText, r.Requirement.Group, r.Requirement.Name, r.Requirement.Frequency, r.Requirement.Tolerance,
            $"{d.Source.Title}, {d.Source.Edition}", r.Requirement.Reference, r.TestsText, r.Requirement.Id, d.VerificationText
        }));

    public static byte[] GeneratePdf(CoverageDocument d)
    {
        ArgumentNullException.ThrowIfNull(d);
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter.Landscape());
                page.Margin(0.5f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8.5f).FontColor(Ink));
                page.Header().Column(header =>
                {
                    if (d.Letterhead is { } letterhead) header.Item().ShowOnce().Element(l => ReportLetterhead.Compose(l, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text($"{d.SuiteName} · {d.VersionText}").FontSize(9).SemiBold().FontColor(Muted);
                        col.Item().Text($"Accreditation coverage: {d.Set.Name}").FontSize(14).SemiBold();
                        col.Item().Text($"{d.Source.Title}, {d.Source.Edition} · {d.Source.Url}").FontColor(Muted);
                        col.Item().Text($"{d.VerificationText} · {d.Summary.Text}").SemiBold();
                    });
                });
                page.Content().PaddingVertical(8).Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(70);
                        c.RelativeColumn(2);
                        c.RelativeColumn(3);
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(3);
                        c.RelativeColumn(2.4f);
                        c.RelativeColumn(3);
                    });
                    table.Header(h =>
                    {
                        foreach (var head in new[] { "State", "Group", "Requirement", "Frequency", "Tolerance", "Reference", "Tests" })
                            h.Cell().BorderBottom(1).BorderColor(Rule).PaddingBottom(4).Text(head).SemiBold();
                    });
                    foreach (var r in d.Rows)
                    {
                        Cell(table).Text(r.StateText).SemiBold().FontColor(r.State switch
                        {
                            CoverageState.Covered => Ok,
                            CoverageState.Partly => Warn,
                            _ => Bad
                        });
                        Cell(table).Text(r.Requirement.Group);
                        Cell(table).Text(r.Requirement.Name);
                        Cell(table).Text(r.Requirement.Frequency);
                        Cell(table).Text(r.Requirement.Tolerance);
                        Cell(table).Text(r.Requirement.Reference).FontColor(Muted);
                        Cell(table).Text(r.TestsText);
                    }
                });
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Requirement names are paraphrased; check each value against the source. Made {d.Made.ToIsoDay()}.")
                        .FontSize(7).FontColor(Muted);
                    row.ConstantItem(60).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = $"{d.SuiteName} coverage: {d.Set.Name}", Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static IContainer Cell(TableDescriptor table) => table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(3).PaddingRight(4);
}
