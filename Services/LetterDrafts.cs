using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>A drafted letter or notice to a client (shared block 9): who it is for, the subject and the text the user may change.</summary>
public sealed record LetterDraft(string To, EmailAddress? Recipient, string Subject, string Body)
{
    /// <summary>"Dr Kim, North Clinic &lt;kim@north.org&gt;", for the draft's To line.</summary>
    public string ToLine => Recipient is { } r ? $"{To} <{r.Address}>" : To;
}

/// <summary>
/// Client letters and notices (shared block 9): a template with report-style tokens (<c>{name}</c>, optional <c>[[…]]</c>
/// segments, <see cref="ReportTokens.ExpandWith"/>) is filled into a <see cref="LetterDraft"/>, which the user edits and then
/// copies, saves as a PDF letter on the practice letterhead, or opens in the mail app as an unsent email draft
/// (<see cref="EmailDraftFile"/>). Olympus never sends it. Pure apart from <see cref="Pdf"/>'s rendering.
/// </summary>
public static class LetterDrafts
{
    /// <summary>Fills <paramref name="template"/>'s tokens from <paramref name="values"/> (case-sensitive names).</summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string?> values) =>
        ReportTokens.ExpandWith(template, name => values.TryGetValue(name, out var v) ? v ?? string.Empty : null);

    /// <summary>The text Copy puts on the clipboard: the subject, a blank line, the body.</summary>
    public static string CopyText(LetterDraft draft) => $"{draft.Subject}{Environment.NewLine}{Environment.NewLine}{draft.Body}";

    /// <summary>The draft as an email for the mail app (<see cref="EmailDraftFile.Write"/>), with optional attachments.</summary>
    public static EmailDraft ToEmail(LetterDraft draft, params EmailAttachment[] attachments) => new(
        draft.Recipient is { } r ? new[] { r } : Array.Empty<EmailAddress>(), Array.Empty<EmailAddress>(), draft.Subject,
        draft.Body.Replace("\r\n", "\n"), attachments);

    /// <summary>e.g. "North Clinic_CT 2_Notice_2026-12-11.pdf": each part made safe for file names.</summary>
    public static string FileName(string kind, DateTime day, params string?[] parts) =>
        string.Join("_", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => GlobalConfig.SafeFileName(p!, "Letter")).Append(kind).Append(day.ToIsoDay())) + ".pdf";

    private const string Ink = "#111113", Muted = "#5F5F66";
    private const float PhotoHeight = 6.5f;   // inches: two lines of text and the letterhead still fit on the page

    /// <summary>The draft as a letter on the practice letterhead: date, To, subject, the text as typed, then any photos under it, each with its caption.</summary>
    public static byte[] Pdf(LetterDraft draft, DateTime day, ReportLetterhead letterhead, IReadOnlyList<(string Caption, byte[] Picture)>? photos = null)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.9f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(10.5f).FontColor(Ink));
                page.Header().Element(c => ReportLetterhead.Compose(c, letterhead));
                page.Content().PaddingVertical(18).Column(col =>
                {
                    col.Spacing(6);
                    col.Item().Text(day.ToString("d MMMM yyyy", CultureInfo.CurrentCulture));
                    col.Item().PaddingTop(8).Text("To: " + draft.To);
                    col.Item().PaddingTop(8).Text(draft.Subject).SemiBold().FontSize(12);
                    foreach (var paragraph in draft.Body.Replace("\r\n", "\n").Split("\n\n"))
                        col.Item().PaddingTop(6).Text(paragraph.Trim('\n'));
                    foreach (var (caption, picture) in photos ?? [])
                        col.Item().PaddingTop(10).ShowEntire().Column(photo =>
                        {
                            photo.Item().Text(caption).SemiBold();
                            photo.Item().PaddingTop(4).MaxHeight(PhotoHeight, Unit.Inch).Image(picture).FitArea();
                        });
                });
                page.Footer().AlignRight().Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = draft.Subject, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }
}
