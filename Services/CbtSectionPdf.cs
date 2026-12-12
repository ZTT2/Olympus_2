using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>One entry of a section PDF: a heading (a section, by depth) or a content block with what prints of it.</summary>
public sealed record CbtPdfEntry(int Depth, string Title, string? KindLabel = null)
{
    /// <summary>A section's heading (it is in the contents); else a content block.</summary>
    public bool IsHeading => KindLabel is null;

    /// <summary>A Markdown text's blocks.</summary>
    public IReadOnlyList<CbtTextBlock> Text { get; init; } = [];

    /// <summary>A Typst text's pages, or a picture, as image bytes.</summary>
    public IReadOnlyList<byte[]> Images { get; init; } = [];

    /// <summary>What else prints: a file's name, a web address, a video's chapters, an exercise's brief.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];
}

/// <summary>
/// A CBT section as one PDF to read away from the computer (CBT.17): a title page with a contents list of its sections (with page
/// numbers), then each section's heading and its content blocks in page order (texts with their headings and lists, Typst texts
/// and pictures as images, other kinds as a line). Addenda print under their block. Call it on the pool.
/// </summary>
public static class CbtSectionPdf
{
    /// <summary>e.g. "CT Physics_2026-12-11.pdf".</summary>
    public static string FileName(string title, DateTime day) => $"{GlobalConfig.SafeFileName(title, "CBT")}_{day.ToIsoDay()}.pdf";

    /// <summary>The entries of section <paramref name="sectionId"/> (null: the whole library) in reading order.</summary>
    public static List<CbtPdfEntry> Entries(IReadOnlyList<CbtNode> all, string library, int? sectionId)
    {
        var entries = new List<CbtPdfEntry>();
        var children = all.Where(n => n.Library == library).ToLookup(n => n.ParentId);
        if (sectionId is { } id && all.FirstOrDefault(n => n.Id == id) is { } root) entries.Add(new CbtPdfEntry(0, root.Title));
        Walk(sectionId, 1);
        return entries;

        void Walk(int? parent, int depth)
        {
            foreach (var n in children[parent].OrderBy(n => n.SortOrder).ThenBy(n => n.Id))
            {
                if (n.IsSection)
                {
                    entries.Add(new CbtPdfEntry(depth, n.Title));
                    Walk(n.Id, depth + 1);
                }
                else if (CbtKinds.IsBlock(n.Kind))
                {
                    entries.Add(EntryOf(n, depth, children));
                    foreach (var addendum in children[n.Id].Where(a => CbtKinds.IsBlock(a.Kind)).OrderBy(a => a.SortOrder).ThenBy(a => a.Id))
                        entries.Add(EntryOf(addendum, depth, children) with { KindLabel = "Addendum · " + CbtItemKind(addendum.Kind) });
                }
            }
        }
    }

    private static string CbtItemKind(string kind) => kind switch
    {
        CbtKinds.Text => "Text",
        CbtKinds.Video => "Video",
        CbtKinds.Audio => "Sound",
        CbtKinds.Picture => "Picture",
        CbtKinds.File => "File",
        CbtKinds.Link => "Web link",
        CbtKinds.Exercise => "Exercise",
        _ => kind
    };

    private static CbtPdfEntry EntryOf(CbtNode n, int depth, ILookup<int?, CbtNode> children)
    {
        var entry = new CbtPdfEntry(depth, n.Title, CbtItemKind(n.Kind));
        switch (n.Kind)
        {
            case CbtKinds.Text when n.IsTypst:
                var files = children[n.Id].Where(a => a.IsAttachment && a.ResolvedFile is not null)
                    .Select(a => (Path.GetFileName(a.FilePath!), a.ResolvedFile!)).ToList();
                var typst = TypstRenderer.Render(n.Body, files);
                return typst.IsSuccess ? entry with { Images = typst.Pages } : entry with { Lines = ["(This Typst text has errors and does not print.)"] };
            case CbtKinds.Text:
                return entry with { Text = CbtMarkdown.Parse(n.Body) };
            case CbtKinds.Picture when n.ResolvedFile is { } picture && File.Exists(picture):
                return entry with { Images = [File.ReadAllBytes(picture)], Lines = Description(n) };
            case CbtKinds.Video or CbtKinds.Audio:
                return entry with
                {
                    Lines = Description(n).Concat(Source(n)).Concat(CbtChapters.Parse(n.Chapters).Select(c => $"{c.TimeText}  {c.Title}")).ToList()
                };
            default:
                return entry with { Lines = Description(n).Concat(Source(n)).ToList() };
        }
    }

    private static List<string> Description(CbtNode n) => string.IsNullOrWhiteSpace(n.Body) || n.Kind == CbtKinds.Text ? [] : [n.Body.Trim()];

    private static IEnumerable<string> Source(CbtNode n)
    {
        if (!string.IsNullOrWhiteSpace(n.Url)) yield return n.Url;
        else if (!string.IsNullOrWhiteSpace(n.FilePath)) yield return "File: " + Path.GetFileName(n.FilePath);
    }

    public static byte[] GeneratePdf(string title, string where, IReadOnlyList<CbtPdfEntry> entries, DateTime generated)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        var headings = entries.Select((e, i) => (Entry: e, Key: "s" + i.ToString(CultureInfo.InvariantCulture))).ToList();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(0.7f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(10).FontColor(PdfStyle.Ink));
                page.Content().Column(col =>
                {
                    // The title page with the contents.
                    col.Item().Text("CBT LIBRARY").FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                    col.Item().Text(title).FontSize(20).SemiBold();
                    col.Item().PaddingBottom(14).Text(where).FontColor(PdfStyle.Muted);
                    col.Item().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingBottom(4).Text("Contents").FontSize(12).SemiBold();
                    foreach (var (entry, key) in headings.Where(h => h.Entry.IsHeading))
                        col.Item().PaddingLeft(12 * Math.Max(0, entry.Depth - 1)).PaddingTop(3).SectionLink(key).Row(row =>
                        {
                            row.RelativeItem().Text(entry.Title);
                            row.ConstantItem(40).AlignRight().Text(t => t.BeginPageNumberOfSection(key));
                        });
                    if (entries.All(e => !e.IsHeading)) col.Item().PaddingTop(3).Text("This section has no sections under it.").FontColor(PdfStyle.Muted);
                    col.Item().PageBreak();

                    foreach (var (entry, key) in headings)
                    {
                        if (entry.IsHeading)
                        {
                            col.Item().Section(key).PaddingTop(entry.Depth <= 1 ? 16 : 10).PaddingBottom(4).Text(entry.Title)
                                .FontSize(entry.Depth <= 1 ? 16 : 13).SemiBold();
                            continue;
                        }
                        col.Item().PaddingTop(10).Element(c => Block(c, entry));
                    }
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"{title} · generated {generated.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(PdfStyle.Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(PdfStyle.Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Block(IContainer container, CbtPdfEntry entry) => container.Column(col =>
    {
        col.Spacing(4);
        col.Item().Text(text =>
        {
            text.Span(entry.Title).SemiBold().FontSize(11);
            text.Span("  " + entry.KindLabel).FontSize(8).FontColor(PdfStyle.Muted);
        });
        foreach (var block in entry.Text) col.Item().Element(c => TextBlock(c, block));
        foreach (var image in entry.Images) col.Item().Image(image).FitWidth();
        foreach (var line in entry.Lines) col.Item().Text(line).FontColor(PdfStyle.Muted);
    });

    private static void TextBlock(IContainer container, CbtTextBlock block)
    {
        var (size, bold, lead) = block.Kind switch
        {
            CbtTextBlockKind.Heading1 => (14f, true, ""),
            CbtTextBlockKind.Heading2 => (12f, true, ""),
            CbtTextBlockKind.Heading3 => (11f, true, ""),
            CbtTextBlockKind.Bullet => (10f, false, "•  "),
            CbtTextBlockKind.Numbered => (10f, false, block.Number.ToString(CultureInfo.InvariantCulture) + ".  "),
            _ => (10f, false, "")
        };
        var indent = block.Kind is CbtTextBlockKind.Bullet or CbtTextBlockKind.Numbered ? 12 : 0;
        container.PaddingLeft(indent).Text(text =>
        {
            text.DefaultTextStyle(s => s.FontSize(size));
            if (lead.Length > 0) text.Span(lead);
            foreach (var span in block.Spans)
            {
                var run = text.Span(span.Text);
                if (bold || span.Bold) run.SemiBold();
                if (span.Italic) run.Italic();
                if (span.Url is not null) run.Underline();
            }
        });
    }
}
