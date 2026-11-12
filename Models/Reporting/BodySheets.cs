using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Reporting;

/// <summary>
/// One sheet of the report designer's canvas: the top-level body blocks between two Page Breaks.
/// </summary>
/// <param name="Number">The sheet number counted from 1 (the canvas labels it "Page N").</param>
/// <param name="StartIndex">The index in the body list of the sheet's first block (the body's block count for an empty last sheet).</param>
/// <param name="Blocks">The sheet's blocks in order; a sheet that a Page Break ends has that block last.</param>
/// <param name="EndsWithBreak">True when the last block is the Page Break that starts the next sheet.</param>
public sealed record BodySheet(int Number, int StartIndex, IReadOnlyList<ReportBlock> Blocks, bool EndsWithBreak);

/// <summary>Splits the body of a test report template into sheets at its Page Breaks. Pure; never throws.</summary>
public static class BodySheets
{
    /// <summary>
    /// A new sheet starts after each Page Break block; the break stays the last block of the sheet it ends, so it can be selected,
    /// moved and deleted there. A Page Break at the very end gives an empty last sheet; an empty body is one empty sheet.
    /// </summary>
    public static IReadOnlyList<BodySheet> Split(IReadOnlyList<ReportBlock>? body)
    {
        var sheets = new List<BodySheet>();
        var current = new List<ReportBlock>();
        var start = 0;
        var index = 0;
        foreach (var block in body ?? Array.Empty<ReportBlock>())
        {
            index++;
            if (block is null) continue;
            current.Add(block);
            if (string.Equals(block.Type, "pageBreak", StringComparison.Ordinal))
            {
                sheets.Add(new BodySheet(sheets.Count + 1, start, current, true));
                current = new List<ReportBlock>();
                start = index;
            }
        }

        sheets.Add(new BodySheet(sheets.Count + 1, start, current, false));
        return sheets;
    }
}
