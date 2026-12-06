using System;
using System.Collections.Generic;
using System.Text;

namespace Olympus_2.Models.Cbt;

/// <summary>What a line of CBT text is: a heading, a paragraph, or a bulleted or numbered list item.</summary>
public enum CbtTextBlockKind
{
    Paragraph,
    Heading1,
    Heading2,
    Heading3,
    Bullet,
    Numbered
}

/// <summary>A run of text with one style. <see cref="Url"/> is set for a link (an http or https address only).</summary>
public sealed record CbtTextSpan(string Text, bool Bold = false, bool Italic = false, bool Code = false, string? Url = null);

/// <summary>One block of CBT text. <see cref="Number"/> is the item's number in a numbered list.</summary>
public sealed record CbtTextBlock(CbtTextBlockKind Kind, IReadOnlyList<CbtTextSpan> Spans, int Number = 0);

/// <summary>
/// The small Markdown that a CBT text block is stored in (glossary: CBT text): <c>#</c>, <c>##</c>, <c>###</c> headings, <c>-</c> or
/// <c>*</c> bullets, <c>1.</c> numbered items, paragraphs split by a blank line, and <c>**bold**</c>, <c>*italic*</c> or
/// <c>_italic_</c>, <c>`code`</c> and <c>[text](https://…)</c> inside a line. Anything else shows as plain text, so a stray
/// character never hides words. Pure: no UI, so the CBT page's text view and tests share it.
/// </summary>
public static class CbtMarkdown
{
    public static List<CbtTextBlock> Parse(string? text)
    {
        var blocks = new List<CbtTextBlock>();
        if (string.IsNullOrWhiteSpace(text)) return blocks;
        var paragraph = new StringBuilder();

        void Flush()
        {
            if (paragraph.Length == 0) return;
            blocks.Add(new CbtTextBlock(CbtTextBlockKind.Paragraph, Inline(paragraph.ToString())));
            paragraph.Clear();
        }

        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0)
            {
                Flush();
                continue;
            }
            if (Heading(trimmed) is { } heading)
            {
                Flush();
                blocks.Add(heading);
            }
            else if (trimmed.Length > 2 && (trimmed[0] is '-' or '*') && trimmed[1] == ' ')
            {
                Flush();
                blocks.Add(new CbtTextBlock(CbtTextBlockKind.Bullet, Inline(trimmed[2..].Trim())));
            }
            else if (NumberedItem(trimmed) is { } numbered)
            {
                Flush();
                blocks.Add(numbered);
            }
            else
            {
                if (paragraph.Length > 0) paragraph.Append(' ');
                paragraph.Append(trimmed);
            }
        }
        Flush();
        return blocks;
    }

    private static CbtTextBlock? Heading(string line)
    {
        var level = 0;
        while (level < line.Length && line[level] == '#') level++;
        if (level is < 1 or > 3 || level >= line.Length || line[level] != ' ') return null;
        var kind = level switch { 1 => CbtTextBlockKind.Heading1, 2 => CbtTextBlockKind.Heading2, _ => CbtTextBlockKind.Heading3 };
        return new CbtTextBlock(kind, Inline(line[(level + 1)..].Trim()));
    }

    private static CbtTextBlock? NumberedItem(string line)
    {
        var digits = 0;
        while (digits < line.Length && digits < 4 && char.IsAsciiDigit(line[digits])) digits++;
        if (digits == 0 || digits + 1 >= line.Length || line[digits] != '.' || line[digits + 1] != ' ') return null;
        return new CbtTextBlock(CbtTextBlockKind.Numbered, Inline(line[(digits + 2)..].Trim()), int.Parse(line[..digits]));
    }

    /// <summary>Splits a line into styled spans. An opening mark with no closing mark is plain text.</summary>
    public static List<CbtTextSpan> Inline(string line)
    {
        var spans = new List<CbtTextSpan>();
        var plain = new StringBuilder();
        var bold = false;
        var italic = false;

        void Emit()
        {
            if (plain.Length == 0) return;
            spans.Add(new CbtTextSpan(plain.ToString(), bold, italic));
            plain.Clear();
        }

        for (var i = 0; i < line.Length;)
        {
            if (line[i] == '\\' && i + 1 < line.Length && "*_`[]()\\#".Contains(line[i + 1]))
            {
                plain.Append(line[i + 1]);
                i += 2;
            }
            else if (line[i] == '`' && line.IndexOf('`', i + 1) is var close and > 0)
            {
                Emit();
                spans.Add(new CbtTextSpan(line[(i + 1)..close], Code: true));
                i = close + 1;
            }
            else if (line[i] == '[' && Link(line, i) is { } link)
            {
                Emit();
                spans.Add(new CbtTextSpan(link.Text, bold, italic, Url: link.Url));
                i = link.End;
            }
            else if (i + 1 < line.Length && line[i] == '*' && line[i + 1] == '*' && (bold || line.IndexOf("**", i + 2, StringComparison.Ordinal) > i + 2))
            {
                Emit();
                bold = !bold;
                i += 2;
            }
            else if (line[i] is '*' or '_' && (italic || HasClosing(line, i)))
            {
                Emit();
                italic = !italic;
                i++;
            }
            else
            {
                plain.Append(line[i]);
                i++;
            }
        }
        Emit();
        return spans;
    }

    /// <summary>True when a single <c>*</c> or <c>_</c> at <paramref name="i"/> opens italic: another one follows, after some text.</summary>
    private static bool HasClosing(string line, int i)
    {
        var mark = line[i];
        if (i + 1 >= line.Length || char.IsWhiteSpace(line[i + 1])) return false;
        if (mark == '_' && i > 0 && char.IsLetterOrDigit(line[i - 1])) return false; // snake_case stays as it is
        for (var j = i + 2; j < line.Length; j++)
            if (line[j] == mark && (mark != '*' || j + 1 >= line.Length || line[j + 1] != '*'))
                return true;
        return false;
    }

    /// <summary>A <c>[text](https://…)</c> link at <paramref name="start"/>; null when it is not one or the address is not http(s).</summary>
    private static (string Text, string Url, int End)? Link(string line, int start)
    {
        var closeText = line.IndexOf(']', start + 1);
        if (closeText < 0 || closeText + 1 >= line.Length || line[closeText + 1] != '(') return null;
        var closeUrl = line.IndexOf(')', closeText + 2);
        if (closeUrl < 0) return null;
        var url = line[(closeText + 2)..closeUrl].Trim();
        if (!CbtLibrary.IsWebAddress(url)) return null;
        var text = line[(start + 1)..closeText];
        return (text.Length == 0 ? url : text, url, closeUrl + 1);
    }

    /// <summary>The text without its marks, for a preview line or search.</summary>
    public static string PlainText(string? text)
    {
        var sb = new StringBuilder();
        foreach (var block in Parse(text))
        {
            if (sb.Length > 0) sb.Append(' ');
            foreach (var span in block.Spans) sb.Append(span.Text);
        }
        return sb.ToString();
    }
}
