using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>A floor of the printable floor maps: the drawing as shown, numbered markers and the list under it.</summary>
public sealed record FloorMapPrintPage(string Title, MapBitmap Drawing, FloorMapTransform Transform,
    IReadOnlyList<FloorMapPrintMarker> Markers, IReadOnlyList<FloorMapPrintNote> Notes, IReadOnlyList<FloorMapOverlay>? Overlays = null);

public sealed record FloorMapPrintMarker(int Number, MapPoint Point, PinTone Tone, bool Portable, string Unit, string Room, string State);

public sealed record FloorMapPrintNote(int Number, MapPoint Point, string Text);

/// <summary>
/// The printable floor maps (glossary: Floor map; the visit pack's floor maps): a landscape Letter page per floor with its drawing
/// (Simplify applied), a numbered dot per unit in the Site Map colours and a list of the units and room notes. Call it on the pool.
/// </summary>
public static class FloorMapPrintService
{
    public const string Title = "Floor maps";

    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";

    /// <summary>The print colours of the Site Map tones.</summary>
    private static SKColor ToneColour(PinTone tone) => tone switch
    {
        PinTone.Error => new SKColor(0xDC, 0x26, 0x26),
        PinTone.Warning => new SKColor(0xD9, 0x77, 0x06),
        PinTone.Success => new SKColor(0x16, 0xA3, 0x4A),
        _ => new SKColor(0x71, 0x71, 0x7A)
    };

    /// <summary>e.g. "Main Hospital_Floor maps_2026-12-11.pdf".</summary>
    public static string FileName(string site) => $"{GlobalConfig.SafeFileName(site, "Site")}_{Title}_{DateTime.Today.ToIsoDay()}.pdf";

    /// <summary>The pages for every floor of a site; a floor whose drawing is not on this computer is left out.</summary>
    /// <param name="overlays">The layer shapes to print on each floor (B3.15: the MR safety layer when it is on), or null.</param>
    public static List<FloorMapPrintPage> Pages(SiteFloorMaps data, IReadOnlyList<MapUnit> units, Func<SiteFloorMap, IReadOnlyList<FloorMapOverlay>>? overlays = null)
    {
        var pages = new List<FloorMapPrintPage>();
        foreach (var map in data.Maps)
        {
            if (map.ResolvedFile is not { } file || FloorMapFiles.Read(file) is not { } full) continue;
            var working = FloorMapImage.Shrink(full);
            var shown = FloorMapImage.Render(working, map.Adjustments);
            var number = 0;
            var markers = data.Markers.Where(m => m.FloorMapId == map.Id)
                .Select(m => (Marker: m, Unit: units.FirstOrDefault(u => u.UnitId == m.UnitId)))
                .Where(x => x.Unit is not null)
                .OrderBy(x => x.Marker.Y).ThenBy(x => x.Marker.X)
                .Select(x => new FloorMapPrintMarker(++number, x.Marker.Point, x.Unit!.Tone, x.Unit.IsPortable, x.Unit.Name, x.Unit.Room ?? "", x.Unit.StateText))
                .ToList();
            var noteNumber = 0;
            var notes = data.Notes.Where(n => n.FloorMapId == map.Id)
                .Select(n => new FloorMapPrintNote(++noteNumber, new MapPoint(n.X, n.Y), n.Text.Length > 0 ? n.Text : "(photo)")).ToList();
            pages.Add(new FloorMapPrintPage(map.Title, shown, new FloorMapTransform(working.Width, working.Height, map.Adjustments), markers, notes, overlays?.Invoke(map)));
        }

        return pages;
    }

    public static byte[] GeneratePdf(string site, IReadOnlyList<FloorMapPrintPage> pages)
    {
        if (pages.Count == 0) throw new InvalidOperationException("No floor map drawing is on this computer yet.");
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document =>
            {
                foreach (var floor in pages)
                    document.Page(page =>
                    {
                        page.Size(PageSizes.Letter.Landscape());
                        page.Margin(0.4f, Unit.Inch);
                        page.PageColor(Colors.White);
                        page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8).FontColor(Ink));
                        page.Header().PaddingBottom(4).Row(row =>
                        {
                            row.RelativeItem().Text(t =>
                            {
                                t.Span(floor.Title).Bold().FontSize(12);
                                t.Span("   " + site).FontColor(Muted);
                            });
                            row.AutoItem().AlignRight().Text(DateTime.Today.ToIsoDay()).FontColor(Muted);
                        });
                        page.Content().Row(row =>
                        {
                            row.RelativeItem(3).AlignTop().Image(Picture(floor)).FitArea();
                            row.ConstantItem(8);
                            row.RelativeItem(1).Column(column => List(column, floor));
                        });
                        page.Footer().AlignCenter().Text("Red: overdue or waiting · amber: due soon or under way · green: up to date · grey: nothing scheduled · dashed: portable unit (home room)")
                            .FontSize(7).FontColor(Muted);
                    });
            })
            .WithMetadata(new DocumentMetadata { Title = $"{site} {Title}", Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void List(ColumnDescriptor column, FloorMapPrintPage floor)
    {
        column.Spacing(3);
        column.Item().Text("Units").Bold().FontSize(9);
        if (floor.Markers.Count == 0) column.Item().Text("No units placed on this floor.").FontColor(Muted);
        foreach (var m in floor.Markers)
            column.Item().BorderBottom(0.5f).BorderColor(Rule).PaddingBottom(2).Text(t =>
            {
                t.Span($"{m.Number}  ").Bold();
                t.Span(m.Unit);
                if (m.Room.Length > 0) t.Span(" · Room " + m.Room).FontColor(Muted);
                t.Line(string.Empty);
                t.Span(m.State).FontColor(Muted).FontSize(7);
            });
        if (floor.Notes.Count == 0) return;
        column.Item().PaddingTop(6).Text("Room notes").Bold().FontSize(9);
        foreach (var n in floor.Notes)
            column.Item().Text(t =>
            {
                t.Span($"N{n.Number}  ").Bold();
                t.Span(n.Text);
            });
    }

    /// <summary>The drawing with its numbered markers and note tags, as PNG bytes.</summary>
    internal static byte[] Picture(FloorMapPrintPage floor)
    {
        var drawing = floor.Drawing;
        using var bitmap = new SKBitmap(new SKImageInfo(drawing.Width, drawing.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        System.Runtime.InteropServices.Marshal.Copy(drawing.Bgra, 0, bitmap.GetPixels(), drawing.Bgra.Length);
        using var canvas = new SKCanvas(bitmap);
        var radius = Math.Max(9f, Math.Min(drawing.Width, drawing.Height) / 55f);
        using var font = new SKFont(SKTypeface.Default, radius * 0.95f);
        using var fill = new SKPaint { IsAntialias = true };
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(2f, radius / 5), Color = SKColors.White };
        using var text = new SKPaint { IsAntialias = true, Color = SKColors.White };
        DrawOverlays(canvas, floor, radius);
        foreach (var m in floor.Markers)
        {
            var at = floor.Transform.ToView(m.Point);
            fill.Color = ToneColour(m.Tone);
            canvas.DrawCircle((float)at.X, (float)at.Y, radius, fill);
            stroke.PathEffect = m.Portable ? SKPathEffect.CreateDash(new[] { radius / 3, radius / 4 }, 0) : null;
            canvas.DrawCircle((float)at.X, (float)at.Y, radius, stroke);
            var label = m.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            canvas.DrawText(label, (float)at.X, (float)at.Y + font.Size * 0.36f, SKTextAlign.Center, font, text);
        }

        fill.Color = new SKColor(0xD9, 0x77, 0x06);
        foreach (var n in floor.Notes)
        {
            var at = floor.Transform.ToView(n.Point);
            var box = SKRect.Create((float)at.X - radius, (float)at.Y - radius * 0.7f, radius * 2, radius * 1.4f);
            canvas.DrawRoundRect(box, 3, 3, fill);
            canvas.DrawText("N" + n.Number, (float)at.X, (float)at.Y + font.Size * 0.3f, SKTextAlign.Center, font, text);
        }

        canvas.Flush();
        return FloorMapFiles.Png(new MapBitmap(BytesOf(bitmap), drawing.Width, drawing.Height));
    }

    /// <summary>The layer shapes (zones filled faintly, lines as strokes, dashed where asked) with their labels, under the markers.</summary>
    private static void DrawOverlays(SKCanvas canvas, FloorMapPrintPage floor, float radius)
    {
        if (floor.Overlays is not { Count: > 0 } overlays) return;
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(2f, radius / 4) };
        using var font = new SKFont(SKTypeface.Default, radius * 0.8f);
        using var ink = new SKPaint { IsAntialias = true, Color = new SKColor(0x11, 0x11, 0x13) };
        foreach (var overlay in overlays.Where(o => o.Points.Count >= 2))
        {
            using var path = new SKPath();
            var first = floor.Transform.ToView(overlay.Points[0]);
            path.MoveTo((float)first.X, (float)first.Y);
            foreach (var p in overlay.Points.Skip(1))
            {
                var v = floor.Transform.ToView(p);
                path.LineTo((float)v.X, (float)v.Y);
            }

            if (overlay.Closed) path.Close();
            var colour = ToneColour(overlay.Tone);
            if (overlay.Filled)
            {
                fill.Color = colour.WithAlpha(46);
                canvas.DrawPath(path, fill);
            }

            stroke.Color = colour;
            stroke.PathEffect = overlay.Dashed ? SKPathEffect.CreateDash(new[] { radius, radius / 2 }, 0) : null;
            canvas.DrawPath(path, stroke);
            if (overlay.Label is not { Length: > 0 } label) continue;
            var top = overlay.Points.Select(p => floor.Transform.ToView(p)).OrderBy(v => v.Y).First();
            canvas.DrawText(label, (float)top.X, (float)top.Y - radius * 0.3f, SKTextAlign.Center, font, ink);
        }
    }

    private static byte[] BytesOf(SKBitmap bitmap)
    {
        var bytes = new byte[bitmap.ByteCount];
        System.Runtime.InteropServices.Marshal.Copy(bitmap.GetPixels(), bytes, 0, bytes.Length);
        return bytes;
    }
}
