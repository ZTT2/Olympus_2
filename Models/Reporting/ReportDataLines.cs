using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Reporting;

/// <summary>One column of a page data table block: the table column id (or <c>#row</c>), its header, and a suffix for its values.</summary>
public sealed record PageDataColumnLine(string Id, string? Header, string? Suffix)
{
    /// <summary>The special column id that prints the row label.</summary>
    public const string RowId = "#row";

    /// <summary>True for the row label column.</summary>
    public bool IsRowLabel => string.Equals(Id, RowId, StringComparison.Ordinal);

    /// <summary>True for a fixed-text column (<c>=text | Header</c>): every row prints the text after the <c>=</c>.</summary>
    public bool IsLiteral => Id.StartsWith('=');

    /// <summary>The text a fixed-text column prints on every row.</summary>
    public string Literal => IsLiteral ? Id[1..].Trim() : string.Empty;
}

/// <summary>A <c>hideColumnWhen</c> line of a page data table block: the column to leave out and the condition that leaves it out.</summary>
public sealed record PageDataColumnCondition(string ColumnId, string Condition);

/// <summary>A super-header of a page data table block: its text and how many columns it spans.</summary>
public sealed record PageDataGroupLine(string Header, int Span);

/// <summary>One series (or reference line) of a data chart block: label, x and y formulas and the drawing style.</summary>
public sealed record ChartSeriesLine(string Label, string? X, string Y, string Style);

/// <summary>
/// The line formats of the page table and data chart blocks, one item per text line with parts split by <c>|</c>. Pure; shared by
/// the template validator and the renderers so the two never disagree.
/// </summary>
public static class ReportDataLines
{
    /// <summary>The series styles: markers, a joined line, a dashed line, markers with a least-squares line.</summary>
    public static readonly IReadOnlyList<string> SeriesStyles = new[] { "points", "line", "dashed", "points+fit" };

    /// <summary>The reference line styles.</summary>
    public static readonly IReadOnlyList<string> LineStyles = new[] { "line", "dashed" };

    /// <summary>
    /// The formulas of a series value written as a list: <c>a ; b ; c</c> is three one-number formulas, one point each (a series
    /// may draw chosen rows of a table, which a whole column cannot do). A value with no <c>;</c> is the one formula.
    /// </summary>
    /// A <c>;</c> inside a quoted text (<c>"a;b"</c>) is part of the text, not a separator.
    public static IReadOnlyList<string> ListParts(string? formula) =>
        SplitOutsideQuotes(formula ?? string.Empty).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    /// <summary>True when the value is written as a <c>;</c> list (<see cref="ListParts"/>): a <c>;</c> outside quoted text.</summary>
    public static bool IsList(string? formula) => formula is not null && SplitOutsideQuotes(formula).Count > 1;

    /// <summary>The text split at each <c>;</c> that is not inside a <c>"…"</c> string.</summary>
    private static List<string> SplitOutsideQuotes(string text)
    {
        var parts = new List<string>();
        var quoted = false;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '"') quoted = !quoted;
            else if (text[i] == ';' && !quoted)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    /// <summary>The parts of a line, trimmed.</summary>
    public static IReadOnlyList<string> Parts(string? line) =>
        (line ?? string.Empty).Split('|').Select(p => p.Trim()).ToList();

    /// <summary>A columns line (<c>colId</c>, <c>colId | Header</c> or <c>colId | Header | suffix</c>); null for a blank line.</summary>
    public static PageDataColumnLine? Column(string? line)
    {
        var parts = Parts(line);
        if (parts[0].Length == 0) return null;
        return new PageDataColumnLine(parts[0], Part(parts, 1), Part(parts, 2));
    }

    /// <summary>A <c>hideColumnWhen</c> line (<c>columnId | condition</c>); null when either part is blank. The condition may itself hold <c>|</c>.</summary>
    public static PageDataColumnCondition? ColumnCondition(string? line)
    {
        var text = line ?? string.Empty;
        var bar = text.IndexOf('|');
        if (bar < 0) return null;
        var id = text[..bar].Trim();
        var condition = text[(bar + 1)..].Trim();
        return id.Length == 0 || condition.Length == 0 ? null : new PageDataColumnCondition(id, condition);
    }

    /// <summary>A group line (<c>Header | n</c>); null when it is blank or the span is not a whole number of at least 1.</summary>
    public static PageDataGroupLine? Group(string? line)
    {
        var parts = Parts(line);
        if (parts.Count != 2 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var span) || span < 1) return null;
        return new PageDataGroupLine(parts[0], span);
    }

    /// <summary>
    /// A series line of a chart of <paramref name="kind"/>: <c>label | x | y | style</c> (style optional; x may be empty for a bar
    /// chart), or <c>label | value [| style]</c> for a number line. x and y may each be a <c>;</c> list of one-number formulas
    /// (<see cref="ListParts"/>). Null when the parts do not fit the format.
    /// </summary>
    public static ChartSeriesLine? Series(string? line, string? kind)
    {
        var parts = Parts(line);
        if (kind == "numberLine")
        {
            if (parts.Count is < 2 or > 3 || parts[1].Length == 0) return null;
            return new ChartSeriesLine(parts[0], null, parts[1], Part(parts, 2) ?? "points");
        }

        if (parts.Count is < 3 or > 4 || parts[2].Length == 0 || (parts[1].Length == 0 && kind != "bar")) return null;
        var fallback = kind == "line" ? "line" : "points";
        return new ChartSeriesLine(parts[0], Part(parts, 1), parts[2], Part(parts, 3) ?? fallback);
    }

    /// <summary>A reference line: <c>label | y formula [| style]</c> (dashed by default). Null when the parts do not fit.</summary>
    public static ChartSeriesLine? Reference(string? line)
    {
        var parts = Parts(line);
        if (parts.Count is < 2 or > 3 || parts[1].Length == 0) return null;
        return new ChartSeriesLine(parts[0], null, parts[1], Part(parts, 2) ?? "dashed");
    }

    /// <summary>What is wrong with a series line (format, style or a formula that does not parse); null when it is fine or blank.</summary>
    public static string? SeriesProblem(string? line, string? kind)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        var format = kind == "numberLine" ? "label | value" : "label | x formula | y formula | style";
        if (Series(line, kind) is not { } series) return $"Series '{line.Trim()}' must be written {format}";
        if (kind != "numberLine" && kind != "bar" && kind != "gauge" && !SeriesStyles.Contains(series.Style, StringComparer.Ordinal))
            return $"'{series.Style}' is not a series style; use {string.Join(", ", SeriesStyles)}";
        return FormulaProblem(series.X) ?? FormulaProblem(series.Y);
    }

    /// <summary>What is wrong with a reference line; null when it is fine or blank.</summary>
    public static string? ReferenceProblem(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        if (Reference(line) is not { } reference) return $"Line '{line.Trim()}' must be written label | y formula | style";
        if (!LineStyles.Contains(reference.Style, StringComparer.Ordinal))
            return $"'{reference.Style}' is not a line style; use {string.Join(", ", LineStyles)}";
        return FormulaProblem(reference.Y);
    }

    private static string? FormulaProblem(string? formula)
    {
        if (string.IsNullOrWhiteSpace(formula)) return null;
        foreach (var part in ListParts(formula))
        {
            var parsed = FormulaParser.Parse(part);
            if (parsed.Root is null && parsed.Errors.Count > 0) return $"Formula '{part}': {parsed.Errors[0].Message}";
        }

        return null;
    }

    private static string? Part(IReadOnlyList<string> parts, int index) =>
        index < parts.Count && parts[index].Length > 0 ? parts[index] : null;
}
