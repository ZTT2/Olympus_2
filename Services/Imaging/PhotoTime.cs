using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// When a photo was taken, read from the camera's own note in the file (EXIF) before the file is written anew without it (Q19). JPEG,
/// PNG, WebP and HEIC all carry the same TIFF block; only its start differs. Read-only and bounded: a damaged block is "no time".
/// </summary>
public static class PhotoTime
{
    private const ushort DateTimeTag = 0x0132, ExifTag = 0x8769, TakenTag = 0x9003, DigitizedTag = 0x9004, TakenOffsetTag = 0x9011;

    /// <summary>The photo's time on this computer's clock, or null when the file does not say. A camera that also noted its time zone is converted.</summary>
    public static DateTime? Read(ReadOnlySpan<byte> file)
    {
        for (var from = 0; from < file.Length;)
        {
            var found = IndexOfBlock(file[from..], out var tiffAt);
            if (found < 0) return null;
            if (ReadTiff(file[(from + tiffAt)..]) is { } taken) return taken;
            from += found + 4;
        }
        return null;
    }

    /// <summary>The next "Exif\0\0" (JPEG, HEIC), "eXIf" (PNG) or "EXIF" + size (WebP) followed by a TIFF header; -1 for none.</summary>
    private static int IndexOfBlock(ReadOnlySpan<byte> bytes, out int tiffAt)
    {
        tiffAt = 0;
        for (var at = 0; at + 12 < bytes.Length; at++)
        {
            var step = bytes[(at + 1)..].IndexOfAny((byte)'x', (byte)'X');   // the second letter of each spelling
            if (step < 0) return -1;
            at += step;
            if (at + 12 >= bytes.Length) return -1;
            var name = bytes.Slice(at, 4);
            if (!name.SequenceEqual("Exif"u8) && !name.SequenceEqual("eXIf"u8) && !name.SequenceEqual("EXIF"u8)) continue;
            foreach (var skip in (ReadOnlySpan<int>)[4, 6, 8, 14])
                if (at + skip + 8 <= bytes.Length && IsTiff(bytes[(at + skip)..]))
                {
                    tiffAt = at + skip;
                    return at;
                }
        }
        return -1;
    }

    private static bool IsTiff(ReadOnlySpan<byte> b) => b.StartsWith("II*\0"u8) || b.StartsWith("MM\0*"u8);

    private static DateTime? ReadTiff(ReadOnlySpan<byte> tiff)
    {
        var little = tiff[0] == 'I';
        var first = Int(tiff, 4, little);
        var general = Parse(Text(tiff, first, DateTimeTag, little));
        if (Entry(tiff, first, ExifTag, little) is not { } pointer) return general;
        var exif = Int(tiff, pointer + 8, little);
        var taken = Parse(Text(tiff, exif, TakenTag, little)) ?? Parse(Text(tiff, exif, DigitizedTag, little)) ?? general;
        if (taken is not { } time) return null;
        var zone = Text(tiff, exif, TakenOffsetTag, little)?.Trim();
        return zone is { Length: 6 } && TimeSpan.TryParse(zone.TrimStart('+'), CultureInfo.InvariantCulture, out var offset) && offset.Duration() <= TimeSpan.FromHours(14)
            ? new DateTimeOffset(time, offset).LocalDateTime
            : time;
    }

    private static DateTime? Parse(string? text) =>
        DateTime.TryParseExact(text?.Trim(), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : null;

    /// <summary>The offset of the directory entry of <paramref name="tag"/>, or null.</summary>
    private static int? Entry(ReadOnlySpan<byte> tiff, int directory, ushort tag, bool little)
    {
        if (directory < 8 || directory > tiff.Length - 2) return null;
        var count = Short(tiff, directory, little);
        for (var i = 0; i < count; i++)
        {
            var at = directory + 2 + i * 12;
            if (at > tiff.Length - 12) return null;
            if (Short(tiff, at, little) == tag) return at;
        }
        return null;
    }

    private static string? Text(ReadOnlySpan<byte> tiff, int directory, ushort tag, bool little)
    {
        if (Entry(tiff, directory, tag, little) is not { } at || Short(tiff, at + 2, little) != 2) return null;
        var length = Int(tiff, at + 4, little);
        var start = length <= 4 ? at + 8 : Int(tiff, at + 8, little);
        if (length is < 1 or > 64 || start < 0 || start > tiff.Length - length) return null;
        return Encoding.ASCII.GetString(tiff.Slice(start, length)).TrimEnd('\0');
    }

    private static ushort Short(ReadOnlySpan<byte> b, int at, bool little) =>
        little ? BinaryPrimitives.ReadUInt16LittleEndian(b[at..]) : BinaryPrimitives.ReadUInt16BigEndian(b[at..]);

    /// <summary>An offset or a count; one that does not fit an int is -1 (and so refused).</summary>
    private static int Int(ReadOnlySpan<byte> b, int at, bool little)
    {
        var value = little ? BinaryPrimitives.ReadUInt32LittleEndian(b[at..]) : BinaryPrimitives.ReadUInt32BigEndian(b[at..]);
        return value > int.MaxValue ? -1 : (int)value;
    }
}
