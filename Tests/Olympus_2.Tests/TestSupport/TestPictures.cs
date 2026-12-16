using System;
using SkiaSharp;

namespace Olympus_2.Tests.TestSupport;

/// <summary>Small drawn pictures for the tests of the site group images.</summary>
internal static class TestPictures
{
    public static byte[] Draw(int width, int height, Action<SKCanvas> draw, SKEncodedImageFormat format = SKEncodedImageFormat.Png, int quality = 100)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            draw(canvas);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, quality);
        return data.ToArray();
    }

    /// <summary>A disc on no background: the corners stay transparent.</summary>
    public static byte[] Disc(SKColor colour, int width = 120, int height = 120) => Draw(width, height, canvas =>
    {
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawOval(new SKRect(0, 0, width, height), paint);
    });
}
