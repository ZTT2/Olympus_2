using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.RadiationSafety;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>
/// The picture of an in-room scatter map (B3.20) as PNG bytes: the room from above with the kerma bands (highest red to lowest green), isodose lines between
/// them, the scatter centre, the readings and the staff positions with their values, and a legend under the room. Pure SkiaSharp, no UI thread: the app
/// shows it on the Scatter Maps tab and the poster PDF prints it.
/// </summary>
public static class ScatterMapPicture
{
    /// <summary>The longest side of the room in pixels.</summary>
    public const int RoomPixels = 900;

    private const int Cell = 3, Margin = 24, LegendHeight = 64;

    // The tone colours of the printed floor maps (FloorMapPrintService): Error, Warning, Success, at falling strength for falling bands.
    private static readonly SKColor[] BandColours =
    [
        new(0xDC, 0x26, 0x26, 150), new(0xDC, 0x26, 0x26, 90), new(0xD9, 0x77, 0x06, 110), new(0xD9, 0x77, 0x06, 60), new(0x16, 0xA3, 0x4A, 70), new(0x16, 0xA3, 0x4A, 30)
    ];

    private static readonly SKColor Ink = new(0x11, 0x11, 0x13), Muted = new(0x71, 0x71, 0x7A);

    /// <summary>The band colour for band <paramref name="band"/> of <paramref name="count"/> levels (the last band, under every level, is the faintest).</summary>
    public static SKColor BandColour(int band, int count) => BandColours[Math.Clamp(count == 0 ? BandColours.Length - 1 : band * (BandColours.Length - 1) / Math.Max(1, count), 0, BandColours.Length - 1)];

    /// <summary>The PNG, or null when the map has nothing to draw from (no reading, no model).</summary>
    public static byte[]? Png(ScatterMap map)
    {
        var levels = ScatterMaps.Levels(map);
        if (levels.Count == 0) return null;
        var scale = RoomPixels / Math.Max(map.RoomWidth, map.RoomLength);
        var roomW = (int)Math.Round(map.RoomWidth * scale);
        var roomH = (int)Math.Round(map.RoomLength * scale);
        var width = roomW + 2 * Margin;
        var height = roomH + 2 * Margin + LegendHeight;
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var fill = new SKPaint { Style = SKPaintStyle.Fill };
        using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, Color = Ink };

        // Bands, cell by cell, and the isodose lines where the band changes between neighbours.
        var cols = (roomW + Cell - 1) / Cell;
        var rows = (roomH + Cell - 1) / Cell;
        var bands = new int[cols, rows];
        for (var i = 0; i < cols; i++)
            for (var j = 0; j < rows; j++)
            {
                var x = (i + 0.5) * Cell / scale;
                var y = (j + 0.5) * Cell / scale;
                bands[i, j] = ScatterMaps.ValueAt(map, x, y) is { } v ? ScatterMaps.Band(levels, v) : levels.Count;
                fill.Color = BandColour(bands[i, j], levels.Count);
                canvas.DrawRect(Margin + i * Cell, Margin + j * Cell, Cell, Cell, fill);
            }

        for (var i = 0; i < cols; i++)
            for (var j = 0; j < rows; j++)
            {
                if (i + 1 < cols && bands[i + 1, j] != bands[i, j])
                    canvas.DrawLine(Margin + (i + 1) * Cell, Margin + j * Cell, Margin + (i + 1) * Cell, Margin + (j + 1) * Cell, line);
                if (j + 1 < rows && bands[i, j + 1] != bands[i, j])
                    canvas.DrawLine(Margin + i * Cell, Margin + (j + 1) * Cell, Margin + (i + 1) * Cell, Margin + (j + 1) * Cell, line);
            }

        // The room's walls.
        line.StrokeWidth = 3;
        canvas.DrawRect(Margin, Margin, roomW, roomH, line);

        using var font = new SKFont(SKTypeface.Default, 15);
        using var small = new SKFont(SKTypeface.Default, 12);
        using var ink = new SKPaint { IsAntialias = true, Color = Ink };
        using var muted = new SKPaint { IsAntialias = true, Color = Muted };
        using var white = new SKPaint { IsAntialias = true, Color = SKColors.White };
        SKPoint At(double x, double y) => new((float)(Margin + x * scale), (float)(Margin + y * scale));

        // The scatter centre: a cross over the table.
        var centre = At(map.CentreX, map.CentreY);
        line.StrokeWidth = 2.5f;
        canvas.DrawLine(centre.X - 10, centre.Y, centre.X + 10, centre.Y, line);
        canvas.DrawLine(centre.X, centre.Y - 10, centre.X, centre.Y + 10, line);
        canvas.DrawText("Patient", centre.X + 12, centre.Y - 6, SKTextAlign.Left, small, ink);

        foreach (var p in map.IsMeasured ? map.Points : [])
        {
            var at = At(p.X, p.Y);
            canvas.DrawCircle(at, 3.5f, muted);
            canvas.DrawText(Number(p.Value), at.X + 6, at.Y + 4, SKTextAlign.Left, small, muted);
        }

        foreach (var s in ScatterMaps.StaffValues(map))
        {
            var at = At(s.Position.X, s.Position.Y);
            canvas.DrawCircle(at, 11, ink);
            canvas.DrawText(Initial(s.Position.Name), at.X, at.Y + 5, SKTextAlign.Center, font, white);
            canvas.DrawText($"{s.Position.Name}: {Number(s.Value)}", at.X + 15, at.Y + 5, SKTextAlign.Left, font, ink);
        }

        // Legend: a swatch for each band with its range.
        var legendTop = Margin * 2 + roomH;
        canvas.DrawText($"Air kerma in {map.ValueUnit} (unshielded; no apron or ceiling shield)", Margin, legendTop + 6, SKTextAlign.Left, small, muted);
        var x0 = (float)Margin;
        var labels = LegendLines(levels);
        for (var band = 0; band <= levels.Count; band++)
        {
            var label = labels[band];
            fill.Color = BandColour(band, levels.Count);
            canvas.DrawRect(x0, legendTop + 16, 22, 16, fill);
            line.StrokeWidth = 1;
            canvas.DrawRect(x0, legendTop + 16, 22, 16, line);
            canvas.DrawText(label, x0 + 28, legendTop + 29, SKTextAlign.Left, small, ink);
            x0 += 28 + small.MeasureText(label) + 18;
        }

        canvas.Flush();
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>A value with as many figures as it needs: 1200, 35, 2.5, 0.04.</summary>
    public static string Number(double value) =>
        value.ToString(value >= 100 ? "0" : value >= 10 ? "0.#" : value >= 1 ? "0.##" : "0.###", CultureInfo.CurrentCulture);

    private static string Initial(string name) => name.Trim() is { Length: > 0 } n ? n[..1].ToUpperInvariant() : "?";

    /// <summary>The bands as legend lines (for the panel and the poster): range and colour index.</summary>
    public static IReadOnlyList<string> LegendLines(IReadOnlyList<double> levels) =>
        Enumerable.Range(0, levels.Count + 1).Select(b => b == 0 ? $"≥ {Number(levels[0])}" : b == levels.Count ? $"< {Number(levels[^1])}" : $"{Number(levels[b])} to {Number(levels[b - 1])}").ToList();
}
