using System;
using System.Collections.Generic;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>A ring drawn on a picture to point at something, in parts of the picture's width and height (0 to 1).</summary>
public sealed record MarkupEllipse(double X, double Y, double Width, double Height)
{
    /// <summary>The ring between two corners a drag gave (any order), clamped to the picture.</summary>
    public static MarkupEllipse Between(double x1, double y1, double x2, double y2)
    {
        static double Clamp(double v) => Math.Clamp(v, 0, 1);
        var (left, right) = (Clamp(Math.Min(x1, x2)), Clamp(Math.Max(x1, x2)));
        var (top, bottom) = (Clamp(Math.Min(y1, y2)), Clamp(Math.Max(y1, y2)));
        return new MarkupEllipse(left, top, right - left, bottom - top);
    }

    /// <summary>Too small to be a ring the user meant (a click, not a drag).</summary>
    public bool IsTiny => Width < 0.01 || Height < 0.01;
}

/// <summary>
/// Quick markup of a picture (MSG.15; generic, for any picture file): rings drawn over the picture and saved as a new PNG,
/// leaving the original file as it was. The ring colour is the theme's error colour.
/// </summary>
public static class ImageMarkup
{
    /// <summary>The file types a picture preview opens.</summary>
    public static readonly IReadOnlySet<string> PictureExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };

    public static bool IsPicture(string? fileName) => PictureExtensions.Contains(System.IO.Path.GetExtension(fileName ?? ""));

    public static bool IsPdf(string? fileName) => string.Equals(System.IO.Path.GetExtension(fileName ?? ""), ".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>The picture with the rings drawn on it, as PNG bytes. Throws <see cref="InvalidOperationException"/> when the bytes are not a picture.</summary>
    public static byte[] Draw(byte[] picture, IReadOnlyList<MarkupEllipse> rings)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(rings);
        using var bitmap = SKBitmap.Decode(picture) ?? throw new InvalidOperationException("That file is not a picture Olympus can read.");
        using var surface = SKSurface.Create(new SKImageInfo(bitmap.Width, bitmap.Height));
        var canvas = surface.Canvas;
        canvas.DrawBitmap(bitmap, 0, 0);
        var stroke = Math.Max(3f, Math.Min(bitmap.Width, bitmap.Height) / 150f);
        using var paint = new SKPaint { Color = SKColor.Parse(ChartStyle.Error), Style = SKPaintStyle.Stroke, StrokeWidth = stroke, IsAntialias = true };
        foreach (var ring in rings)
            canvas.DrawOval(SKRect.Create((float)(ring.X * bitmap.Width), (float)(ring.Y * bitmap.Height),
                (float)(ring.Width * bitmap.Width), (float)(ring.Height * bitmap.Height)), paint);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>"photo-marked.png" for "photo.jpg".</summary>
    public static string MarkedName(string fileName) => System.IO.Path.GetFileNameWithoutExtension(fileName) + "-marked.png";
}
