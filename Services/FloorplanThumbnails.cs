using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Media.Imaging;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// The Shielding design summary's floor plan (SHD-05): decoded off the UI thread at the summary's width, never the full image, and
/// kept for the next time the design is selected (until the file changes). Thread-safe; never throws.
/// </summary>
public static class FloorplanThumbnails
{
    /// <summary>The decoded width: the summary pane at its widest, so the image stays sharp.</summary>
    public const int Width = 900;

    private const int Capacity = 32;
    private static readonly object Gate = new();
    private static readonly Dictionary<string, (DateTime Written, Bitmap Image)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<string> Order = new();

    /// <summary>The stored floor plan, decoded to <see cref="Width"/> pixels wide at most; null when there is none or it cannot be read.</summary>
    public static Bitmap? Get(string? storedPath)
    {
        var path = GlobalConfig.ResolveAssetFileIn(storedPath, GlobalConfig.assetsRoot);
        if (path is null) return null;

        try
        {
            var written = File.GetLastWriteTimeUtc(path);
            lock (Gate)
            {
                if (Cache.TryGetValue(path, out var hit) && hit.Written == written) return hit.Image;
            }

            Bitmap image;
            using (var stream = File.OpenRead(path))
                image = Bitmap.DecodeToWidth(stream, Width, BitmapInterpolationMode.MediumQuality);
            if (image.PixelSize.Width < Width)
            {
                // Smaller than the pane: keep the image as it is rather than scaled up.
                image.Dispose();
                using var stream = File.OpenRead(path);
                image = new Bitmap(stream);
            }

            lock (Gate)
            {
                Cache[path] = (written, image);
                Order.Remove(path);
                Order.AddFirst(path);
                while (Order.Count > Capacity)
                {
                    Cache.Remove(Order.Last!.Value);
                    Order.RemoveLast();
                }
            }

            return image;
        }
        catch (Exception e)
        {
            LogService.Error($"Could not load the floor plan '{path}'", e);
            return null;
        }
    }
}
