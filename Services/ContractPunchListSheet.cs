using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Models.Testing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The vendor punch list as a PDF (B5.27): the contract promises the unit's acceptance test missed, each with the promised value,
/// what was measured, the conditions and the contract clause, then the promises that were not tested or cannot be compared in the
/// field (for information); an acceptance test that is not signed prints the "DRAFT" banner. It holds the unit's label and the test's date, never a person's record. Call it on the pool.
/// </summary>
public static class ContractPunchListSheet
{
    public const string Title = "Vendor punch list";

    public static string FileName(string unitLabel, DateTime day) =>
        $"Punch-list_{string.Concat(unitLabel.Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-')}_{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.pdf";

    public static byte[] GeneratePdf(string unitLabel, string siteName, DateTime? testDate, IReadOnlyList<ContractLine> lines, ReportLetterhead letterhead, bool signed = true)
    {
        TestReportService.Configure();
        var missed = ContractSpecs.PunchList(lines);
        var others = lines.Where(l => l.Verdict is ContractVerdict.NotTested or ContractVerdict.NotComparable or ContractVerdict.NeedsTolerance or ContractVerdict.UnitsDiffer).ToList();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.7f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(10).FontColor(PdfStyle.Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text(Title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text(unitLabel).FontSize(14).SemiBold();
                        col.Item().Text(string.Join(" · ", new[] { siteName, testDate is { } d ? "Acceptance test " + d.ToString("d MMMM yyyy", CultureInfo.CurrentCulture) : null }
                            .Where(s => !string.IsNullOrWhiteSpace(s)))).FontColor(PdfStyle.Muted);
                    });
                });
                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(8);
                    if (!signed) col.Item().Border(1).BorderColor(Colors.Red.Medium).Padding(4).Text(ContractSpecs.DraftBanner).Bold().FontColor(Colors.Red.Medium);
                    col.Item().Text(missed.Count == 0 ? "No promise in the contract was missed." : $"{missed.Count} promise{(missed.Count == 1 ? "" : "s")} missed:").SemiBold();
                    foreach (var l in missed) Line(col, l);
                    if (others.Count == 0) return;
                    col.Item().PaddingTop(6).Text("For information (not on the punch list)").SemiBold().FontColor(PdfStyle.Muted);
                    foreach (var l in others) Line(col, l);
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5)
                    .Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(PdfStyle.Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = Title, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Line(ColumnDescriptor col, ContractLine l) =>
        col.Item().BorderBottom(0.5f).BorderColor(PdfStyle.Rule).PaddingBottom(4).Column(item =>
        {
            item.Item().Text(l.Spec.Quantity + " · " + l.VerdictText).SemiBold();
            var promised = "Promised " + l.PromisedText;
            var found = l.Measured is null ? null : "Measured " + l.MeasuredText + (l.DeviationText.Length > 0 ? $" ({l.DeviationText})" : "");
            item.Item().Text(string.Join(" · ", new[] { promised, found }.Where(s => !string.IsNullOrWhiteSpace(s))));
            var detail = string.Join(" · ", new[] { l.Spec.Conditions, l.Spec.Clause is { Length: > 0 } c ? "Clause " + c : null }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (detail.Length > 0) item.Item().Text(detail).FontColor(PdfStyle.Muted);
        });
}
