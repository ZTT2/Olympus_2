using System;
using System.Collections.Generic;
using Olympus_2.Models.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The renderers of the simple blocks of a test report: text, heading, spacer, rule, page break and image.</summary>
public static class SimpleBlocks
{
    /// <summary>Every simple block renderer, for the block registry.</summary>
    public static IReadOnlyList<IBlockRenderer> All { get; } = new IBlockRenderer[]
    {
        new TextBlock(),
        new HeadingBlock(),
        new SpacerBlock(),
        new RuleBlock(),
        new PageBreakBlock(),
        new ImageBlock()
    };

    /// <summary>Puts the content on the left, centre or right, as the align value says (left by default).</summary>
    internal static IContainer Aligned(IContainer container, string? align) => align switch
    {
        "center" => container.AlignCenter(),
        "right" => container.AlignRight(),
        _ => container.AlignLeft()
    };

    /// <summary>
    /// Writes expanded token text into a text descriptor: each plain run through <paramref name="span"/>,
    /// each page token as the live page number or page count. With a <paramref name="section"/> (a report with a cover page)
    /// the number and count are those within the section, so the page after the cover is page 1.
    /// </summary>
    internal static void Write(TextDescriptor text, string expanded, Action<TextDescriptor, string> span, string? section = null, int offset = 0)
    {
        foreach (var segment in ReportTokens.Segments(expanded))
        {
            switch (segment.Kind)
            {
                case TextSegmentKind.PageNumber when section is not null:
                    text.PageNumberWithinSection(section);
                    break;
                case TextSegmentKind.PageCount when section is not null:
                    text.TotalPagesWithinSection(section);
                    break;
                case TextSegmentKind.PageNumber when offset > 0:
                    text.CurrentPageNumber().Format(n => n is { } v ? (v - offset).ToString(System.Globalization.CultureInfo.CurrentCulture) : "");
                    break;
                case TextSegmentKind.PageCount when offset > 0:
                    text.TotalPages().Format(n => n is { } v ? (v - offset).ToString(System.Globalization.CultureInfo.CurrentCulture) : "");
                    break;
                case TextSegmentKind.PageNumber:
                    text.CurrentPageNumber();
                    break;
                case TextSegmentKind.PageCount:
                    text.TotalPages();
                    break;
                default:
                    span(text, segment.Text);
                    break;
            }
        }
    }
}

/// <summary>A paragraph of token text in one of the five text styles, aligned left, centre or right.</summary>
internal sealed class TextBlock : IBlockRenderer
{
    /// <summary>The block type "text".</summary>
    public string Type => "text";

    /// <summary>Draws the expanded text in the block's style.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var expanded = ReportTokens.Expand(block.Str("text") ?? string.Empty, context);
        var style = block.Str("style") ?? "body";
        SimpleBlocks.Aligned(container, block.Str("align")).Text(t =>
        {
            t.DefaultTextStyle(s => StyleOf(s, block, style, context.Layout.Styles.Accent));
            SimpleBlocks.Write(t, expanded, (target, value) => target.Span(value), context.PageSection, context.PageOffset);
        });
    }

    private static TextStyle StyleOf(TextStyle text, ReportBlock block, string style, string accent)
    {
        var styled = style switch
        {
            "title" => text.FontSize(20f).SemiBold().FontColor(ReportStyle.Ink),
            "subtitle" => text.FontSize(10.5f).FontColor(ReportStyle.Muted),
            "caption" => text.FontSize(8f).FontColor(ReportStyle.Muted),
            "small" => text.FontSize(7.5f).FontColor(ReportStyle.Muted),
            _ => text.FontColor(ReportStyle.Ink)
        };

        // The color, then the optional size, weight and letter spacing refine the chosen style.
        styled = block.Str("color") switch
        {
            "accent" => styled.FontColor(accent),
            "muted" => styled.FontColor(ReportStyle.Muted),
            "ink" => styled.FontColor(ReportStyle.Ink),
            _ => styled
        };
        if (block.Num("size") is { } size) styled = styled.FontSize((float)size);
        if (block.Flag("semibold")) styled = styled.SemiBold();
        if (block.Flag("italic")) styled = styled.Italic();
        if (block.Num("letterSpacing") is { } spacing) styled = styled.LetterSpacing((float)spacing);
        return styled;
    }
}

/// <summary>A section heading: level 1 and 2 with a rule in the accent colour under the text, level 3 without.</summary>
internal sealed class HeadingBlock : IBlockRenderer
{
    /// <summary>The block type "heading".</summary>
    public string Type => "heading";

    /// <summary>Draws the heading text and, for levels 1 and 2, the accent rule under it.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var expanded = ReportTokens.Expand(block.Str("text") ?? string.Empty, context);
        var level = (int)(block.Num("level") ?? 2);
        var size = level switch
        {
            1 => 14f,
            2 => 12f,
            _ => 11f
        };

        // An accent heading is in the template's accent colour and bold; an ink one semi-bold, as before.
        var accent = block.Str("color") == "accent";
        var color = accent ? context.Layout.Styles.Accent : ReportStyle.Ink;
        TextStyle Weight(TextStyle s) => accent ? s.Bold() : s.SemiBold();
        container.Column(col =>
        {
            col.Item().Text(t =>
            {
                t.DefaultTextStyle(s => Weight(s.FontSize(size)).FontColor(color));
                SimpleBlocks.Write(t, expanded, (target, value) =>
                {
                    var span = target.Span(value).FontSize(size).FontColor(color);
                    if (accent) span.Bold();
                    else span.SemiBold();
                }, context.PageSection, context.PageOffset);
            });

            if (level is 1 or 2 && block.Flag("rule", true))
            {
                col.Item().PaddingTop(3).LineHorizontal(0.75f).LineColor(context.Layout.Styles.Accent);
            }
        });
    }
}

/// <summary>Empty vertical space of the block's height in points.</summary>
internal sealed class SpacerBlock : IBlockRenderer
{
    /// <summary>The block type "spacer".</summary>
    public string Type => "spacer";

    /// <summary>Reserves the height.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
        container.Height((float)(block.Num("height") ?? 12));
}

/// <summary>A horizontal line: muted grey by default, or in the accent colour.</summary>
internal sealed class RuleBlock : IBlockRenderer
{
    /// <summary>The block type "rule".</summary>
    public string Type => "rule";

    /// <summary>Draws the line at the block's thickness and colour.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var color = block.Str("color") switch
        {
            "accent" => context.Layout.Styles.Accent,
            "ink" => ReportStyle.Ink,
            _ => ReportStyle.Rule
        };
        var thickness = (float)(block.Num("thickness") ?? 0.75);
        var share = (float)Math.Clamp(block.Num("width") ?? 1, 0, 1);
        if (share >= 1)
        {
            container.LineHorizontal(thickness).LineColor(color);
            return;
        }

        // A shorter line takes its share of the column, placed left, centre or right.
        var align = block.Str("align");
        container.Row(row =>
        {
            var rest = 1 - share;
            if (align == "right") row.RelativeItem(rest);
            else if (align == "center") row.RelativeItem(rest / 2);
            if (share > 0) row.RelativeItem(share).AlignMiddle().LineHorizontal(thickness).LineColor(color);
            if (align == "center") row.RelativeItem(rest / 2);
            else if (align != "right") row.RelativeItem(rest);
        });
    }
}

/// <summary>Starts a new page at this point of the body.</summary>
internal sealed class PageBreakBlock : IBlockRenderer
{
    /// <summary>The block type "pageBreak".</summary>
    public string Type => "pageBreak";

    /// <summary>Forces the next block onto a new page.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context) =>
        container.PageBreak();
}

/// <summary>A template picture, fitted to the width or set to a fixed width, with an optional caption below.</summary>
internal sealed class ImageBlock : IBlockRenderer
{
    /// <summary>The block type "image".</summary>
    public string Type => "image";

    /// <summary>
    /// Draws the picture from the context's bitmaps under "image:" and the stored path. A missing or empty
    /// picture draws a placeholder in the failure colour instead; the report is still made.
    /// </summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var path = block.Str("image") ?? string.Empty;
        var caption = ReportTokens.Expand(block.Str("caption") ?? string.Empty, context);
        var align = block.Str("align");

        if (!context.Bitmaps.TryGetValue("image:" + path, out var bytes) || bytes is null || bytes.Length == 0)
        {
            var label = string.IsNullOrWhiteSpace(caption) ? path : caption;
            container.Text(t =>
            {
                t.Span($"Picture missing: {label}").FontSize(8f).FontColor(ReportStyle.FailColor);
            });
            return;
        }

        var width = block.Num("width");
        container.Column(col =>
        {
            col.Item().Element(picture =>
            {
                if (width is double w && w > 0)
                    ReportStyle.PictureBox(SimpleBlocks.Aligned(picture, align), bytes, context, 100, ReportStyle.PageCapHeight(context), w);
                else
                    ReportStyle.PictureBox(picture, bytes, context, 100, ReportStyle.PageCapHeight(context));
            });

            if (!string.IsNullOrWhiteSpace(caption))
            {
                SimpleBlocks.Aligned(col.Item().PaddingTop(3), align).Text(t =>
                {
                    t.Span(caption).FontSize(8f).FontColor(ReportStyle.Muted);
                });
            }
        });
    }
}
