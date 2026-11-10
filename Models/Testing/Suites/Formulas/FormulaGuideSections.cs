using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>One section of the formula-language guide: its heading and the lines under it, without list or table markers.</summary>
public sealed record GuideSection(string Title, IReadOnlyList<string> Lines);

/// <summary>
/// Splits the formula-language guide's Markdown into sections for the Edit Formula reference panel. Pure: no UI types,
/// and no line makes <see cref="Parse"/> throw. A "#" or "##" heading starts a section; "-" items and table rows become
/// lines without their markers; the text of fenced code blocks is kept as lines.
/// </summary>
public static class FormulaGuideSections
{
    private const string Fence = "```";
    private const string CellSeparator = " — ";

    // A table's header rule, such as "|---|:---:|".
    private static readonly Regex TableRule = new(@"^[\s|:\-]+$", RegexOptions.CultureInvariant);

    // A horizontal rule, such as "---" or "* * *".
    private static readonly Regex HorizontalRule = new(@"^([-*_]\s*){3,}$", RegexOptions.CultureInvariant);

    // A pipe that does not start an escaped "\|" inside a table cell.
    private static readonly Regex CellSplit = new(@"(?<!\\)\|", RegexOptions.CultureInvariant);

    /// <summary>The sections of <paramref name="markdown"/>, in document order. Null or blank text gives none.</summary>
    public static IReadOnlyList<GuideSection> Parse(string? markdown)
    {
        var sections = new List<GuideSection>();
        if (string.IsNullOrWhiteSpace(markdown)) return sections;

        var title = string.Empty;
        var lines = new List<string>();
        var inFence = false;

        foreach (var raw in SplitLines(markdown))
        {
            var line = raw.TrimEnd();
            var trimmed = line.TrimStart();

            if (trimmed.StartsWith(Fence, StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }
            if (inFence)
            {
                if (trimmed.Length > 0) lines.Add(line);
                continue;
            }
            if (IsHeading(line, out var heading))
            {
                Add(sections, title, lines);
                title = Plain(heading);
                lines = new List<string>();
                continue;
            }
            var text = LineText(trimmed);
            if (text is not null) lines.Add(text);
        }

        Add(sections, title, lines);
        return sections;
    }

    private static IEnumerable<string> SplitLines(string markdown) =>
        markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    private static void Add(List<GuideSection> sections, string title, List<string> lines)
    {
        if (title.Length > 0 || lines.Count > 0) sections.Add(new GuideSection(title, lines));
    }

    private static bool IsHeading(string line, out string text)
    {
        if (line.StartsWith("## ", StringComparison.Ordinal))
        {
            text = line[3..];
            return true;
        }
        if (line.StartsWith("# ", StringComparison.Ordinal))
        {
            text = line[2..];
            return true;
        }
        text = string.Empty;
        return false;
    }

    /// <summary>The text of one non-heading, non-code line without its list or table markers, or null when nothing is left.</summary>
    private static string? LineText(string trimmed)
    {
        if (trimmed.Length == 0 || TableRule.IsMatch(trimmed) || HorizontalRule.IsMatch(trimmed)) return null;

        if (trimmed[0] == '|')
        {
            var cells = CellSplit.Split(trimmed).Select(Plain).Where(c => c.Length > 0).ToList();
            return cells.Count == 0 ? null : string.Join(CellSeparator, cells);
        }

        // "###" and deeper headings keep their text as an ordinary line.
        if (trimmed[0] == '#') return NonEmpty(Plain(trimmed.TrimStart('#')));

        if (trimmed.StartsWith("- ", StringComparison.Ordinal) ||
            trimmed.StartsWith("* ", StringComparison.Ordinal) ||
            trimmed.StartsWith("+ ", StringComparison.Ordinal))
        {
            trimmed = trimmed[2..];
        }
        return NonEmpty(Plain(trimmed));
    }

    private static string? NonEmpty(string text) => text.Length > 0 ? text : null;

    /// <summary>Removes code-span backticks and escaped pipes, and trims the ends.</summary>
    private static string Plain(string text) => text.Replace("\\|", "|").Replace("`", string.Empty).Trim();
}
