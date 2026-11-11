using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The kind of an input page table column, as far as the report layout cares (spec E§7.1).</summary>
public enum PageColumnKind
{
    Reading,
    Calculated,
    Choice,
    YesNo,
    Text,
}

/// <summary>
/// One column to lay out. <paramref name="NaturalWidthPt"/> only matters for <see cref="PageColumnKind.Choice"/>:
/// the width its longest item needs, in points (0 = unknown, treated as the minimum).
/// </summary>
public readonly record struct PageColumnSpec(PageColumnKind Kind, double NaturalWidthPt = 0);

/// <summary>One column group: the indexes (into the input list) of its columns and their widths in points.</summary>
public sealed record PageColumnGroup(IReadOnlyList<int> ColumnIndexes, IReadOnlyList<double> WidthsPt);

/// <summary>
/// Splits the columns of a page table into groups that each fit the page width; every group repeats the row label
/// (spec E§7.1). Pure: no drawing. Rule: reading, calculated, choice and yes/no columns are at least
/// <see cref="MinColumnPt"/>; text columns share what is left, at least <see cref="TextMinFraction"/> of the table
/// width each; a choice column may take its natural width up to <see cref="ChoiceMaxFraction"/> of the table width,
/// and is narrowed to <see cref="MinColumnPt"/> first when space is short; if the minimums exceed the usable width
/// the columns are split into the fewest groups, as even as possible (9 columns give 5 + 4, larger group first).
/// </summary>
public static class PageTableLayout
{
    /// <summary>Minimum width of a non-text column, in points (includes 10 pt of padding). Board-approved 2026-11-10.</summary>
    public const double MinColumnPt = 60;

    /// <summary>Minimum width of a text column, as a fraction of the table width.</summary>
    public const double TextMinFraction = 0.12;

    /// <summary>Maximum width of a choice column, as a fraction of the table width.</summary>
    public const double ChoiceMaxFraction = 0.25;

    /// <summary>
    /// Plans the column groups. <paramref name="widthPt"/> is the table width, <paramref name="labelWidthPt"/> the
    /// row label column; the usable width for data columns is the difference. Returns no groups for no columns.
    /// </summary>
    public static IReadOnlyList<PageColumnGroup> Plan(double widthPt, double labelWidthPt, IReadOnlyList<PageColumnSpec> columns)
    {
        var n = columns.Count;
        if (n == 0) return Array.Empty<PageColumnGroup>();
        var usable = Math.Max(0, widthPt - labelWidthPt);
        var mins = columns.Select(c => MinWidth(c, widthPt)).ToArray();

        var groupCount = 1;
        while (groupCount < n && !SizesFit(n, groupCount, mins, usable)) groupCount++;

        var result = new List<PageColumnGroup>();
        var baseSize = n / groupCount;
        var extra = n % groupCount;
        var start = 0;
        for (var g = 0; g < groupCount; g++)
        {
            var size = baseSize + (g < extra ? 1 : 0);
            var indexes = Enumerable.Range(start, size).ToArray();
            result.Add(new PageColumnGroup(indexes, Widths(indexes.Select(i => columns[i]).ToArray(), widthPt, usable)));
            start += size;
        }
        return result;
    }

    private static double MinWidth(PageColumnSpec c, double widthPt) =>
        c.Kind == PageColumnKind.Text ? Math.Max(MinColumnPt, TextMinFraction * widthPt) : MinColumnPt;

    private static bool SizesFit(int n, int groupCount, double[] mins, double usable)
    {
        var baseSize = n / groupCount;
        var extra = n % groupCount;
        var start = 0;
        for (var g = 0; g < groupCount; g++)
        {
            var size = baseSize + (g < extra ? 1 : 0);
            var sum = 0.0;
            for (var i = start; i < start + size; i++) sum += mins[i];
            if (sum > usable + 1e-9) return false;
            start += size;
        }
        return true;
    }

    private static IReadOnlyList<double> Widths(PageColumnSpec[] cols, double widthPt, double usable)
    {
        var widths = new double[cols.Length];
        var textCount = cols.Count(c => c.Kind == PageColumnKind.Text);
        var textMin = Math.Max(MinColumnPt, TextMinFraction * widthPt);
        var choiceMax = Math.Max(MinColumnPt, ChoiceMaxFraction * widthPt);

        for (var i = 0; i < cols.Length; i++)
        {
            widths[i] = cols[i].Kind switch
            {
                PageColumnKind.Text => 0,
                PageColumnKind.Choice => Math.Clamp(cols[i].NaturalWidthPt, MinColumnPt, choiceMax),
                _ => MinColumnPt,
            };
        }

        // Narrow choice columns to the minimum when the text columns would fall below theirs (or, without text, the sum overflows).
        var fixedSum = widths.Sum();
        var needed = fixedSum + textCount * textMin;
        if (needed > usable + 1e-9)
        {
            for (var i = 0; i < cols.Length; i++)
                if (cols[i].Kind == PageColumnKind.Choice) widths[i] = MinColumnPt;
            fixedSum = widths.Sum();
        }

        var left = usable - fixedSum;
        if (textCount > 0)
        {
            var each = Math.Max(textMin, left / textCount);
            for (var i = 0; i < cols.Length; i++)
                if (cols[i].Kind == PageColumnKind.Text) widths[i] = each;
        }
        else if (left > 0)
        {
            // No text column to absorb the rest: spread it evenly so the table fills its width.
            var add = left / cols.Length;
            for (var i = 0; i < cols.Length; i++) widths[i] += add;
        }
        return widths;
    }
}
