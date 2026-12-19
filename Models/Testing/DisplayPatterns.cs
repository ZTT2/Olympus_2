using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing;

/// <summary>The monitor test patterns Olympus can draw itself (B3.04).</summary>
public enum DisplayPattern { Tg18Qc, Tg18Un80, Tg18Un10, Tg18Ct, Tg18Ln, Tg270Sqc }

/// <summary>What the person saw: Pass, Fail, or Not sure (nothing is written for Not sure).</summary>
public enum PatternAnswer { Pass, Fail, NotSure }

/// <summary>One filled rectangle of a pattern in whole screen pixels, with its grey level (0 black to 255 white).</summary>
public readonly record struct PatternRect(int X, int Y, int Width, int Height, byte Gray);

/// <summary>A word drawn on a pattern (the alphanumerics check).</summary>
public readonly record struct PatternText(string Text, int X, int Y, double Size, byte Gray);

/// <summary>A drawn pattern: its filled rectangles from back to front and its words.</summary>
public sealed record PatternDrawing(IReadOnlyList<PatternRect> Rects, IReadOnlyList<PatternText> Texts);

/// <summary>What one pattern is: its name, the question to ask, and the monitors-suite table its answer fills (null: a visual aid only).</summary>
public sealed record DisplayPatternInfo(DisplayPattern Pattern, string Name, string Question, string? Table)
{
    public string Hint => Table switch
    {
        "pattern" => "Pass fills only the empty rows this pattern's question covers, for the monitor you choose. Fail fills nothing: mark the rows that failed yourself.",
        "un80" => "Pass fills the empty uniformity rows for the monitor you choose. Fail fills nothing: mark the failing row yourself.",
        _ => "A visual aid: nothing is filled in the test."
    };

    public override string ToString() => Name;
}

/// <summary>
/// Monitor QC display patterns (B3.04): TG18-QC, TG18-UN80 and UN10, TG18-CT, TG18-LN and a TG270 style QC pattern, drawn in code at the screen's own pixel size so a
/// physicist needs no image files. These are drawn after the published layouts, not copies of the AAPM images: they check the same things by eye (every luminance step
/// distinct, the 5% and 95% squares, line pairs at the centre and the corners, a smooth ramp, no blotches) but are not a substitute for the reference files when a
/// regulator names them. <see cref="Layout"/> is pure; the window and the control only paint it.
/// </summary>
public static class DisplayPatterns
{
    public static readonly IReadOnlyList<DisplayPatternInfo> All =
    [
        new(DisplayPattern.Tg18Qc, "TG18-QC", "Can you see all 16 luminance steps apart, the 5% and 95% squares, the words, the ramp, and the line pairs at the centre and in all four corners?", "pattern"),
        new(DisplayPattern.Tg270Sqc, "TG270-sQC", "Can you see the low-contrast squares in every patch, the 5% and 95% squares, and is the ramp smooth with no bands?", "pattern"),
        new(DisplayPattern.Tg18Un80, "TG18-UN80", "Is the grey even all over, with no blotches, bands, dead or stuck pixels?", "un80"),
        new(DisplayPattern.Tg18Un10, "TG18-UN10", "Is the dark grey even all over, with no blotches, bands or bright pixels?", null),
        new(DisplayPattern.Tg18Ct, "TG18-CT", "How many of the 16 low-contrast half-moons can you see?", null),
        new(DisplayPattern.Tg18Ln, "TG18-LN", "Are all 18 luminance bands distinct from their neighbours?", null)
    ];

    public static DisplayPatternInfo Info(DisplayPattern pattern) => All.First(p => p.Pattern == pattern);

    public const int Steps = 16;

    /// <summary>The grey of step <paramref name="i"/> of <see cref="Steps"/>: 0, 17, 34 ... 255.</summary>
    public static byte Step(int i) => (byte)Math.Clamp(i * 255 / (Steps - 1), 0, 255);

    /// <summary>The pattern drawn for a screen of this size in pixels.</summary>
    public static PatternDrawing Layout(DisplayPattern pattern, int width, int height)
    {
        width = Math.Max(width, 64);
        height = Math.Max(height, 64);
        var rects = new List<PatternRect>();
        var texts = new List<PatternText>();
        switch (pattern)
        {
            case DisplayPattern.Tg18Un80: rects.Add(new(0, 0, width, height, 204)); break;
            case DisplayPattern.Tg18Un10: rects.Add(new(0, 0, width, height, 26)); break;
            case DisplayPattern.Tg18Ln: LuminanceBands(rects, width, height); break;
            case DisplayPattern.Tg18Ct: HalfMoons(rects, width, height); break;
            case DisplayPattern.Tg270Sqc: Qc(rects, texts, width, height, lowContrastPatches: true); break;
            default: Qc(rects, texts, width, height, lowContrastPatches: false); break;
        }

        return new PatternDrawing(rects, texts);
    }

    private static void Ramp(List<PatternRect> rects, int x, int y, int width, int height)
    {
        var columns = Math.Min(256, Math.Max(width, 1));
        for (var i = 0; i < columns; i++)
        {
            var left = x + i * width / columns;
            var right = x + (i + 1) * width / columns;
            rects.Add(new PatternRect(left, y, Math.Max(1, right - left), height, (byte)(i * 255 / Math.Max(columns - 1, 1))));
        }
    }

    /// <summary>Alternating one-pixel lines, vertical or horizontal, light on dark: the line-pair patch (one pixel on, one off).</summary>
    private static void LinePairs(List<PatternRect> rects, int x, int y, int size, bool horizontal, byte light = 255, byte dark = 0)
    {
        rects.Add(new PatternRect(x, y, size, size, dark));
        for (var i = 0; i < size; i += 2)
            rects.Add(horizontal ? new PatternRect(x, y + i, size, 1, light) : new PatternRect(x + i, y, 1, size, light));
    }

    private static void Qc(List<PatternRect> rects, List<PatternText> texts, int w, int h, bool lowContrastPatches)
    {
        rects.Add(new(0, 0, w, h, 128));
        var margin = Math.Max(4, Math.Min(w, h) / 40);
        rects.Add(new(0, 0, w, 2, 255));
        rects.Add(new(0, h - 2, w, 2, 255));
        rects.Add(new(0, 0, 2, h, 255));
        rects.Add(new(w - 2, 0, 2, h, 255));
        var ramp = Math.Max(12, h / 20);
        Ramp(rects, margin * 2, margin * 2, w - margin * 4, ramp);

        // The 16 luminance patches in two rows of eight; the first holds a 5% square, the last a 95% square.
        var patch = Math.Min((w - margin * 6) / 8, h / 6);
        var gap = Math.Max(2, patch / 8);
        var left = (w - (8 * patch + 7 * gap)) / 2;
        var top = margin * 3 + ramp + gap;
        for (var i = 0; i < Steps; i++)
        {
            var x = left + i % 8 * (patch + gap);
            var y = top + i / 8 * (patch + gap);
            rects.Add(new(x, y, patch, patch, Step(i)));
            var inner = patch / 3;
            if (lowContrastPatches)
                rects.Add(new(x + patch / 3, y + patch / 3, inner, inner, (byte)Math.Clamp(Step(i) + (Step(i) < 128 ? 6 : -6), 0, 255)));
            else if (i == 0)
                rects.Add(new(x + patch / 3, y + patch / 3, inner, inner, 13));   // 5%
            else if (i == Steps - 1)
                rects.Add(new(x + patch / 3, y + patch / 3, inner, inner, 242));  // 95%
        }

        if (lowContrastPatches)
        {
            var s = Math.Max(10, patch / 4);
            rects.Add(new(left, top + 2 * (patch + gap), s, s, 13));
            rects.Add(new(left + 8 * patch + 7 * gap - s, top + 2 * (patch + gap), s, s, 242));
        }

        // Line pairs at the centre and the four corners, in both directions.
        var lp = Math.Max(16, Math.Min(w, h) / 12) & ~1;
        var centre = h - margin * 3 - lp * 2;
        LinePairs(rects, w / 2 - lp - 2, Math.Min(centre, h - lp - margin), lp, horizontal: false);
        LinePairs(rects, w / 2 + 2, Math.Min(centre, h - lp - margin), lp, horizontal: true);
        LinePairs(rects, margin, margin * 2 + ramp + 2, lp, horizontal: false);
        LinePairs(rects, w - margin - lp, margin * 2 + ramp + 2, lp, horizontal: true);
        LinePairs(rects, margin, h - margin - lp, lp, horizontal: true);
        LinePairs(rects, w - margin - lp, h - margin - lp, lp, horizontal: false);

        var wordY = top + 2 * (patch + gap) + (lowContrastPatches ? patch / 3 : 0);
        texts.Add(new PatternText("QUALITY CONTROL", w / 2 - Math.Max(60, w / 10), wordY + gap, Math.Max(12, patch / 3.0), 255));
        texts.Add(new PatternText("quality control 0123456789", w / 2 - Math.Max(80, w / 8), wordY + gap + patch / 2, Math.Max(10, patch / 4.0), 0));
    }

    private static void LuminanceBands(List<PatternRect> rects, int w, int h)
    {
        rects.Add(new(0, 0, w, h, 128));
        const int bands = 18;
        for (var i = 0; i < bands; i++)
        {
            var left = i * w / bands;
            var right = (i + 1) * w / bands;
            rects.Add(new(left, 0, right - left, h, (byte)(i * 255 / (bands - 1))));
        }
    }

    private static void HalfMoons(List<PatternRect> rects, int w, int h)
    {
        rects.Add(new(0, 0, w, h, 0));
        var cell = Math.Min(w, h) / 5;
        var left = (w - (4 * cell + 3 * cell / 4)) / 2;
        var top = (h - (4 * cell + 3 * cell / 4)) / 2;
        for (var i = 0; i < Steps; i++)
        {
            var x = left + i % 4 * (cell + cell / 4);
            var y = top + i / 4 * (cell + cell / 4);
            var level = Step(i);
            rects.Add(new(x, y, cell, cell, level));
            // The half-moon: the right half, a few grey levels off the patch (more at the dark end where the eye is less sure).
            rects.Add(new(x + cell / 2, y, cell - cell / 2, cell, (byte)Math.Clamp(level + 3 + (Steps - i) / 4, 0, 255)));
        }
    }

    // ---- the answer into the monitors suite

    private static readonly string[] PassWords = ["Pass", "Yes"];

    // What each pattern's question covers, as words of a row's label (matched without case). A row naming one of the Except words is never filled: the drawn pattern
    // does not show it (the "3 Quality Control patches" of the TG18 image, centring) or the question does not ask it (artifacts, for the colour patterns).
    private static readonly string[] QcRows = ["0%", "95%", "gray step", "grey step", "grayscale", "ramp", "alphanumeric", "line-pair", "line pair"];
    private static readonly string[] SqcRows = ["0%", "95%", "grayscale", "ramp"];
    private static readonly string[] UniformityRows = ["artifact", "non-uniform"];
    private static readonly string[] Except = ["quality control", "centered", "centred"];

    /// <summary>The labels of the pattern table's rows that the pattern's question covers.</summary>
    private static bool Covers(DisplayPattern pattern, string label)
    {
        if (Except.Any(w => label.Contains(w, StringComparison.OrdinalIgnoreCase))) return false;
        var words = pattern switch { DisplayPattern.Tg18Qc => QcRows, DisplayPattern.Tg270Sqc => SqcRows, DisplayPattern.Tg18Un80 => UniformityRows, _ => [] };
        return words.Any(w => label.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The cells a Pass fills, as page keys with their values, for monitor 1 or 2 (columns m1 and m2): only the rows of the pattern table that this pattern's question covers (by their
    /// labels), and for UN80 also its uniformity table's one row. The word comes from the column's own choices (Pass or Yes). Fail, Not sure, a pattern with no table and a suite
    /// without the table give nothing: a fail says which row failed, and only the person knows.
    /// </summary>
    public static Dictionary<string, string?> Fill(IEnumerable<SuitePage> pages, DisplayPattern pattern, PatternAnswer answer, int monitor)
    {
        var keys = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (answer != PatternAnswer.Pass || Info(pattern).Table is null) return keys;
        var columnId = monitor == 2 ? "m2" : "m1";
        foreach (var page in pages)
        foreach (var table in page.Tables.Where(t => t.Id is "pattern" or "un80"))
        {
            var column = table.Columns.FirstOrDefault(c => c.Id == columnId && c.Kind == PageColumn.Choice);
            var word = PassWords.Select(w => column?.Items?.FirstOrDefault(i => string.Equals(i, w, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(i => i is not null);
            if (column is null || word is null) continue;
            var labels = table.Rows.Labels ?? [];
            for (var row = 1; row <= PageRowRule.MaxRows(table); row++)
            {
                var covered = table.Id == "un80" ? pattern == DisplayPattern.Tg18Un80 : row <= labels.Count && Covers(pattern, labels[row - 1]);
                if (covered) keys[PageKeys.TableCell(page.Id, table.Id, columnId, row)] = word;
            }
        }

        return keys;
    }

    /// <summary>True when a session's pages hold a table this feature can fill.</summary>
    public static bool CanFill(IEnumerable<SuitePage> pages) =>
        pages.Any(p => p.Tables.Any(t => t.Id is "pattern" or "un80" && t.Columns.Any(c => c.Id is "m1" && c.Kind == PageColumn.Choice)));
}
