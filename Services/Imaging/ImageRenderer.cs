using System;
using System.Collections.Generic;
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

    /// <summary>The frame at <paramref name="scale"/>× with annotations and corner text, as PNG bytes.</summary>
    public static byte[] RenderPng(ImageFrame f, WindowLevel wl, bool invert, IReadOnlyList<Annotation> annotations,
        IReadOnlyList<string> cornerText, int scale = 1)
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

        using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = scale, IsAntialias = true, Color = OverlayColour };
        using var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true, Color = OverlayColour };
        using var font = new SKFont { Size = 11 * scale };
        foreach (var a in annotations)
        foreach (var p in OverlayLayout.Build(a))
        {
            stroke.Color = fill.Color = p.Highlighted ? HighlightColour : OverlayColour;
            switch (p)
            {
                case OverlayLine l:
                    canvas.DrawLine(S(l.A.X, scale), S(l.A.Y, scale), S(l.B.X, scale), S(l.B.Y, scale), stroke);
                    break;
                case OverlayEllipse e:
                    canvas.DrawOval(new SKRect(S(e.TopLeft.X, scale), S(e.TopLeft.Y, scale), S(e.BottomRight.X, scale), S(e.BottomRight.Y, scale)), stroke);
                    break;
                case OverlayPolygon poly when poly.Points.Count > 1:
                    using (var path = new SKPath())
                    {
                        path.MoveTo(S(poly.Points[0].X, scale), S(poly.Points[0].Y, scale));
                        for (var i = 1; i < poly.Points.Count; i++) path.LineTo(S(poly.Points[i].X, scale), S(poly.Points[i].Y, scale));
                        if (poly.Closed) path.Close();
                        canvas.DrawPath(path, stroke);
                    }
                    break;
                case OverlayText t:
                    canvas.DrawText(t.Text, S(t.Anchor.X, scale), S(t.Anchor.Y, scale) + font.Size, font, fill);
                    break;
            }
        }

        fill.Color = SKColors.White;
        var y = font.Size + 2;
        foreach (var line in cornerText)
        {
            canvas.DrawText(line, 4, y, font, fill);
            y += font.Size + 2;
        }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static float S(double v, int scale) => (float)(v * scale);
}
