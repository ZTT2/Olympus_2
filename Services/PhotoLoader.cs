using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Olympus_2.Data;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>
/// Loads a stored photo decoded to a limited width (inline, on the calling thread) and keeps the
/// most recently used bitmaps. Cached bitmaps are never disposed: one may still be on screen.
/// </summary>
public static class PhotoLoader
{
    private const int MaxEntries = 32;

    private readonly record struct Key(string Path, DateTime LastWriteUtc, long Length, int Width);

    /// <summary>Compares keys with the path matched without regard to case (Windows paths).</summary>
    private sealed class KeyComparer : IEqualityComparer<Key>
    {
        public bool Equals(Key a, Key b) =>
            a.LastWriteUtc == b.LastWriteUtc && a.Length == b.Length && a.Width == b.Width
            && string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(Key k) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(k.Path), k.LastWriteUtc, k.Length, k.Width);
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<Key, LinkedListNode<(Key Key, Bitmap Bitmap)>> Map = new(new KeyComparer());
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
            var info = new FileInfo(path);
            var key = new Key(path, info.LastWriteTimeUtc, info.Length, width);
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
                // The width comes from the image header, so the photo is decoded once, never at full size first.
                var pixelWidth = HeaderWidth(path);
                stream.Position = 0;
                bitmap = pixelWidth is { } w && w <= width
                    ? new Bitmap(stream)                      // narrower than requested: keep as is, never enlarge
                    : Bitmap.DecodeToWidth(stream, width);
            }

            lock (Gate)
            {
                if (Map.TryGetValue(key, out var raced))
                {
                    // Another caller cached this photo first: use theirs and release ours.
                    bitmap.Dispose();
                    return raced.Value.Bitmap;
                }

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

    /// <summary>The photo's pixel width read from its header, or null when SkiaSharp cannot read it.</summary>
    private static int? HeaderWidth(string path)
    {
        try
        {
            using var codec = SKCodec.Create(path);
            return codec?.Info.Width;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null;
        }
    }

    // Runs inline: a width-limited decode with a cache is quick, and Services must not depend on the
    // view models' Loader (architecture.md §2.1). The one place to change if decoding ever needs a pool thread.
    private static Task<T> Run<T>(Func<T> work) => Task.FromResult(work());
}
