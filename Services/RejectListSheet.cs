using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Compliance;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>One line of the reject list: the item, where it is, what the check found and who made it.</summary>
public sealed record RejectLine(string Site, string ItemCode, string Kind, string? Location, DateTime? CheckDate, string? Findings, string? CheckedBy);

/// <summary>
/// The lead apron reject list as a PDF (Q42, Lead Apron tab): the items whose latest check was a reject, by site, so the site can take them out of use.
/// It holds items and checks only, never a dose or a person's record. Call it on the pool.
/// </summary>
public static class RejectListSheet
{
    public const string Title = "Lead apron reject list";

    public static string FileName(DateTime day) => $"Reject-list_{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.pdf";

    /// <summary>The lines for the sites in <paramref name="sites"/> (name, id), the newest rejected check of each item on the list.</summary>
    public static List<RejectLine> Lines(IEnumerable<KeyValuePair<string, int>> sites, DateTime today)
    {
        var lines = new List<RejectLine>();
        foreach (var (name, id) in sites)
            foreach (var line in LeadApron.RejectList(id, today))
            {
                var check = LeadApron.ChecksOf(line.Item.Id).Where(c => c.Result == LeadApron.Reject).OrderByDescending(c => c.Date).FirstOrDefault();
                lines.Add(new RejectLine(name, line.Item.ItemCode, line.Item.KindText, line.Item.Location, check?.Date, check?.Findings, check?.CheckedBy));
            }

        return lines.OrderBy(l => l.Site, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.ItemCode, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static byte[] GeneratePdf(IReadOnlyList<RejectLine> lines, DateTime today, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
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
                        col.Item().Text($"As of {today.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}").FontSize(14).SemiBold();
                    });
                });
                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(8);
                    if (lines.Count == 0) col.Item().Text("No item is on the reject list.");
                    foreach (var group in lines.GroupBy(l => l.Site))
                    {
                        col.Item().Text(group.Key).SemiBold().FontSize(12);
                        foreach (var l in group)
                            col.Item().BorderBottom(0.5f).BorderColor(PdfStyle.Rule).PaddingBottom(4).Column(item =>
                            {
                                item.Item().Text($"{l.ItemCode}, {l.Kind}" + (string.IsNullOrWhiteSpace(l.Location) ? "" : $", {l.Location}")).SemiBold();
                                var detail = string.Join(" · ", new[] { l.CheckDate?.ToString("d MMM yyyy", CultureInfo.CurrentCulture), l.CheckedBy, l.Findings }.Where(s => !string.IsNullOrWhiteSpace(s)));
                                if (detail.Length > 0) item.Item().Text(detail).FontColor(PdfStyle.Muted);
                            });
                    }
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5)
                    .Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(PdfStyle.Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = Title, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }
}
