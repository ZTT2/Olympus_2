using System;
using System.IO;
using System.Linq;
using Olympus.Sync.Contracts;
using SkiaSharp;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Turns a picture that the user chose into what is kept with a site group (D378): upright, its proportions and its transparency kept, at most
/// 256 pixels on its long side (shown up to 96 at 200 % scaling) and drawn again as a new PNG, so nothing else of the original file is in it. A
/// PNG over the limit of <see cref="SiteGroupImageRules"/> is made smaller in steps.
/// </summary>
public static class SiteGroupPicture
{
    /// <summary>A picture with more pixels than this is not opened: it would fill the memory.</summary>
    private const long MostPixels = 120_000_000;

    /// <summary>The largest file that is read.</summary>
    public const long MostBytes = 60L * 1024 * 1024;

    private static readonly int[] Sides = [SiteGroupImageRules.MaxSide, 224, 192, 160, 128, 96];

    /// <summary>The file types that the picker offers.</summary>
    public static readonly string[] Types = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"];

    /// <summary>The PNG for a group; throws <see cref="ArgumentException"/> with a message for the person when it can't be made.</summary>
    public static byte[] Make(byte[] image, string fileName)
    {
        var name = fileName.Replace('\\', '/').Split('/')[^1];
        if (image.LongLength > MostBytes) throw new ArgumentException($"{name} is over 60 MB.");
        if (IsSvg(image, name)) throw new ArgumentException($"{name} is an SVG drawing. Olympus can't read SVG files: open it in a browser or a drawing program, save it as a PNG, and choose that file.");
        try
        {
            using (var data = SKData.CreateCopy(image))
            using (var codec = SKCodec.Create(data))
                if (codec is null || (long)codec.Info.Width * codec.Info.Height > MostPixels) throw new ArgumentException(CleanPhoto.Problem(name));
            using var upright = PhonePhoto.Decode(image, SKColors.Transparent) ?? throw new ArgumentException(CleanPhoto.Problem(name));
            foreach (var side in Sides)
            {
                var png = Encode(upright, side);
                if (SiteGroupImageRules.Problem(png) is null) return png;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or OutOfMemoryException or IOException)
        {
            throw new ArgumentException(CleanPhoto.Problem(name), ex);
        }

        throw new ArgumentException($"{name} can't be made small enough. Choose a simpler picture.");
    }

    private static byte[] Encode(SKBitmap picture, int side)
    {
        var scale = Math.Min(1.0, (double)side / Math.Max(picture.Width, picture.Height));
        var (width, height) = (Math.Max(1, (int)Math.Round(picture.Width * scale)), Math.Max(1, (int)Math.Round(picture.Height * scale)));
        using var small = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(small))
        {
            canvas.Clear(SKColors.Transparent);
            using var source = SKImage.FromBitmap(picture);
            canvas.DrawImage(source, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        using var drawn = SKImage.FromBitmap(small);
        using var encoded = drawn.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    /// <summary>An SVG by its name or its first characters: it is text, so the picture decoder says only that it knows no such file.</summary>
    private static bool IsSvg(byte[] image, string name) =>
        Path.GetExtension(name).ToLowerInvariant() is ".svg" or ".svgz"
        || System.Text.Encoding.UTF8.GetString(image, 0, Math.Min(image.Length, 1024)) is var start && start.TrimStart('﻿', ' ', '\r', '\n', '\t').StartsWith('<') && start.Contains("<svg", StringComparison.OrdinalIgnoreCase);
}
