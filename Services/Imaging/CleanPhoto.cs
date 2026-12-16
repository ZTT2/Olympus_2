using System;
using System.IO;
using SkiaSharp;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// A photo kept with a record that may be seen by others (Q42, a lead item's check): decoded and drawn again as a new JPEG, upright (its rotation applied) and without any metadata
/// of the original (camera, place, time). Any picture that Skia reads goes through this (JPEG, PNG, WebP, TIFF); a picture it can not decode is refused with a message, a HEIC
/// photo with a message that says how to get a JPEG. The same decode block as the receipt photo and the phone photo (<see cref="PhonePhoto.Decode"/>).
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
    public static (byte[] Jpeg, string FileName) Make(byte[] image, string fileName)
    {
        if (image.LongLength > MostBytes) throw new ArgumentException($"{fileName} is over 60 MB.");
        try
        {
            using (var data = SKData.CreateCopy(image))
            using (var codec = SKCodec.Create(data))
                if (codec is null || (long)codec.Info.Width * codec.Info.Height > MostPixels) throw new ArgumentException(Problem(fileName));
            using var upright = PhonePhoto.Decode(image) ?? throw new ArgumentException(Problem(fileName));
            using var scaled = new SKBitmap(new SKImageInfo(upright.Width, upright.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
            using (var canvas = new SKCanvas(scaled))
            {
                canvas.Clear(SKColors.White);
                canvas.DrawBitmap(upright, 0, 0);
            }

            using var picture = SKImage.FromBitmap(scaled);
            foreach (var quality in (int[])[88, 75, 60, 45])
            {
                using var encoded = picture.Encode(SKEncodedImageFormat.Jpeg, quality);
                var jpeg = encoded.ToArray();
                if (jpeg.LongLength <= KeepBytes) return (jpeg, Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]) + ".jpg");
            }
        }
        catch (Exception ex) when (ex is ArgumentException) { throw; }
        catch (Exception ex) when (ex is InvalidOperationException or OutOfMemoryException or IOException) { throw new ArgumentException(Problem(fileName), ex); }

        throw new ArgumentException($"{fileName} is too large to keep, even as a smaller JPEG.");
    }
}
