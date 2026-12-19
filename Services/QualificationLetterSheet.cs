using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Models.Compliance;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The physicist qualification letter as a PDF (B3.05): one site and year, each physicist's certifications, registrations and licences with their numbers and
/// expiry days, and the continuing education total of the year, for an accreditation or MQSA file. Credentials that are expired on the letter's day are marked
/// as expired, never left out. Call it on the pool.
/// </summary>
public static class QualificationLetterSheet
{
    public static byte[] GeneratePdf(QualificationLetter letter, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.8f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(10).FontColor(PdfStyle.Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text("QUALIFICATIONS OF MEDICAL PHYSICISTS").FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text($"{letter.Site}, {letter.Year}").FontSize(14).SemiBold();
                    });
                });
                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text(letter.Day.ToString("d MMMM yyyy", CultureInfo.CurrentCulture));
                    col.Item().Text("To whom it may concern:");
                    col.Item().Text($"The physicists below perform the medical physics testing of the equipment at {letter.Site}. Their certifications, state registrations and licences, " +
                                    $"as held on {letter.Day.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}, and their continuing education of {letter.Year} are listed for your file.");
                    if (letter.People.Count == 0) col.Item().Text("No physicist is named on this letter.").FontColor(PdfStyle.Muted);
                    foreach (var person in letter.People) col.Item().ShowEntire().Element(c => Person(c, person, letter));
                    if (letter.ExpiredCount > 0)
                        col.Item().Text($"{letter.ExpiredCount} credential{(letter.ExpiredCount == 1 ? " is" : "s are")} marked expired: renew {(letter.ExpiredCount == 1 ? "it" : "them")} before this letter is filed.")
                            .FontColor(PdfStyle.Muted).Italic();
                    col.Item().PaddingTop(10).Text("Sincerely,");
                    col.Item().PaddingTop(24).Text(letter.PreparedBy).SemiBold();
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5)
                    .Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus from the physicists' credentials").FontSize(7).FontColor(PdfStyle.Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = letter.Title, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Person(IContainer container, QualificationPerson person, QualificationLetter letter) =>
        container.BorderBottom(0.5f).BorderColor(PdfStyle.Rule).PaddingBottom(8).Column(col =>
        {
            col.Spacing(3);
            col.Item().Text(person.Name).SemiBold().FontSize(12);
            if (!person.HasCredentials) col.Item().Text("No credential is recorded.").FontColor(PdfStyle.Muted);
            foreach (var c in person.Ordered)
            {
                var status = c.StatusOn(letter.Day);
                var line = string.Join(", ", new[] { c.Title, c.Issuer, c.State, string.IsNullOrWhiteSpace(c.Number) ? null : "no. " + c.Number }.Where(s => !string.IsNullOrWhiteSpace(s)));
                col.Item().Text(t =>
                {
                    t.Span($"{c.KindText}: ").FontColor(PdfStyle.Muted);
                    t.Span(line);
                    t.Span(" · " + (c.Expiry is { } e ? (status == CredentialStatus.Expired ? "EXPIRED " : "valid to ") + e.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : "no expiry")).FontColor(PdfStyle.Muted);
                });
            }

            col.Item().Text(t =>
            {
                t.Span($"Continuing education {letter.Year}: ").FontColor(PdfStyle.Muted);
                t.Span(person.Education.Text);
            });
        });
}
