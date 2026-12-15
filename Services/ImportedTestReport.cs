using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// An imported test (Q37) as a PDF: "Imported past results", never the form of a test report. The first lines say that it was not done in
/// Olympus, who imported it and when; there is no signature, no reviewer and no verification code, and what the source did not give says so.
/// </summary>
public static class ImportedTestReport
{
    public const string Title = "Imported past results";

    /// <summary>What every imported test's PDF and dialog say first.</summary>
    public const string NotDoneHere = "This test was not done or signed in Olympus. The results are shown as the source file gives them.";

    /// <summary>Reads the practice's letterhead on the calling thread and renders on the pool.</summary>
    public static async Task<byte[]> GeneratePdfAsync(Sites site, Units unit, TestSession session, CancellationToken ct, DateTime? now = null)
    {
        (site, unit) = RecordedPlaces.For(session, site, unit);   // the unit and site the test names, also after a merge (D361)
        var letterhead = PracticeBrandManager.LoadLetterhead();
        return await Task.Run(() => GeneratePdf(site, unit, session, letterhead, now ?? DateTime.Now), ct);
    }

    public static byte[] GeneratePdf(Sites site, Units unit, TestSession session, ReportLetterhead letterhead, DateTime now)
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
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text(Title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text($"{site.Name} · {ExportService.UnitLabel(unit)}").FontSize(14).SemiBold();
                        col.Item().Text($"{session.TestType} · {session.TestDate.ToIsoDay()}").FontColor(PdfStyle.Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);
                    col.Item().Border(0.75f).BorderColor(PdfStyle.Rule).Background(PdfStyle.HeaderFill).Padding(8).Column(mark =>
                    {
                        mark.Item().Text($"{session.ImportedText}.").SemiBold();
                        mark.Item().Text(NotDoneHere);
                    });
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c => { c.ConstantColumn(130); c.RelativeColumn(); });
                        foreach (var (label, value) in Facts(session))
                        {
                            table.Cell().Element(Cell).Text(label).FontColor(PdfStyle.Muted);
                            table.Cell().Element(Cell).Text(value);
                        }
                    });
                    col.Item().Element(c => Results(c, session));
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"{Title}. Not a signed test report. Generated {now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(PdfStyle.Muted);
                    row.ConstantItem(60).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(PdfStyle.Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata { Title = $"{Title} · {site.Name}", Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    /// <summary>The facts over the results, as the source gives them; a missing one says "Not given". The dialog shows the same.</summary>
    public static (string Label, string Value)[] Facts(TestSession session) => new[]
    {
        ("Test date in the source", session.OriginalDateText.TextOr("Not given")),
        ("Physicist in the source", session.Physicist.TextOr("Not given")),
        ("Overall result in the source", session.OverallResult.TextOr("Not given")),
        ("Signature in Olympus", "None"),
        ("Notes", session.Notes.TextOr("None"))
    };

    private static void Results(IContainer container, TestSession session) => container.Table(table =>
    {
        table.ColumnsDefinition(c => { c.RelativeColumn(3f); c.RelativeColumn(1.4f); c.RelativeColumn(1.6f); c.RelativeColumn(1.1f); c.RelativeColumn(2.6f); });
        table.Header(h =>
        {
            foreach (var title in new[] { "Test", "Result", "Limits", "Status", "Note" }) h.Cell().Element(HeaderCell).Text(title).SemiBold();
        });
        foreach (var r in session.Results)
        {
            table.Cell().Element(Cell).Text(r.TestName);
            table.Cell().Element(Cell).Text(ResultText(r));
            table.Cell().Element(Cell).Text(LimitText(r));
            table.Cell().Element(Cell).Text(r.Status);
            table.Cell().Element(Cell).Text(r.Notes.TextOr("—"));
        }
    });

    /// <summary>"1.2 %", or "—" for a result without a value.</summary>
    public static string ResultText(TestResult r) => r.ResultValue is null ? "—" : $"{r.ResultDisplay} {r.ResultUnit}".Trim();

    /// <summary>The limits the source gives, or "Not given" (a checklist test too: Olympus did not see its items).</summary>
    public static string LimitText(TestResult r) => r.LimitMin is null && r.LimitMax is null ? "Not given"
        : TestFormat.Limits(r.LimitMin, r.LimitMax, r.Decimals, r.ResultUnit);

    private static IContainer HeaderCell(IContainer c) => c.Background(PdfStyle.HeaderFill).BorderBottom(0.75f).BorderColor(PdfStyle.Rule).Padding(4);
    private static IContainer Cell(IContainer c) => c.BorderBottom(0.5f).BorderColor(PdfStyle.Rule).Padding(4);
}
