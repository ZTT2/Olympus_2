using System.Buffers.Binary;
using System.Text;

namespace Olympus.Sync.Contracts;

/// <summary>
/// What the picture of a site group may be, the same for the app and the sync service: one PNG of at most <see cref="MaxSide"/> × <see cref="MaxSide"/>
/// pixels and <see cref="MaxBytes"/>, with nothing in the file but the picture (no text, no profile, no EXIF, no second frame, nothing after its end).
/// Only the structure is read, so the check never decodes a file.
/// </summary>
public static class SiteGroupImageRules
{
    public const string Table = "SiteGroupImages", GroupColumn = "HealthSystemID", ImageColumn = "Image", DateColumn = "ModifiedDate", ByColumn = "ModifiedBy";

    public const int MaxSide = 256;
    public const int MaxBytes = 100 * 1024;

    /// <summary>The longest <see cref="ByColumn"/> and <see cref="DateColumn"/>.</summary>
    public const int MaxText = 200;

    private const int ChunkFrame = 12;   // length, type and checksum

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Why the bytes can't be the picture of a site group, or null.</summary>
    public static string? Problem(ReadOnlySpan<byte> png)
    {
        if (png.Length > MaxBytes) return "The picture is too large.";
        if (png.Length < Signature.Length || !png[..Signature.Length].SequenceEqual(Signature)) return "The picture is not a PNG.";
        const string Unreadable = "The picture can't be read.";
        var at = Signature.Length;
        var (first, pixels, closed) = (true, false, false);
        while (at + ChunkFrame <= png.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(png[at..]);
            if (length > (uint)(png.Length - at - ChunkFrame)) return Unreadable;
            var type = Encoding.ASCII.GetString(png.Slice(at + 4, 4));
            var data = png.Slice(at + 8, (int)length);
            if (first != (type == "IHDR")) return Unreadable;   // the header is the first chunk and comes once
            switch (type)
            {
                case "IHDR":
                    if (length != 13) return Unreadable;
                    var (width, height) = (BinaryPrimitives.ReadUInt32BigEndian(data), BinaryPrimitives.ReadUInt32BigEndian(data[4..]));
                    if (width is 0 or > MaxSide || height is 0 or > MaxSide) return $"The picture is not {MaxSide} × {MaxSide} pixels or smaller.";
                    if (!IsKnownFormat(data[8], data[9]) || data[10] != 0 || data[11] != 0 || data[12] > 1) return Unreadable;
                    break;
                case "IDAT":
                    if (closed) return Unreadable;   // the pixels are in one run
                    pixels |= length > 0;
                    break;
                case "IEND":
                    return length == 0 && pixels && at + ChunkFrame == png.Length ? null : "The picture's file holds more than the picture.";
                case "PLTE" or "tRNS" or "sBIT" or "sRGB" or "gAMA" or "cHRM" when length <= 768:
                    break;
                default:
                    return "The picture's file holds more than the picture.";
            }

            closed = pixels && type != "IDAT";
            first = false;
            at += ChunkFrame + (int)length;
        }

        return Unreadable;
    }

    private static bool IsKnownFormat(byte depth, byte colour) => colour switch
    {
        0 => depth is 1 or 2 or 4 or 8 or 16,
        3 => depth is 1 or 2 or 4 or 8,
        2 or 4 or 6 => depth is 8 or 16,
        _ => false
    };
}
