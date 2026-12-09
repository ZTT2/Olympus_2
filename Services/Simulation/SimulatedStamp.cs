using System;
using SkiaSharp;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// Stamps "SIMULATED" in the top-left corner of a simulated image saved outside Sim Rad (SRD-10, Add to CBT as a picture), so a
/// teaching picture is never taken for a patient image. White text on a dark band, sized to the picture.
/// </summary>
public static class SimulatedStamp
{
    public const string Text = "SIMULATED";

    /// <summary>The PNG <paramref name="png"/> with the stamp, as PNG bytes; the input unchanged when it can't be decoded.</summary>
    public static byte[] Stamp(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (png.Length == 0) return png;
        // SKBitmap.Decode(byte[]) throws on bytes it has no codec for; a codec made first returns null instead.
        using var stream = new SKMemoryStream(png);
        using var codec = SKCodec.Create(stream);
        if (codec is null) return png;
        using var bitmap = SKBitmap.Decode(codec);
        if (bitmap is null) return png;
        using var surface = SKSurface.Create(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.DrawBitmap(bitmap, 0, 0);
        var size = Math.Max(12f, bitmap.Height / 24f);
        using var font = new SKFont(SKTypeface.Default, size) { Embolden = true };
        var width = font.MeasureText(Text);
        var pad = size / 3;
        using (var band = new SKPaint { Color = new SKColor(0, 0, 0, 170), IsAntialias = true })
            canvas.DrawRect(pad, pad, width + 2 * pad, size + 2 * pad, band);
        using (var ink = new SKPaint { Color = SKColors.White, IsAntialias = true })
            canvas.DrawText(Text, 2 * pad, 2 * pad - font.Metrics.Ascent, font, ink);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
