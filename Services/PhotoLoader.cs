using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Loads a stored photo decoded to a limited width, off the calling thread, and keeps the
/// most recently used bitmaps. Cached bitmaps are never disposed: one may still be on screen.
/// </summary>
public static class PhotoLoader
{
    private const int MaxEntries = 32;

    private readonly record struct Key(string Path, DateTime LastWriteUtc, int Width);

    private static readonly object Gate = new();
    private static readonly Dictionary<Key, LinkedListNode<(Key Key, Bitmap Bitmap)>> Map = new();
    private static readonly LinkedList<(Key Key, Bitmap Bitmap)> Order = new(); // first = most recent

    /// <summary>The bitmap for a stored photo path, at most <paramref name="width"/> pixels wide, or null when missing or undecodable.</summary>
    public static async Task<Bitmap?> LoadAsync(string? storedPath, int width)
    {
        // Same resolution as ImageService.TryLoad.
        var path = GlobalConfig.ResolveAssetPath(storedPath);
        if (path is null)
            return null;

        return await Run(() => Load(path, width));
    }

    /// <summary>Empties the cache.</summary>
    public static void Clear()
    {
        lock (Gate)
        {
            Map.Clear();
            Order.Clear();
        }
    }

    private static Bitmap? Load(string path, int width)
    {
        try
        {
            var key = new Key(path, File.GetLastWriteTimeUtc(path), width);
            lock (Gate)
            {
                if (Map.TryGetValue(key, out var hit))
                {
                    Order.Remove(hit);
                    Order.AddFirst(hit);
                    return hit.Value.Bitmap;
                }
            }

            Bitmap bitmap;
            using (var stream = File.OpenRead(path))
            {
                using var full = new Bitmap(stream);
                if (full.PixelSize.Width <= width)
                {
                    // Narrower than requested: keep as is, never enlarge.
                    stream.Position = 0;
                    bitmap = new Bitmap(stream);
                }
                else
                {
                    stream.Position = 0;
                    bitmap = Bitmap.DecodeToWidth(stream, width);
                }
            }

            lock (Gate)
            {
                if (Map.TryGetValue(key, out var raced))
                    return raced.Value.Bitmap;
                Map[key] = Order.AddFirst((key, bitmap));
                while (Order.Count > MaxEntries)
                {
                    var last = Order.Last!;
                    Order.RemoveLast();
                    Map.Remove(last.Value.Key);
                }
            }
            return bitmap;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn($"Could not load photo {path}: {e.Message}");
            return null;
        }
    }

    // Runs inline: a width-limited decode with a cache is quick, and Services must not depend on the
    // view models' Loader (architecture.md §2.1). The one place to change if decoding ever needs a pool thread.
    private static Task<T> Run<T>(Func<T> work) => Task.FromResult(work());
}
