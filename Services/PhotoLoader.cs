using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Olympus_2.Data;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>
/// Loads a stored photo decoded to a limited width and keeps the most recently used bitmaps. The file is decoded to raw
/// pixels on a pool thread (at most <see cref="MaxConcurrentDecodes"/> at once) and the bitmap is created on the UI thread,
/// so a page full of photos opens without waiting for them. Cached bitmaps are never disposed: one may still be on screen.
/// A photo that does not decode is remembered (by path, file time and size), so it is not decoded again until it changes.
/// </summary>
public static class PhotoLoader
{
    /// <summary>Bitmaps kept: enough for a full site picker (about 130 sites) with room for the site and unit photos.</summary>
    internal const int MaxEntries = 128;

    /// <summary>Photos decoded at the same time; the rest wait (or are dropped when their request is cancelled).</summary>
    internal const int MaxConcurrentDecodes = 2;

    /// <summary>Pixel bytes kept (width x height x 4 per bitmap), alongside <see cref="MaxEntries"/>.</summary>
    internal const long MaxBytes = 160L * 1024 * 1024;

    /// <summary>The byte limit in force (<see cref="MaxBytes"/>); tests lower it.</summary>
    internal static long ByteBudget = MaxBytes;

    private static long _bytes;

    /// <summary>Pixel bytes held by the cache now.</summary>
    internal static long CachedBytes { get { lock (Gate) return _bytes; } }

    private static long BytesOf(Bitmap bitmap) => (long)bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4;

    private static readonly SemaphoreSlim Slots = new(MaxConcurrentDecodes);

    /// <summary>Test seam: called with the path on the decoding thread, just before a photo is decoded.</summary>
    internal static Action<string>? DecodeObserver;

    /// <summary>A decoded photo: BGRA, premultiplied pixels.</summary>
    private sealed record Decoded(byte[] Pixels, int Width, int Height);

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

    /// <summary>
    /// The bitmap for a stored photo path, at most <paramref name="width"/> pixels wide, or null when missing, undecodable or
    /// <paramref name="cancel"/>led. A cached photo comes back at once; otherwise the caller gets the bitmap on its own thread
    /// (the UI thread) after the decode. A cancelled request that has not started decoding costs nothing.
    /// </summary>
    public static async Task<Bitmap?> LoadAsync(string? storedPath, int width, CancellationToken cancel = default)
    {
        // Same resolution as ImageService.TryLoad: only a file under Assets.
        var path = GlobalConfig.ResolveAssetFileIn(storedPath, GlobalConfig.assetsRoot);
        if (path is null || cancel.IsCancellationRequested)
            return null;

        Key key;
        try
        {
            var info = new FileInfo(path);
            key = new Key(path, info.LastWriteTimeUtc, info.Length, width);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn($"Could not load photo {path}: {e.Message}");
            return null;
        }

        if (TryGetCached(key) is { } cached)
            return cached;
        if (HasFailed(key))
            return null;   // this version of the file did not decode: not decoded (or logged) again

        Interlocked.Increment(ref _inFlight);
        try { return await LoadUncachedAsync(key, path, width, cancel); }
        finally { Interlocked.Decrement(ref _inFlight); }
    }

    private static int _inFlight;

    /// <summary>
    /// The bitmap already cached for the stored photo path as the file is on disk now (its time and size), at this
    /// <paramref name="width"/>; null when not decoded yet, changed since, missing or undecodable. Decodes nothing: it only
    /// reads the file's time and size, so a card can be built with its photo at once, on the UI thread.
    /// </summary>
    public static Bitmap? TryGetCached(string? storedPath, int width)
    {
        var path = GlobalConfig.ResolveAssetFileIn(storedPath, GlobalConfig.assetsRoot);
        if (path is null)
            return null;
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? TryGetCached(new Key(path, info.LastWriteTimeUtc, info.Length, width)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;   // LoadAsync reports it
        }
    }

    /// <summary>Photos (path, file time and size, width) that did not decode; forgotten when it reaches <see cref="MaxEntries"/>.</summary>
    private static readonly HashSet<Key> Failed = new(new KeyComparer());

    private static bool HasFailed(Key key)
    {
        lock (Gate) return Failed.Contains(key);
    }

    private static void MarkFailed(Key key)
    {
        lock (Gate)
        {
            if (Failed.Count >= MaxEntries) Failed.Clear();
            Failed.Add(key);
        }
    }

    /// <summary>Requests that are waiting for a decode slot, decoding, or about to create their bitmap (for the baselines and tests: idle when 0).</summary>
    internal static int InFlight => Volatile.Read(ref _inFlight);

    private static async Task<Bitmap?> LoadUncachedAsync(Key key, string path, int width, CancellationToken cancel)
    {
        Decoded? decoded;
        try
        {
            // The slot wait, the decode and the release all run on the pool: a busy UI thread must not stall the queue.
            decoded = await Task.Run<Decoded?>(async () =>
            {
                await Slots.WaitAsync(cancel).ConfigureAwait(false);
                try
                {
                    if (cancel.IsCancellationRequested) return null;
                    var result = Decode(path, width);
                    if (result is null) MarkFailed(key);
                    return result;
                }
                finally { Slots.Release(); }
            }, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return null;   // cancelled while waiting for a slot: nothing was decoded
        }

        if (decoded is null)
            return null;

        try
        {
            // Back on the UI thread (the awaiting caller's context) only for the bitmap and the cache.
            var bitmap = Dispatcher.UIThread.CheckAccess()
                ? CreateBitmap(decoded)
                : await Dispatcher.UIThread.InvokeAsync(() => CreateBitmap(decoded));
            var stored = Store(key, bitmap);   // a decode that finished after its request was cancelled is still kept: the work is done
            return cancel.IsCancellationRequested ? null : stored;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn($"Could not load photo {path}: {e.Message}");
            return null;
        }
    }

    /// <summary>Empties the cache.</summary>
    public static void Clear()
    {
        lock (Gate)
        {
            Map.Clear();
            Order.Clear();
            Failed.Clear();
            _bytes = 0;
        }
    }

    private static Bitmap? TryGetCached(Key key)
    {
        lock (Gate)
        {
            if (!Map.TryGetValue(key, out var hit))
                return null;
            Order.Remove(hit);
            Order.AddFirst(hit);
            return hit.Value.Bitmap;
        }
    }

    /// <summary>Caches the bitmap; when another caller cached the same photo first, theirs is returned and ours released.</summary>
    private static Bitmap Store(Key key, Bitmap bitmap)
    {
        lock (Gate)
        {
            if (Map.TryGetValue(key, out var raced))
            {
                bitmap.Dispose();
                return raced.Value.Bitmap;
            }

            Map[key] = Order.AddFirst((key, bitmap));
            _bytes += BytesOf(bitmap);
            // Least recent first, until both limits hold (the photo just stored always stays).
            while (Order.Count > 1 && (Order.Count > MaxEntries || _bytes > ByteBudget))
            {
                var last = Order.Last!;
                Order.RemoveLast();
                Map.Remove(last.Value.Key);
                _bytes -= BytesOf(last.Value.Bitmap);
            }
        }
        return bitmap;
    }

    /// <summary>Decodes the photo to BGRA pixels no wider than <paramref name="width"/> (never enlarged); null when it cannot be decoded. Runs on a pool thread.</summary>
    private static Decoded? Decode(string path, int width)
    {
        try
        {
            DecodeObserver?.Invoke(path);
            using var codec = SKCodec.Create(path);
            if (codec is null)
                return null;

            var source = codec.Info;
            if (source.Width <= 0 || source.Height <= 0)
                return null;

            var targetWidth = Math.Min(source.Width, width);
            var targetHeight = Math.Max(1, (int)Math.Round((double)source.Height * targetWidth / source.Width));

            // The codec can often decode a JPEG at 1/2, 1/4 or 1/8 size directly; it never returns less than asked for.
            var scaled = codec.GetScaledDimensions((float)targetWidth / source.Width);
            var decodeInfo = new SKImageInfo(scaled.Width, scaled.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var full = new SKBitmap(decodeInfo);
            var result = codec.GetPixels(decodeInfo, full.GetPixels());
            if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                return null;

            if (scaled.Width == targetWidth && scaled.Height == targetHeight)
                return new Decoded(full.GetPixelSpan().ToArray(), targetWidth, targetHeight);

            using var resized = full.Resize(new SKImageInfo(targetWidth, targetHeight, SKColorType.Bgra8888, SKAlphaType.Premul),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            return resized is null ? null : new Decoded(resized.GetPixelSpan().ToArray(), targetWidth, targetHeight);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn($"Could not load photo {path}: {e.Message}");
            return null;
        }
    }

    /// <summary>Makes the bitmap from decoded pixels (the copy into the bitmap is the only work left for the UI thread).</summary>
    private static Bitmap CreateBitmap(Decoded decoded)
    {
        var handle = GCHandle.Alloc(decoded.Pixels, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, handle.AddrOfPinnedObject(),
                new PixelSize(decoded.Width, decoded.Height), new Vector(96, 96), decoded.Width * 4);
        }
        finally { handle.Free(); }
    }
}
