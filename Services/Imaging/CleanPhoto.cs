using System;
using System.IO;
using SkiaSharp;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// A photo kept with a record that may be seen by others (Q42, a lead item's check): decoded and drawn again as a new JPEG, upright (its rotation applied) and without any metadata
/// of the original (camera, place, time). Any picture that Skia reads goes through this (JPEG, PNG, WebP, TIFF); a picture it can not decode is refused with a message, a HEIC
/// photo with a message that says how to get a JPEG. The receipt photo (<see cref="ReceiptPhoto"/>) is made here too; the decode block is the phone photo's (<see cref="PhonePhoto.Decode"/>).
/// </summary>
public static class CleanPhoto
{
    /// <summary>The longest side kept, in pixels.</summary>
    public const int MaxSide = 2048;

    /// <summary>A picture with more pixels than this is not opened: it would fill the memory.</summary>
    private const long MostPixels = 120_000_000;

    /// <summary>The largest file that is read.</summary>
    public const long MostBytes = 60L * 1024 * 1024;

    /// <summary>The largest picture that is kept (the sync limit of one file).</summary>
    public const long KeepBytes = 9L * 1024 * 1024;

    public static string Problem(string fileName) => $"{fileName} can not be read as a picture. " +
        (IsHeic(fileName) ? "Olympus does not open HEIC photos: on the phone choose \"Most compatible\" in the camera settings, or share the photo as a JPEG." : "Use a JPEG or PNG file.");

    private static bool IsHeic(string fileName) => Path.GetExtension(fileName).Equals(".heic", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(fileName).Equals(".heif", StringComparison.OrdinalIgnoreCase);

    /// <summary>The JPEG for <paramref name="image"/> and its file name with the new type; throws <see cref="ArgumentException"/> with a message for the person when it can not be made.</summary>
    public static (byte[] Jpeg, string FileName) Make(byte[] image, string fileName) => Make(image, fileName, MaxSide, KeepBytes, 88, 75, 60, 45);

    /// <summary>The same with the longest side, the largest file and the JPEG qualities to try in turn (also for <see cref="ReceiptPhoto"/>).</summary>
    internal static (byte[] Jpeg, string FileName) Make(byte[] image, string fileName, int maxSide, long keepBytes, params int[] qualities)
    {
        if (image.LongLength > MostBytes) throw new ArgumentException($"{fileName} is over 60 MB.");
        try
        {
            using (var data = SKData.CreateCopy(image))
            using (var codec = SKCodec.Create(data))
                if (codec is null || (long)codec.Info.Width * codec.Info.Height > MostPixels) throw new ArgumentException(Problem(fileName));
            using var upright = PhonePhoto.Decode(image) ?? throw new ArgumentException(Problem(fileName));
            var scale = Math.Min(1.0, (double)maxSide / Math.Max(upright.Width, upright.Height));
            using var scaled = new SKBitmap(new SKImageInfo(Math.Max(1, (int)Math.Round(upright.Width * scale)), Math.Max(1, (int)Math.Round(upright.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Opaque));
            using (var canvas = new SKCanvas(scaled))
            {
                canvas.Clear(SKColors.White);
                using var whole = SKImage.FromBitmap(upright);
                canvas.DrawImage(whole, new SKRect(0, 0, scaled.Width, scaled.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }

            using var picture = SKImage.FromBitmap(scaled);
            foreach (var quality in qualities)
            {
                using var encoded = picture.Encode(SKEncodedImageFormat.Jpeg, quality);
                var jpeg = encoded.ToArray();
                if (jpeg.LongLength <= keepBytes) return (jpeg, Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]) + ".jpg");
            }
        }
        catch (Exception ex) when (ex is ArgumentException) { throw; }
        catch (Exception ex) when (ex is InvalidOperationException or OutOfMemoryException or IOException) { throw new ArgumentException(Problem(fileName), ex); }

        throw new ArgumentException($"{fileName} is too large to keep, even as a smaller JPEG.");
    }
}
