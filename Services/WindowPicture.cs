using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Olympus.Sync.Contracts;

namespace Olympus_2.Services;

/// <summary>A picture of what Olympus shows (never of the rest of the screen), as a PNG for a problem report (Q23). UI thread only.</summary>
public static class WindowPicture
{
    private const double MaxWidth = 1600;

    /// <summary>The picture, at most 1600 wide; null when there is nothing to draw or it is too large to send.</summary>
    public static byte[]? Take(Control? part)
    {
        // The whole window, with its background: a page alone draws its text on nothing.
        var content = part is null ? null : TopLevel.GetTopLevel(part) ?? part;
        if (content is null || content.Bounds.Width < 1 || content.Bounds.Height < 1) return null;
        try
        {
            var scale = Math.Min(1, MaxWidth / content.Bounds.Width);
            var size = new PixelSize((int)Math.Ceiling(content.Bounds.Width * scale), (int)Math.Ceiling(content.Bounds.Height * scale));
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
            bitmap.Render(content);
            using var png = new MemoryStream();
            bitmap.Save(png, new PngBitmapEncoderOptions());
            return png.Length <= ProblemReportRules.MaxPictureBytes ? png.ToArray() : null;
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or IOException or ArgumentException)
        {
            LogService.Warn("Could not take a picture of the window", e);
            return null;
        }
    }
}
