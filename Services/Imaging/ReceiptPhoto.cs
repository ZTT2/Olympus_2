using System;
using System.IO;
using Olympus.Sync.Contracts;
using Olympus_2.Models.Money;
using SkiaSharp;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Turns a picture of a receipt into what is kept with a visit expense (Q47): upright, at most <see cref="MaxSide"/> pixels on its long side, and drawn
/// again as a new JPEG, so nothing of the original file's metadata (place, time, device) is in it.
/// </summary>
public static class ReceiptPhoto
{
    public const int MaxSide = 1600;

    /// <summary>A picture with more pixels than this is not opened: it would fill the memory.</summary>
    private const long MostPixels = 120_000_000;

    /// <summary>The largest file that is read.</summary>
    public const long MostBytes = 60L * 1024 * 1024;

    /// <summary>The receipt for <paramref name="image"/>, or null when it is no picture that can be read.</summary>
    public static ReceiptFile? From(byte[] image, string fileName)
    {
        if (image.LongLength > MostBytes) return null;
        using (var data = SKData.CreateCopy(image))
        using (var codec = SKCodec.Create(data))
            if (codec is null || (long)codec.Info.Width * codec.Info.Height > MostPixels) return null;

        using var upright = PhonePhoto.Decode(image);
        if (upright is null) return null;
        var scale = Math.Min(1.0, (double)MaxSide / Math.Max(upright.Width, upright.Height));
        using var small = new SKBitmap(new SKImageInfo(Math.Max(1, (int)Math.Round(upright.Width * scale)), Math.Max(1, (int)Math.Round(upright.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(small))
        {
            canvas.Clear(SKColors.White);
            using var picture = SKImage.FromBitmap(upright);
            canvas.DrawImage(picture, new SKRect(0, 0, small.Width, small.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        using var drawn = SKImage.FromBitmap(small);
        foreach (var quality in (int[])[82, 65, 45])
        {
            using var encoded = drawn.Encode(SKEncodedImageFormat.Jpeg, quality);
            var jpeg = encoded.ToArray();
            if (ReceiptRules.Problem(jpeg) is null) return new ReceiptFile(NameOf(fileName), jpeg);
        }

        return null;
    }

    /// <summary>The file's own name with the new type; no folder of the computer goes with it.</summary>
    private static string NameOf(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]).Trim();
        return (name.Length == 0 ? "Receipt" : name.Length > 80 ? name[..80] : name) + ".jpg";
    }
}
