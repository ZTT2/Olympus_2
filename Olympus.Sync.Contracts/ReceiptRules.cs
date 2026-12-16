namespace Olympus.Sync.Contracts;

/// <summary>
/// What a receipt photo may be (Q47), the same for the app and the sync service: one JPEG of at most <see cref="MaxBytes"/> with no metadata
/// segment, so the place and the device where it was taken are not in it.
/// </summary>
public static class ReceiptRules
{
    public const int MaxBytes = 1024 * 1024;

    /// <summary>Why the bytes can't be kept as a receipt, or null.</summary>
    public static string? Problem(byte[] jpeg)
    {
        if (jpeg.Length > MaxBytes) return "The receipt photo is too large.";
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return "The receipt is not a JPEG photo.";
        var at = 2;
        while (at + 4 <= jpeg.Length)
        {
            if (jpeg[at] != 0xFF) return "The receipt photo can't be read.";
            var marker = jpeg[at + 1];
            if (marker == 0xFF)   // fill bytes before a marker
            {
                at++;
                continue;
            }

            if (marker == 0xDA) return EndsAtItsEnd(jpeg, at) ? null : "The receipt photo holds more than the picture.";
            // APP1 to APP15 hold Exif, XMP and the like, COM a comment. APP0 is the plain JFIF header.
            if (marker is >= 0xE1 and <= 0xEF or 0xFE) return "The receipt photo still has metadata.";
            var length = (jpeg[at + 2] << 8) | jpeg[at + 3];
            if (length < 2) return "The receipt photo can't be read.";
            at += 2 + length;
        }

        return "The receipt photo can't be read.";
    }

    /// <summary>After the picture starts, only restart and scan markers may come, and the file stops at the end marker.</summary>
    private static bool EndsAtItsEnd(byte[] jpeg, int scan)
    {
        for (var i = scan + 2; i + 1 < jpeg.Length; i++)
        {
            if (jpeg[i] != 0xFF) continue;
            var marker = jpeg[i + 1];
            if (marker == 0xD9) return i + 2 == jpeg.Length;
            if (marker is >= 0xE1 and <= 0xEF or 0xFE) return false;
        }

        return false;
    }
}
