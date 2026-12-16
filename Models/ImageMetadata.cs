using System.Collections.Generic;

namespace Olympus_2.Models;

/// <summary>Takes the camera data (EXIF, with its GPS position and time) out of a JPEG, so a photo kept in a record shows only the picture (Q42).</summary>
public static class ImageMetadata
{
    /// <summary>The JPEG without its APP1 segments (EXIF and XMP). Any other file, and a JPEG that does not parse, is returned as it came.</summary>
    public static byte[] StripJpegMetadata(byte[] data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8) return data;
        var output = new List<byte>(data.Length) { 0xFF, 0xD8 };
        var i = 2;
        while (i + 3 < data.Length)
        {
            if (data[i] != 0xFF) return data;                          // not at a marker: leave the file alone
            var marker = data[i + 1];
            if (marker == 0xDA) { for (; i < data.Length; i++) output.Add(data[i]); return [.. output]; }   // the picture data follows; copy it all
            if (marker == 0xFF) { i++; continue; }                     // fill byte
            var length = (data[i + 2] << 8) | data[i + 3];
            if (length < 2 || i + 2 + length > data.Length) return data;
            if (marker != 0xE1)                                        // APP1 goes
                for (var k = 0; k < length + 2; k++) output.Add(data[i + k]);
            i += 2 + length;
        }

        return data;
    }
}
