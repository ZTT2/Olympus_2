using System;
using System.IO;
using System.Runtime.InteropServices;
using Olympus_2.Models.FloorMaps;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>
/// Reads and writes floor map drawings: a picture file or one page of a PDF (rendered as the shielding import does,
/// <see cref="PdfDrawingImporter"/>) to <see cref="MapBitmap"/> pixels, and pixels to a PNG.
/// </summary>
public static class FloorMapFiles
{
    /// <summary>The picture types a floor map can be made from (a PDF is rendered first).</summary>
    public static readonly string[] PictureExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };

    public static bool IsPdf(string path) => string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);

    public static bool IsPicture(string path) =>
        Array.Exists(PictureExtensions, e => string.Equals(e, Path.GetExtension(path), StringComparison.OrdinalIgnoreCase));

    /// <summary>A picture file's pixels; null when it is not a picture that can be read.</summary>
    public static MapBitmap? Read(string path)
    {
        try
        {
            using var decoded = SKBitmap.Decode(path);
            return decoded is null ? null : FromSkia(decoded);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LogService.Warn($"The floor map drawing '{path}' could not be read", e);
            return null;
        }
    }

    /// <summary>The pixels of an encoded picture (a PNG or JPEG in memory); null when unreadable.</summary>
    public static MapBitmap? Read(byte[] encoded)
    {
        using var decoded = SKBitmap.Decode(encoded);
        return decoded is null ? null : FromSkia(decoded);
    }

    private static MapBitmap FromSkia(SKBitmap source)
    {
        using var bgra = new SKBitmap(new SKImageInfo(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        using (var canvas = new SKCanvas(bgra))
        {
            canvas.Clear(SKColors.White);   // transparent parts of a PNG show as paper
            canvas.DrawBitmap(source, 0, 0);
        }

        var pixels = new byte[source.Width * source.Height * 4];
        Marshal.Copy(bgra.GetPixels(), pixels, 0, pixels.Length);
        return new MapBitmap(pixels, source.Width, source.Height);
    }

    /// <summary>The pixels as a PNG file's bytes.</summary>
    public static byte[] Png(MapBitmap image)
    {
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var handle = GCHandle.Alloc(image.Bgra, GCHandleType.Pinned);
        try
        {
            using var pixmap = new SKPixmap(info, handle.AddrOfPinnedObject(), image.Width * 4);
            using var data = pixmap.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("The picture could not be saved as a PNG.");
            return data.ToArray();
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>The number of pages of a PDF drawing.</summary>
    public static int PdfPages(string path) => PdfDrawingImporter.PageCount(File.ReadAllBytes(path));

    /// <summary>
    /// The file to store for a new floor map and its size: a picture as it is, a PDF page rendered to a PNG in the temporary
    /// folder (the caller deletes it after <see cref="FloorMapManager.Add"/>). Throws <see cref="ArgumentException"/> with a
    /// sentence for the user when the file can't be used.
    /// </summary>
    public static (string File, int Width, int Height, bool Temporary) Prepare(string path, int pdfPage = 1)
    {
        if (IsPdf(path))
        {
            var bytes = File.ReadAllBytes(path);
            int pages;
            try
            {
                pages = PdfDrawingImporter.PageCount(bytes);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                LogService.Warn($"The PDF '{path}' could not be opened", e);
                throw new ArgumentException("That PDF could not be opened. Check it isn't password-protected or damaged.");
            }

            if (pdfPage < 1 || pdfPage > pages) throw new ArgumentException($"The PDF has {pages} page{(pages == 1 ? "" : "s")}. Choose a page from 1 to {pages}.");
            var page = PdfDrawingImporter.RenderPage(bytes, pdfPage - 1);
            var png = Path.Combine(Path.GetTempPath(), $"olympus-floor-{Guid.NewGuid():N}.png");
            File.WriteAllBytes(png, Png(new MapBitmap(page.Bgra, page.Width, page.Height)));
            return (png, page.Width, page.Height, true);
        }

        if (!IsPicture(path)) throw new ArgumentException("Choose a picture (PNG, JPEG, BMP, GIF or WebP) or a PDF drawing.");
        using var codec = SKCodec.Create(path) ?? throw new ArgumentException("That picture could not be read.");
        return (path, codec.Info.Width, codec.Info.Height, false);
    }
}
