using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>The tone of a heat-map cell (shared block #7); the control maps each to a theme colour.</summary>
public enum HeatTone
{
    /// <summary>No value: an empty cell.</summary>
    None,
    Ok,
    Info,
    Warn,
    Bad
}

/// <summary>One cell: its value (null: nothing to show), the short text drawn in it and its tooltip.</summary>
public sealed record HeatMapCell(double? Value, string Text = "", string? Tip = null);

/// <summary>One band of a scale: values up to <see cref="UpTo"/> (inclusive) take <see cref="Tone"/>; <see cref="Label"/> is its legend text.</summary>
public sealed record HeatMapBand(double UpTo, HeatTone Tone, string Label);

/// <summary>
/// The value scale of a heat map: bands in rising order (the last one takes every larger value). With <see cref="Absolute"/> the
/// value's size counts, not its sign (a z-score: -2.5 and 2.5 are both far).
/// </summary>
public sealed record HeatMapScale(IReadOnlyList<HeatMapBand> Bands, bool Absolute = false)
{
    public HeatTone ToneOf(double? value)
    {
        if (value is not { } v || double.IsNaN(v) || Bands.Count == 0) return HeatTone.None;
        if (Absolute) v = Math.Abs(v);
        return (Bands.FirstOrDefault(b => v <= b.UpTo) ?? Bands[^1]).Tone;
    }

    /// <summary>How far a value is into the scale, 0 to 1 (the control draws a stronger fill for a larger share).</summary>
    public double Strength(double? value)
    {
        if (value is not { } v || Bands.Count == 0) return 0;
        if (Absolute) v = Math.Abs(v);
        var index = Bands.ToList().FindIndex(b => v <= b.UpTo);
        return index < 0 ? 1 : (index + 1.0) / Bands.Count;
    }

    /// <summary>A z-score scale: within 1 SD ok, 1 to 2 SD warn, beyond 2 SD bad (by size).</summary>
    public static HeatMapScale ZScore { get; } = new(new[]
    {
        new HeatMapBand(1, HeatTone.Ok, "Within 1 SD"),
        new HeatMapBand(2, HeatTone.Warn, "1 to 2 SD"),
        new HeatMapBand(double.MaxValue, HeatTone.Bad, "Beyond 2 SD"),
    }, Absolute: true);

    /// <summary>A count scale: 0 ok, then up to <paramref name="warnUpTo"/> warn, more bad (open items, overdue counts).</summary>
    public static HeatMapScale Counts(double warnUpTo) => new(new[]
    {
        new HeatMapBand(0, HeatTone.Ok, "None"),
        new HeatMapBand(warnUpTo, HeatTone.Warn, $"1 to {warnUpTo}"),
        new HeatMapBand(double.MaxValue, HeatTone.Bad, $"More than {warnUpTo}"),
    });
}

/// <summary>
/// A heat map's content (shared block #7, pure): row and column labels and a cell per row and column (null: no cell). Built by
/// each page (QC fleet heat map QC.17; follow-ups and test suites can build their own) and drawn by <c>Controls/HeatMapGrid</c>.
/// </summary>
public sealed record HeatMapData(IReadOnlyList<string> Rows, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<HeatMapCell?>> Cells)
{
    public static HeatMapData Empty { get; } = new([], [], []);

    public bool IsEmpty => Rows.Count == 0 || Columns.Count == 0;

    public HeatMapCell? At(int row, int column) =>
        row >= 0 && row < Cells.Count && column >= 0 && column < Cells[row].Count ? Cells[row][column] : null;

    /// <summary>Builds the grid from (row, column, cell) entries; rows and columns in the order given, or sorted by label when null.</summary>
    public static HeatMapData From(IEnumerable<(string Row, string Column, HeatMapCell Cell)> entries,
        IReadOnlyList<string>? rows = null, IReadOnlyList<string>? columns = null)
    {
        var list = entries.ToList();
        var r = rows ?? list.Select(e => e.Row).Distinct().OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
        var c = columns ?? list.Select(e => e.Column).Distinct().OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
        var rowIndex = r.Select((s, i) => (s, i)).ToDictionary(x => x.s, x => x.i);
        var colIndex = c.Select((s, i) => (s, i)).ToDictionary(x => x.s, x => x.i);
        var cells = r.Select(_ => new HeatMapCell?[c.Count]).ToList();
        foreach (var (row, column, cell) in list)
            if (rowIndex.TryGetValue(row, out var ri) && colIndex.TryGetValue(column, out var ci))
                cells[ri][ci] = cell;
        return new HeatMapData(r, c, cells.Select(a => (IReadOnlyList<HeatMapCell?>)a).ToList());
    }
}
