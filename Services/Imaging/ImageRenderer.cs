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

    /// <summary>
    /// Premultiplied BGRA, 4 bytes per pixel. Colour frames ignore the window and the LUT. The LUT, if given and not Grey,
    /// is applied after window and inversion: each grey value 0–255 takes the LUT entry's colour instead of grey.
    /// A null or Grey LUT gives the same bytes as no LUT.
    /// </summary>
    public static byte[] ToBgra(ImageFrame f, WindowLevel wl, bool invert, ColourLut? lut = null)
    {
        var bytes = new byte[f.Width * f.Height * 4];
        FillBgra(f, wl, invert, lut, bytes);
        return bytes;
    }

    /// <summary>Frames at least this many pixels are filled in parallel (a DX or mammography frame on a window/level drag).</summary>
    private const int ParallelPixels = 1 << 20;

    /// <summary>
    /// <see cref="ToBgra"/> into <paramref name="destination"/> (at least width × height × 4 bytes), so a window/level drag
    /// reuses one buffer instead of allocating a frame-sized array per step. Same bytes as <see cref="ToBgra"/>.
    /// </summary>
    public static void FillBgra(ImageFrame f, WindowLevel wl, bool invert, ColourLut? lut, byte[] destination)
    {
        var n = f.Width * f.Height;
        if (destination.Length < n * 4) throw new ArgumentException("The buffer is smaller than the frame.", nameof(destination));
        var flip = invert ^ f.InvertDisplay;
        // One 32-bit store per pixel: B, G, R, A in memory order on the little-endian machines Olympus runs on.
        if (f.Rgb is { } rgb)
        {
            ForRanges(n, f.Width, (from, to) =>
            {
                var pixels = MemoryMarshal.Cast<byte, uint>(destination.AsSpan(0, n * 4));
                for (var i = from; i < to; i++) pixels[i] = (rgb[i] & 0xFFFFFFu) | 0xFF000000u;
            });
            return;
        }

        // The colour of each grey level 0–255: grey, or the LUT's colour when a LUT other than Grey is given.
        var palette = lut is null || IsGreyLut(lut) ? null : lut.Argb;
        var colours = new uint[256];
        for (var g = 0; g < 256; g++)
            colours[g] = palette is null ? (uint)g * 0x010101u | 0xFF000000u : (palette[g] & 0xFFFFFFu) | 0xFF000000u;

        var values = f.Values;
        if (f.IsIntegerValued)
        {
            // Integer frames (most CT and MR) map through a 64 k table: one window function per value, not per pixel.
            var table = new uint[65536];
            for (var v = 0; v < table.Length; v++)
            {
                var g = wl.Map(v + short.MinValue);
                table[v] = colours[flip ? 255 - g : g];
            }

            ForRanges(n, f.Width, (from, to) =>
            {
                var pixels = MemoryMarshal.Cast<byte, uint>(destination.AsSpan(0, n * 4));
                for (var i = from; i < to; i++) pixels[i] = table[(int)values[i] - short.MinValue];
            });
            return;
        }

        ForRanges(n, f.Width, (from, to) =>
        {
            var pixels = MemoryMarshal.Cast<byte, uint>(destination.AsSpan(0, n * 4));
            for (var i = from; i < to; i++)
            {
                var g = wl.Map(values[i]);
                pixels[i] = colours[flip ? 255 - g : g];
            }
        });
    }

    /// <summary>Runs <paramref name="fill"/> over [0, <paramref name="n"/>): at once for a small frame, else in blocks of whole rows on the pool.</summary>
    private static void ForRanges(int n, int width, Action<int, int> fill)
    {
        if (n < ParallelPixels || Environment.ProcessorCount < 2)
        {
            fill(0, n);
            return;
        }

        var rows = n / Math.Max(1, width);
        var blockRows = Math.Max(16, rows / (Environment.ProcessorCount * 4));
        var blocks = (rows + blockRows - 1) / blockRows;
        System.Threading.Tasks.Parallel.For(0, blocks, b =>
        {
            var from = b * blockRows * width;
            fill(from, Math.Min(n, from + blockRows * width));
        });
    }

    /// <summary>True for the Grey LUT (by reference or by name), which leaves the grey output unchanged.</summary>
    private static bool IsGreyLut(ColourLut lut) =>
        ReferenceEquals(lut, ColourLuts.Grey) || string.Equals(lut.Name, ColourLuts.Grey.Name, StringComparison.Ordinal);

    /// <summary>
    /// The frame at <paramref name="scale"/>× with annotations and image text (corner text, measurement labels, orientation
    /// letters, scale bar), as PNG bytes. The image text is the plan of <see cref="ImageTextLayout.Arrange"/>, as on screen.
    /// The optional <paramref name="lut"/> colours the image as in <see cref="ToBgra"/>.
    /// </summary>
    public static byte[] RenderPng(ImageFrame f, WindowLevel wl, bool invert, IReadOnlyList<Annotation> annotations,
        ImageTextContent content, int scale = 1, ColourLut? lut = null)
    {
        scale = Math.Max(1, scale);
        using var source = new SKBitmap(new SKImageInfo(f.Width, f.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var bgra = ToBgra(f, wl, invert, lut);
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

        // The shared default typeface is not ours to dispose; the semibold one is.
        var regular = SKTypeface.Default;
        using var bold = SKTypeface.FromFamilyName(null,
            new SKFontStyle(SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright));
        (double Width, double Height) Measure(string text, double size, bool semibold)
        {
            using var font = new SKFont(semibold ? bold : regular, (float)size);
            return (font.MeasureText(text), font.Metrics.Descent - font.Metrics.Ascent);
        }

        // The colour bar shows the LUT over the window; colour frames never show it.
        content = content.WithColourBar(lut, wl, f.Rgb is not null);
        var plan = ImageTextLayout.Arrange(content, requests, f.Width * scale, f.Height * scale, scale, scale, Measure);

        using var line = new SKPaint { Style = SKPaintStyle.Stroke, IsAntialias = true };

        // The same order as on screen: corner text, orientation letters and the scale bar; then the leaders and labels
        // of unselected annotations; the selected annotation's leader and label last.
        DrawBlock(canvas, plan.TopLeft, scale, regular, bold);
        DrawBlock(canvas, plan.TopRight, scale, regular, bold);
        DrawBlock(canvas, plan.BottomLeft, scale, regular, bold);
        DrawBlock(canvas, plan.BottomRight, scale, regular, bold);
        foreach (var b in plan.Letters) DrawBlock(canvas, b, scale, regular, bold);
        if (plan.ScaleBar is { } bar)
        {
            float x1 = (float)bar.X1, x2 = (float)bar.X2, y = (float)bar.Y;
            float top = (float)(bar.Y - bar.TickHeight), bottom = (float)(bar.Y + bar.TickHeight);
            foreach (var (colour, width) in new[] { (new SKColor(0x99000000), 3.5f * scale), (SKColors.White, 1.5f * scale) })
            {
                line.Color = colour;
                line.StrokeWidth = width;
                canvas.DrawLine(x1, y, x2, y, line);
                canvas.DrawLine(x1, top, x1, bottom, line);
                canvas.DrawLine(x2, top, x2, bottom, line);
            }
        }
        DrawBlock(canvas, plan.ScaleBarLabel, scale, regular, bold);
        if (plan.ColourBar is { } colourBar)
        {
            using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = false };
            float cx = (float)Math.Round(colourBar.Strip.X), cw = (float)Math.Round(colourBar.Strip.Width);
            for (var r = 0; r < colourBar.RowCount; r++)
            {
                fill.Color = new SKColor(colourBar.ColourAtRow(r) | 0xFF000000u);
                canvas.DrawRect(new SKRect(cx, colourBar.FirstRow + r, cx + cw, colourBar.FirstRow + r + 1), fill);
            }
            DrawBlock(canvas, colourBar.TopLabel, scale, regular, bold);
            DrawBlock(canvas, colourBar.BottomLabel, scale, regular, bold);
        }

        foreach (var selected in new[] { false, true })
        {
            foreach (var l in plan.Leaders)
            {
                if ((l.Accent == TextAccent.Selection) != selected) continue;
                line.Color = new SKColor(0x99000000);
                line.StrokeWidth = 2.5f * scale;
                canvas.DrawLine((float)l.X1, (float)l.Y1, (float)l.X2, (float)l.Y2, line);
                line.Color = AccentColour(l.Accent);
                line.StrokeWidth = scale;
                canvas.DrawLine((float)l.X1, (float)l.Y1, (float)l.X2, (float)l.Y2, line);
            }
            // Each label request is for one annotation; the request says whether it is the selected one.
            for (var i = 0; i < plan.Labels.Count && i < requests.Count; i++)
                if (requests[i].Selected == selected) DrawBlock(canvas, plan.Labels[i], scale, regular, bold);
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static SKColor AccentColour(TextAccent a) => a == TextAccent.Selection ? HighlightColour : OverlayColour;

    /// <summary>Draws one overlay shape: a dark under-stroke, then the stroke in the measurement or selection colour.</summary>
    private static void DrawShape(SKCanvas canvas, OverlayPrimitive p, int scale)
    {
        using var under = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = (p.Highlighted ? 4 : 3) * scale, IsAntialias = true, Color = new SKColor(0, 0, 0, 0x99) };
        using var stroke = new SKPaint
        {
            Style = SKPaintStyle.Stroke, StrokeWidth = (p.Highlighted ? 2f : 1.5f) * scale, IsAntialias = true,
            Color = p.Highlighted ? HighlightColour : OverlayColour,
        };
        var dashed = p switch { OverlayLine l => l.Dashed, OverlayEllipse e => e.Dashed, OverlayPolygon g => g.Dashed, _ => false };
        using var dash = dashed ? SKPathEffect.CreateDash(new float[] { 4 * scale, 3 * scale }, 0) : null;
        // As on screen, the under-stroke is solid and only the stroke is dashed.
        if (dash is not null) stroke.PathEffect = dash;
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
        // Measurement labels (accented) have radius 3, corner blocks, letters and the scale label radius 4, as on screen.
        var radius = (block.Accent == TextAccent.None ? 4 : 3) * scale;
        canvas.DrawRoundRect(box, radius, radius, paint);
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
