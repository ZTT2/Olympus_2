using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>
/// Keeps step images (and, later, test report template images) as PNG files under an Assets subfolder, e.g.
/// <c>TestSuites/images</c>. An image is stored once, scaled down to at most <c>maxPixels</c> on its long side, and
/// is named by its content so the same picture is never kept twice. The stored path (such as
/// <c>TestSuites/images/&lt;name&gt;.png</c>) is what a walkthrough step or a template block holds.
/// A stored file is never overwritten or edited. Nothing here throws for a missing folder or file.
/// </summary>
public sealed class ContentImageStore
{
    /// <summary>The largest source file <see cref="AddAsync"/> accepts, in bytes (20 MB).</summary>
    public const int MaxSourceBytes = 20 * 1024 * 1024;

    private readonly string subfolder;   // "TestSuites/images": forward slashes, no leading or trailing slash
    private readonly string folder;      // full path of the folder
    private readonly int maxPixels;

    /// <summary>Creates a store for one Assets subfolder.</summary>
    /// <param name="assetSubfolder">The folder under Assets, for example <c>TestSuites/images</c>.</param>
    /// <param name="maxPixels">The longest side an image is scaled down to.</param>
    public ContentImageStore(string assetSubfolder, int maxPixels = 1600)
    {
        var parts = (assetSubfolder ?? string.Empty).Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(p => p == ".." || p == "."))
            throw new ArgumentException("The image folder must be a relative folder under Assets.", nameof(assetSubfolder));
        if (maxPixels < 1) throw new ArgumentOutOfRangeException(nameof(maxPixels));

        subfolder = string.Join('/', parts);
        this.maxPixels = maxPixels;
        folder = Path.GetFullPath(Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(parts).ToArray()));
    }

    /// <summary>Decodes any picture format, scales it down, saves it as PNG and returns its stored path, or null when it cannot be read as an image.</summary>
    public Task<string?> AddAsync(byte[] sourceBytes, CancellationToken ct)
    {
        if (sourceBytes is null || sourceBytes.Length == 0 || sourceBytes.Length > MaxSourceBytes)
            return Task.FromResult<string?>(null);

        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var png = DecodeScaleAndEncode(sourceBytes);
            if (png is null) return null;
            ct.ThrowIfCancellationRequested();
            return Write(png);
        }, ct);
    }

    /// <summary>Saves PNG bytes that are already stored-format (for example from an imported file) and returns the stored path, or null when they are not a PNG.</summary>
    public Task<string?> AddStoredAsync(byte[] pngBytes, CancellationToken ct)
    {
        if (pngBytes is null || pngBytes.Length == 0)
            return Task.FromResult<string?>(null);

        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            if (!IsDecodablePng(pngBytes)) return null;
            ct.ThrowIfCancellationRequested();
            return Write(pngBytes);
        }, ct);
    }

    /// <summary>The full file path of a stored path, or null when the path is empty or does not stay inside the Assets folder.</summary>
    public string? Resolve(string? storedPath)
    {
        if (string.IsNullOrWhiteSpace(storedPath)) return null;
        try
        {
            var normalized = storedPath.Trim().Replace('\\', '/');
            if (Path.IsPathRooted(normalized) || normalized.StartsWith('/') || (normalized.Length > 1 && normalized[1] == ':'))
                return null;
            if (!normalized.StartsWith(subfolder + "/", StringComparison.OrdinalIgnoreCase)) return null;

            var full = Path.GetFullPath(Path.Combine(GlobalConfig.assetsRoot, normalized));
            var prefix = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;   // "..": left the folder
            return File.Exists(full) ? full : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>True when the stored path points at a file that exists.</summary>
    public bool Exists(string? storedPath) => Resolve(storedPath) is not null;

    /// <summary>The bytes of a stored image, or null when the file is missing.</summary>
    public byte[]? ReadBytes(string? storedPath)
    {
        var file = Resolve(storedPath);
        if (file is null) return null;
        try { return File.ReadAllBytes(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Deletes stored images that no step or block refers to and that are older than the given time; returns how many were deleted.
    /// A file that cannot be deleted is left alone and not counted.
    /// </summary>
    /// <param name="referenced">Every stored path still in use (compared without regard to case).</param>
    /// <param name="olderThan">Only files last written before this time are removed (a time of unspecified kind is taken as local).</param>
    public int Sweep(IReadOnlySet<string> referenced, DateTime olderThan)
    {
        if (!Directory.Exists(folder)) return 0;

        var keep = new HashSet<string>(
            (referenced ?? new HashSet<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim().Replace('\\', '/')),
            StringComparer.OrdinalIgnoreCase);
        var limit = olderThan.ToUniversalTime();

        string[] files;
        try { files = Directory.GetFiles(folder, "*.png"); }   // only the pictures this store wrote; a stray file is not ours to delete
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }

        var deleted = 0;
        foreach (var file in files)
        {
            try
            {
                if (keep.Contains(subfolder + "/" + Path.GetFileName(file))) continue;
                if (File.GetLastWriteTimeUtc(file) >= limit) continue;
                File.Delete(file);
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // left in place, not counted
            }
        }
        return deleted;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>True when the bytes are a PNG that decodes completely (a truncated file or another format is refused).</summary>
    private static bool IsDecodablePng(byte[] bytes)
    {
        try
        {
            using var codec = SKCodec.Create(new MemoryStream(bytes, writable: false));
            if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Png) return false;
            using var bitmap = new SKBitmap(codec.Info);
            return codec.GetPixels(codec.Info, bitmap.GetPixels()) == SKCodecResult.Success;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Decodes the picture and turns it as its EXIF orientation says (phone photos carry their rotation only there).</summary>
    private static SKBitmap? DecodeUpright(SKCodec codec)
    {
        var origin = codec.EncodedOrigin;
        var raw = SKBitmap.Decode(codec);
        if (raw is null || origin == SKEncodedOrigin.TopLeft || origin == SKEncodedOrigin.Default) return raw;
        float w = raw.Width, h = raw.Height;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        // dest.x = sx*x + kx*y + tx ; dest.y = ky*x + sy*y + ty
        var m = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
        var turned = new SKBitmap(new SKImageInfo(swap ? raw.Height : raw.Width, swap ? raw.Width : raw.Height, raw.ColorType, raw.AlphaType));
        using (var canvas = new SKCanvas(turned))
        {
            canvas.SetMatrix(m);
            canvas.DrawBitmap(raw, 0, 0);
        }

        raw.Dispose();
        return turned;
    }

    /// <summary>Decodes the picture, scales it down (never up) so its long side is at most the limit, and returns it as PNG bytes; null when it cannot be decoded.</summary>
    private byte[]? DecodeScaleAndEncode(byte[] source)
    {
        try
        {
            using var codec = SKCodec.Create(new MemoryStream(source, writable: false));
            if (codec is null) return null;
            using var decoded = DecodeUpright(codec);
            if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0) return null;

            SKBitmap? resized = null;
            try
            {
                var bitmap = decoded;
                var longSide = Math.Max(decoded.Width, decoded.Height);
                if (longSide > maxPixels)
                {
                    var factor = (double)maxPixels / longSide;
                    var width = Math.Max(1, (int)Math.Round(decoded.Width * factor));
                    var height = Math.Max(1, (int)Math.Round(decoded.Height * factor));
                    resized = decoded.Resize(new SKImageInfo(width, height, decoded.ColorType, decoded.AlphaType),
                        new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                    if (resized is null) return null;
                    bitmap = resized;
                }

                using var image = SKImage.FromBitmap(bitmap);
                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                return data?.ToArray();
            }
            finally
            {
                resized?.Dispose();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Writes the bytes under their content name unless that file already exists; returns the stored path, or null when the file cannot be written.</summary>
    private string? Write(byte[] png)
    {
        var name = Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant()[..32] + ".png";
        var target = Path.Combine(folder, name);
        var stored = subfolder + "/" + name;
        try
        {
            if (File.Exists(target))
            {
                // Re-adding a picture makes it recent again, so the start-up sweep cannot take it before the draft that names it is saved.
                try { File.SetLastWriteTimeUtc(target, DateTime.UtcNow); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                return stored;
            }

            Directory.CreateDirectory(folder);
            var temp = Path.Combine(folder, $"{name}.{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllBytes(temp, png);
                File.Move(temp, target, overwrite: false);
            }
            catch (IOException) when (File.Exists(target))
            {
                // another writer stored the same picture first: same content, nothing to do
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return File.Exists(target) ? stored : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
