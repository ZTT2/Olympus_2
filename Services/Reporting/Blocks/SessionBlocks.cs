using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Imaging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The session notes, the general notes of the suite, or the entries of one input page item, as a section of a test report.</summary>
internal sealed class NotesBlock : IBlockRenderer
{
    /// <summary>The block type this renderer draws.</summary>
    public string Type => "notes";

    /// <summary>Draws the notes: one paragraph per suite note, or the session notes as one text.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var title = block.Str("title") ?? "Notes";
        if (block.Str("style") == "practice")
        {
            // A grey title bar in bold italic accent, then the notes in italic accent, as the practice's comments box.
            var accent = context.Layout.Styles.Accent;
            var paragraphs = Paragraphs(block, context);
            container.Column(col =>
            {
                col.Item().Background(ReportStyle.GridLabelFill).PaddingVertical(2).PaddingHorizontal(5)
                    .Text(title).FontSize(9).Bold().Italic().FontColor(accent);
                foreach (var paragraph in paragraphs.Where(p => !string.IsNullOrWhiteSpace(p)))
                    col.Item().PaddingTop(4).PaddingHorizontal(5).Text(paragraph).FontSize(ReportStyle.GridTextSize).Italic().FontColor(accent);
            });
            return;
        }

        if (IsSuiteSource(block) || IsPageSource(block))
        {
            var notes = Paragraphs(block, context);
            ReportStyle.Section(container, title, inner => inner.Column(col =>
            {
                col.Spacing(4);
                foreach (var note in notes)
                    col.Item().Text(note);
            }));
            return;
        }

        ReportStyle.Section(container, title, inner => inner.Text(context.Session.Notes ?? string.Empty));
    }

    /// <summary>True when the chosen source has no text to print.</summary>
    public bool IsEmpty(ReportBlock block, ReportContext context) => Paragraphs(block, context).All(string.IsNullOrWhiteSpace);

    private static bool IsSuiteSource(ReportBlock block) =>
        string.Equals(block.Str("source"), "suite", StringComparison.Ordinal);

    /// <summary>True for source "page": the entries of the input page item named by <c>pageItem</c> (a section's comments box).</summary>
    private static bool IsPageSource(ReportBlock block) =>
        string.Equals(block.Str("source"), "page", StringComparison.Ordinal);

    /// <summary>The paragraphs of the chosen source: the suite's general notes, the page item's entries, or the session notes.</summary>
    private static IReadOnlyList<string> Paragraphs(ReportBlock block, ReportContext context) =>
        IsSuiteSource(block) ? SuiteNotes(context)
        : IsPageSource(block) ? ReportPageData.ItemTexts(context, block.Str("pageItem"))
        : new[] { context.Session.Notes ?? string.Empty };

    private static IReadOnlyList<string> SuiteNotes(ReportContext context) =>
        context.Suite?.GeneralNotes ?? (IReadOnlyList<string>?)context.Protocol?.GeneralNotes ?? Array.Empty<string>();
}

/// <summary>The sign-off of a test report: the electronic signature when the session is signed, else the sign-off lines to fill in by hand.</summary>
internal sealed class SignatureBlock : IBlockRenderer
{
    /// <summary>The block type this renderer draws.</summary>
    public string Type => "signature";

    /// <summary>Draws the signature box for a signed session, or the sign-off lines for an unsigned one.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var session = context.Session;
        if (block.Str("style") == "practice")
        {
            ComposePractice(container, block, context);
            return;
        }

        if (block.Flag("showSigned", true) && session.IsSigned)
        {
            container.PaddingTop(10).Border(0.75f).BorderColor(ReportStyle.Rule).Padding(8).Column(col =>
            {
                col.Item().Text("ELECTRONICALLY SIGNED").FontSize(7.5f).SemiBold().FontColor(ReportStyle.Muted).LetterSpacing(0.08f);
                col.Item().Text($"{session.SignedBy}, {session.SignedCredentials}").FontSize(10).SemiBold();
                var signed = session.SignedDate!.Value.ToLocalTime().ToString("f", CultureInfo.CurrentCulture);
                col.Item().Text($"Signed {signed}").FontSize(8).FontColor(ReportStyle.Muted);
                if (session.Version > 1)
                    col.Item().Text($"Amended after signing: version {session.Version}. The audit trail records each change and its reason.")
                        .FontSize(8).FontColor(ReportStyle.Muted);
                if (SupervisedLine(context) is { } supervised) col.Item().Text(supervised).FontSize(8).FontColor(ReportStyle.Muted);
                if (context.CertificateNote is { } note) col.Item().Text(note).FontSize(8).FontColor(ReportStyle.Muted);
            });
            return;
        }

        var lines = block.Strings("lines");
        if (lines.Count == 0) return;

        container.PaddingTop(10).Row(row =>
        {
            row.Spacing(24);
            for (var i = 0; i < lines.Count; i++)
            {
                var text = ReportTokens.Expand(lines[i], context);
                var cell = i == 0 ? row.RelativeItem() : row.ConstantItem(150);
                cell.Column(col =>
                {
                    col.Item().PaddingTop(18).BorderBottom(0.75f).BorderColor(ReportStyle.Ink).Text(" ");
                    col.Item().Text(text).FontSize(8).FontColor(ReportStyle.Muted);
                });
            }
        });
    }

    /// <summary>"Tested by Sam Lee · Supervised and signed by Dr Jane Smith" for a signed supervised trainee's test (D306), else null.</summary>
    internal static string? SupervisedLine(ReportContext context) =>
        context.Session.IsSigned && context.Review?.TestedBy is { Length: > 0 } trainee
            ? $"Tested by {trainee} · Supervised and signed by {context.Session.SignedBy}"
            : null;

    /// <summary>The signature picture width in points.</summary>
    internal const float PictureWidth = 140;

    /// <summary>
    /// The practice sign-off: no rule lines; for a signed session the signer's handwritten signature picture (when uploaded) above
    /// the lines; the first line bold accent, the rest italic accent.
    /// </summary>
    private static void ComposePractice(IContainer container, ReportBlock block, ReportContext context)
    {
        var accent = context.Layout.Styles.Accent;
        var lines = block.Strings("lines").Select(l => ReportTokens.Expand(l, context).Trim()).Where(l => l.Length > 0).ToList();
        var picture = context.Session.IsSigned ? context.SignatureImage : null;
        container.PaddingTop(6).Column(col =>
        {
            if (picture is { Length: > 0 })
                col.Item().Width(PictureWidth).Image(picture).FitWidth();
            for (var i = 0; i < lines.Count; i++)
            {
                var text = col.Item().Text(lines[i]).FontSize(9).FontColor(accent);
                if (i == 0) text.Bold();
                else text.Italic();
            }
            if (SupervisedLine(context) is { } supervised) col.Item().Text(supervised).FontSize(8).Italic().FontColor(accent);
            if (context.CertificateNote is { } note) col.Item().Text(note).FontSize(8).Italic().FontColor(accent);
        });
    }
}

/// <summary>The key images of the session, a number of pictures per row, each with an optional caption.</summary>
internal sealed class KeyImagesBlock : IBlockRenderer
{
    /// <summary>The block type this renderer draws.</summary>
    public string Type => "keyImages";

    /// <summary>Draws the key images in rows; a missing picture prints only its caption, in the failure colour.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var perRow = Math.Clamp((int)Math.Round(block.Num("perRow") ?? 2), 1, 3);
        var showCaptions = block.Flag("showCaptions", true);
        var images = context.KeyImages;

        ReportStyle.Section(container, block.Str("title") ?? "Images", body => body.Column(col =>
        {
            col.Spacing(10);
            for (var i = 0; i < images.Count; i += perRow)
            {
                var rowImages = images.Skip(i).Take(perRow).ToList();
                col.Item().ShowEntire().Row(row =>
                {
                    row.Spacing(10);
                    foreach (var image in rowImages)
                    {
                        var missing = image.Png.Length == 0;
                        row.RelativeItem().Column(cell =>
                        {
                            cell.Spacing(3);
                            if (!missing) cell.Item().Image(image.Png).FitWidth();
                            if (missing || showCaptions)
                                cell.Item().Text(image.Caption).FontSize(8).FontColor(missing ? ReportStyle.FailColor : ReportStyle.Muted);
                        });
                    }

                    for (var pad = rowImages.Count; pad < perRow; pad++)
                        row.RelativeItem();
                });
            }
        }));
    }

    /// <summary>True when the session has no key images.</summary>
    public bool IsEmpty(ReportBlock block, ReportContext context) => context.KeyImages.Count == 0;
}

/// <summary>The follow-ups of the session: the open ones, or all of them when the filter says so.</summary>
internal sealed class FollowUpsBlock : IBlockRenderer
{
    /// <summary>The block type this renderer draws.</summary>
    public string Type => "followUps";

    /// <summary>Draws one line per follow-up: the title, then the severity.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var items = Items(block, context);
        ReportStyle.Section(container, block.Str("title") ?? "Follow-ups", body => body.Column(col =>
        {
            col.Spacing(6);
            foreach (var item in items)
            {
                var severity = string.IsNullOrWhiteSpace(item.Severity) ? "No severity" : item.Severity;
                col.Item().Column(line =>
                {
                    line.Item().Text(item.Title).SemiBold();
                    line.Item().Text(severity).FontSize(8).FontColor(ReportStyle.Muted);
                });
            }
        }));
    }

    /// <summary>True when the filter leaves no follow-up to list.</summary>
    public bool IsEmpty(ReportBlock block, ReportContext context) => Items(block, context).Count == 0;

    internal static IReadOnlyList<ReportFollowUp> Items(ReportBlock block, ReportContext context)
    {
        if (string.Equals(block.Str("filter"), "all", StringComparison.Ordinal)) return context.FollowUps;
        return context.FollowUps.Where(f => f.IsOpen).ToList();
    }
}

/// <summary>The block renderers of the session blocks: notes, signature, key images and follow-ups.</summary>
public static class SessionBlocks
{
    /// <summary>Every session block renderer, for the block renderer registry.</summary>
    public static IReadOnlyList<IBlockRenderer> All { get; } = new IBlockRenderer[]
    {
        new NotesBlock(),
        new SignatureBlock(),
        new KeyImagesBlock(),
        new FollowUpsBlock()
    };
}
