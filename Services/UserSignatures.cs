using System;
using System.IO;
using Olympus_2.Data;
using Olympus_2.Models;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>
/// The handwritten signature picture of each user account, stored as <c>&lt;root&gt;/&lt;UserId&gt;/signature.png</c> (by default under
/// the Personnel assets folder; no database column). A saved picture is normalised: PNG, its near-white background made
/// transparent, its longest side at most <see cref="MaxSide"/> pixels. It is printed only on reports the user has signed.
/// The account may keep its initials too (SET.04: <c>initials.png</c> beside it, <see cref="SignatureKind.Initials"/>).
/// </summary>
public sealed class UserSignatures
{
    /// <summary>The longest side of a stored signature, in pixels.</summary>
    public const int MaxSide = 1000;

    private const string FileName = "signature.png";
    private const string InitialsFileName = "initials.png";

    /// <summary>The path of a user's signature or initials picture (it may not exist).</summary>
    public string PathOf(int userId, SignatureKind kind) => kind == SignatureKind.Initials
        ? Path.Combine(_root, userId.ToString(System.Globalization.CultureInfo.InvariantCulture), InitialsFileName)
        : PathOf(userId);

    /// <summary>The user's signature or initials as PNG bytes, or null when none is stored or it cannot be read.</summary>
    public byte[]? Get(int? userId, SignatureKind kind)
    {
        if (kind == SignatureKind.Full || userId is not { } id) return Get(userId);
        try
        {
            var path = PathOf(id, kind);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"The initials picture of user {id} could not be read.", ex);
            return null;
        }
    }

    /// <summary>Stores a picture as the user's signature or initials, replacing any earlier one.</summary>
    public void Save(int userId, byte[] source, SignatureKind kind)
    {
        if (kind == SignatureKind.Full)
        {
            Save(userId, source);
            return;
        }
        if (_audit is not null) UserManager.EnsureMayChangeSignature(userId);
        var png = Normalise(source);
        var path = PathOf(userId, kind);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, png);
        _audit?.Invoke(userId, false);
    }

    /// <summary>Removes the user's signature or initials picture; nothing happens when there is none.</summary>
    public void Remove(int userId, SignatureKind kind)
    {
        if (kind == SignatureKind.Full)
        {
            Remove(userId);
            return;
        }
        if (_audit is not null) UserManager.EnsureMayChangeSignature(userId);
        var path = PathOf(userId, kind);
        if (!File.Exists(path)) return;
        File.Delete(path);
        _audit?.Invoke(userId, true);
    }

    // Channels at or above this count as the paper the signature was written on.
    private const byte WhiteThreshold = 235;

    private readonly string _root;
    private readonly Action<int, bool>? _audit;

    /// <summary>A store under <paramref name="root"/>; <paramref name="audit"/> (user id, removed) runs after each change.</summary>
    public UserSignatures(string root, Action<int, bool>? audit = null)
    {
        _root = root;
        _audit = audit;
    }

    /// <summary>The store the app uses: the Personnel assets folder, each change audited and allowed only to the owner or an administrator.</summary>
    public static UserSignatures Default => new(GlobalConfig.assetPath_Personnel, UserManager.RecordSignatureChange);

    /// <summary>The path of a user's signature picture (it may not exist).</summary>
    public string PathOf(int userId) => Path.Combine(_root, userId.ToString(System.Globalization.CultureInfo.InvariantCulture), FileName);

    /// <summary>The user's signature picture as PNG bytes, or null when none is stored or it cannot be read.</summary>
    public byte[]? Get(int? userId)
    {
        if (userId is not { } id) return null;
        try
        {
            var path = PathOf(id);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"The signature picture of user {id} could not be read.", ex);
            return null;
        }
    }

    /// <summary>Stores a picture (any format SkiaSharp reads) as the user's signature, replacing any earlier one.</summary>
    public void Save(int userId, byte[] source)
    {
        if (_audit is not null) UserManager.EnsureMayChangeSignature(userId);
        var png = Normalise(source);
        var path = PathOf(userId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, png);
        _audit?.Invoke(userId, false);
    }

    /// <summary>Removes the user's signature picture; nothing happens when there is none.</summary>
    public void Remove(int userId)
    {
        if (_audit is not null) UserManager.EnsureMayChangeSignature(userId);
        var path = PathOf(userId);
        if (!File.Exists(path)) return;
        File.Delete(path);
        _audit?.Invoke(userId, true);
    }

    /// <summary>The picture as PNG with a transparent background, scaled down so its longest side is at most <see cref="MaxSide"/>.</summary>
    public static byte[] Normalise(byte[] source)
    {
        using var decoded = SKBitmap.Decode(source) ?? throw new InvalidOperationException("The picture could not be read.");
        var scale = Math.Min(1.0, (double)MaxSide / Math.Max(decoded.Width, decoded.Height));
        var width = Math.Max(1, (int)Math.Round(decoded.Width * scale));
        var height = Math.Max(1, (int)Math.Round(decoded.Height * scale));
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            using var image = SKImage.FromBitmap(decoded);
            canvas.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        // Paper white becomes transparent, so the signature sits on any background.
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.Red >= WhiteThreshold && c.Green >= WhiteThreshold && c.Blue >= WhiteThreshold)
                    bitmap.SetPixel(x, y, SKColors.Transparent);
            }

        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }
}
