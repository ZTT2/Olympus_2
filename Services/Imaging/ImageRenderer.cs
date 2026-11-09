using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Olympus_2.Models.Imaging;
using SkiaSharp;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Turns frames into pixels: BGRA bytes for the screen, and PNG files with the same overlays as the screen
/// (via <see cref="OverlayLayout"/>) for exports and reports.
/// </summary>
public static class ImageRenderer
{
    public static readonly SKColor OverlayColour = new(OverlayColors.Measurement);
    public static readonly SKColor HighlightColour = new(OverlayColors.Selection);

    /// <summary>Premultiplied BGRA, 4 bytes per pixel. Colour frames ignore the window.</summary>
    public static byte[] ToBgra(ImageFrame f, WindowLevel wl, bool invert)
    {
        var n = f.Width * f.Height;
        var bytes = new byte[n * 4];
        var flip = invert ^ f.InvertDisplay;
        if (f.Rgb is { } rgb)
        {
            for (var i = 0; i < n; i++)
            {
                var c = rgb[i];
                bytes[i * 4] = (byte)(c & 0xFF);
                bytes[i * 4 + 1] = (byte)((c >> 8) & 0xFF);
                bytes[i * 4 + 2] = (byte)((c >> 16) & 0xFF);
                bytes[i * 4 + 3] = 0xFF;
            }
            return bytes;
        }
        var values = f.Values;
        // Integer frames (most CT and MR) map through a 64 k table: one window function per grey value, not per pixel.
        byte[]? lut = null;
        if (f.IsIntegerValued)
        {
            lut = new byte[65536];
            for (var v = 0; v < lut.Length; v++)
            {
                var g = wl.Map(v + short.MinValue);
                lut[v] = flip ? (byte)(255 - g) : g;
            }
        }
        for (var i = 0; i < n; i++)
        {
            byte g;
            if (lut is not null) g = lut[(int)values[i] - short.MinValue];
            else
            {
                g = wl.Map(values[i]);
                if (flip) g = (byte)(255 - g);
            }
            bytes[i * 4] = g;
            bytes[i * 4 + 1] = g;
            bytes[i * 4 + 2] = g;
            bytes[i * 4 + 3] = 0xFF;
        }
        return bytes;
    }

    /// <summary>
    /// The frame at <paramref name="scale"/>× with annotations and image text (corner text, measurement labels, orientation
    /// letters, scale bar), as PNG bytes. The image text is the plan of <see cref="ImageTextLayout.Arrange"/>, as on screen.
    /// </summary>
    public static byte[] RenderPng(ImageFrame f, WindowLevel wl, bool invert, IReadOnlyList<Annotation> annotations,
        ImageTextContent content, int scale = 1)
    {
        scale = Math.Max(1, scale);
        using var source = new SKBitmap(new SKImageInfo(f.Width, f.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var bgra = ToBgra(f, wl, invert);
        Marshal.Copy(bgra, 0, source.GetPixels(), bgra.Length);
        using var sourceImage = SKImage.FromBitmap(source);

        var info = new SKImageInfo(f.Width * scale, f.Height * scale, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Black);
        canvas.DrawImage(sourceImage, new SKRect(0, 0, info.Width, info.Height), new SKSamplingOptions(SKFilterMode.Nearest));

        // Shapes: unselected first, then selected.
        foreach (var selected in new[] { false, true })
            foreach (var a in annotations.Where(x => x.IsSelected == selected))
                foreach (var p in OverlayLayout.Shapes(a))
                    DrawShape(canvas, p, scale);

        var requests = new List<LabelRequest>();
        foreach (var a in annotations)
            if (OverlayLayout.LabelRequestFor(a, p => (p.X * scale, p.Y * scale)) is { } r) requests.Add(r);

        using var regular = SKTypeface.Default;
        using var bold = SKTypeface.FromFamilyName(null, SKFontStyle.Bold);
        (double Width, double Height) Measure(string text, double size, bool semibold)
        {
            using var font = new SKFont(semibold ? bold : regular, (float)size);
            return (font.MeasureText(text), font.Metrics.Descent - font.Metrics.Ascent);
        }

        var plan = ImageTextLayout.Arrange(content, requests, f.Width * scale, f.Height * scale, scale, scale, Measure);

        using var line = new SKPaint { Style = SKPaintStyle.Stroke, IsAntialias = true };
        foreach (var l in plan.Leaders)
        {
            line.Color = new SKColor(0x99000000);
            line.StrokeWidth = 2.5f * scale;
            canvas.DrawLine((float)l.X1, (float)l.Y1, (float)l.X2, (float)l.Y2, line);
            line.Color = AccentColour(l.Accent);
            line.StrokeWidth = scale;
            canvas.DrawLine((float)l.X1, (float)l.Y1, (float)l.X2, (float)l.Y2, line);
        }
        foreach (var b in plan.Labels) DrawBlock(canvas, b, scale, regular, bold);
        DrawBlock(canvas, plan.TopLeft, scale, regular, bold);
        DrawBlock(canvas, plan.TopRight, scale, regular, bold);
        DrawBlock(canvas, plan.BottomLeft, scale, regular, bold);
        DrawBlock(canvas, plan.BottomRight, scale, regular, bold);
        foreach (var b in plan.Letters) DrawBlock(canvas, b, scale, regular, bold);
        if (plan.ScaleBar is { } bar)
        {
            using var path = new SKPath();
            path.MoveTo((float)bar.X1, (float)(bar.Y - bar.TickHeight));
            path.LineTo((float)bar.X1, (float)bar.Y);
            path.LineTo((float)bar.X2, (float)bar.Y);
            path.LineTo((float)bar.X2, (float)(bar.Y - bar.TickHeight));
            line.Color = new SKColor(0x99000000);
            line.StrokeWidth = 3f * scale;
            canvas.DrawPath(path, line);
            line.Color = SKColors.White;
            line.StrokeWidth = 1.5f * scale;
            canvas.DrawPath(path, line);
        }
        DrawBlock(canvas, plan.ScaleBarLabel, scale, regular, bold);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static SKColor AccentColour(TextAccent a) => a == TextAccent.Selection ? HighlightColour : OverlayColour;

    /// <summary>Draws one overlay shape: a dark under-stroke, then the stroke in the measurement or selection colour.</summary>
    private static void DrawShape(SKCanvas canvas, OverlayPrimitive p, int scale)
    {
        if (p is OverlayText) return;
        using var under = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 3 * scale, IsAntialias = true, Color = new SKColor(0, 0, 0, 0x99) };
        using var stroke = new SKPaint
        {
            Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f * scale, IsAntialias = true,
            Color = p.Highlighted ? HighlightColour : OverlayColour,
        };
        var dashed = p switch { OverlayLine l => l.Dashed, OverlayEllipse e => e.Dashed, OverlayPolygon g => g.Dashed, _ => false };
        using var dash = dashed ? SKPathEffect.CreateDash(new float[] { 4 * scale, 3 * scale }, 0) : null;
        if (dash is not null) { under.PathEffect = dash; stroke.PathEffect = dash; }
        foreach (var paint in new[] { under, stroke })
        {
            switch (p)
            {
                case OverlayLine l:
                    canvas.DrawLine(S(l.A.X, scale), S(l.A.Y, scale), S(l.B.X, scale), S(l.B.Y, scale), paint);
                    break;
                case OverlayEllipse e:
                    canvas.DrawOval(new SKRect(S(e.TopLeft.X, scale), S(e.TopLeft.Y, scale), S(e.BottomRight.X, scale), S(e.BottomRight.Y, scale)), paint);
                    break;
                case OverlayPolygon poly when poly.Points.Count > 1:
                    using (var path = new SKPath())
                    {
                        path.MoveTo(S(poly.Points[0].X, scale), S(poly.Points[0].Y, scale));
                        for (var i = 1; i < poly.Points.Count; i++) path.LineTo(S(poly.Points[i].X, scale), S(poly.Points[i].Y, scale));
                        if (poly.Closed) path.Close();
                        canvas.DrawPath(path, paint);
                    }
                    break;
                case OverlayCross c:
                {
                    var cx = S(c.Centre.X, scale);
                    var cy = S(c.Centre.Y, scale);
                    float near = 2 * scale, far = 8 * scale;
                    canvas.DrawLine(cx - far, cy, cx - near, cy, paint);
                    canvas.DrawLine(cx + near, cy, cx + far, cy, paint);
                    canvas.DrawLine(cx, cy - far, cx, cy - near, paint);
                    canvas.DrawLine(cx, cy + near, cx, cy + far, paint);
                    break;
                }
            }
        }
    }

    /// <summary>Draws a planned text block: a dark rounded box, an accent bar when accented, then its runs.</summary>
    private static void DrawBlock(SKCanvas canvas, TextBlockPlan? block, int scale, SKTypeface regular, SKTypeface bold)
    {
        if (block is null) return;
        var box = new SKRect((float)block.Box.X, (float)block.Box.Y, (float)block.Box.Right, (float)block.Box.Bottom);
        using var paint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = new SKColor(0, 0, 0, 0xB0) };
        canvas.DrawRoundRect(box, 4 * scale, 4 * scale, paint);
        if (block.Accent != TextAccent.None)
        {
            paint.Color = AccentColour(block.Accent);
            canvas.DrawRect(new SKRect(box.Left, box.Top, box.Left + 2 * scale, box.Bottom), paint);
        }
        foreach (var run in block.Runs)
        {
            using var font = new SKFont(run.Semibold ? bold : regular, (float)run.FontSize);
            paint.Color = run.Dim ? new SKColor(255, 255, 255, 0xCC) : SKColors.White;
            canvas.DrawText(run.Text, (float)run.X, (float)(run.Y - font.Metrics.Ascent), font, paint);
        }
    }

    private static float S(double v, int scale) => (float)(v * scale);
}
