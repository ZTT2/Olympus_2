using System;
using System.Collections.Generic;
using FellowOakDicom;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// The Red, Green and Blue Palette Color Lookup Tables of a PALETTE COLOR image (PS3.3 C.7.6.3.1.5–6): each stored
/// value is an index, its colour the three tables' entries. Plain and segmented tables (discrete and linear segments)
/// are read; 16-bit entries keep their high byte.
/// </summary>
public sealed class PaletteColour
{
    private readonly int _first;
    private readonly uint[] _rgb;

    private PaletteColour(int first, uint[] rgb)
    {
        _first = first;
        _rgb = rgb;
    }

    /// <summary>0xRRGGBB for a stored value; values outside the tables take the first or last entry.</summary>
    public uint Colour(double stored)
    {
        var i = (long)Math.Floor(stored) - _first;
        return _rgb[i <= 0 ? 0 : i >= _rgb.Length ? _rgb.Length - 1 : (int)i];
    }

    /// <summary>The palette of <paramref name="ds"/>, or null (logged) when its tables are missing or don't fit together.</summary>
    public static PaletteColour? Read(DicomDataset ds, bool signedPixels)
    {
        try
        {
            var red = Channel(ds, DicomTag.RedPaletteColorLookupTableDescriptor, DicomTag.RedPaletteColorLookupTableData,
                DicomTag.SegmentedRedPaletteColorLookupTableData, signedPixels);
            var green = Channel(ds, DicomTag.GreenPaletteColorLookupTableDescriptor, DicomTag.GreenPaletteColorLookupTableData,
                DicomTag.SegmentedGreenPaletteColorLookupTableData, signedPixels);
            var blue = Channel(ds, DicomTag.BluePaletteColorLookupTableDescriptor, DicomTag.BluePaletteColorLookupTableData,
                DicomTag.SegmentedBluePaletteColorLookupTableData, signedPixels);
            if (red is null || green is null || blue is null)
            {
                LogService.Warn("A PALETTE COLOR image has no usable palette; it is shown in grey.");
                return null;
            }
            var n = Math.Min(red.Value.Entries.Length, Math.Min(green.Value.Entries.Length, blue.Value.Entries.Length));
            var rgb = new uint[n];
            for (var i = 0; i < n; i++)
                rgb[i] = (uint)(red.Value.Entries[i] << 16 | green.Value.Entries[i] << 8 | blue.Value.Entries[i]);
            return new PaletteColour(red.Value.First, rgb);
        }
        catch (Exception e) when (e is DicomDataException or InvalidCastException or FormatException or ArgumentException)
        {
            LogService.Warn("Could not read the palette of a PALETTE COLOR image; it is shown in grey.", e);
            return null;
        }
    }

    /// <summary>One channel's first mapped value and its entries as bytes, or null when it is missing or doesn't fit its descriptor.</summary>
    private static (int First, byte[] Entries)? Channel(DicomDataset ds, DicomTag descriptorTag, DicomTag dataTag, DicomTag segmentedTag, bool signed)
    {
        if (!ds.Contains(descriptorTag)) return null;
        var d = ds.GetDicomItem<DicomElement>(descriptorTag).ValueRepresentation == DicomVR.SS
            ? Array.ConvertAll(ds.GetValues<short>(descriptorTag), v => (int)(ushort)v)
            : Array.ConvertAll(ds.GetValues<ushort>(descriptorTag), v => (int)v);
        if (d.Length != 3) return null;
        var count = d[0] == 0 ? 65536 : d[0];
        var first = signed && d[1] > short.MaxValue ? d[1] - 65536 : d[1];
        var bits = d[2];

        ushort[] words;
        if (ds.Contains(dataTag)) words = ds.GetValues<ushort>(dataTag);
        else if (ds.Contains(segmentedTag) && Expand(ds.GetValues<ushort>(segmentedTag), count) is { } expanded) words = expanded;
        else return null;

        if (bits <= 8 && words.Length * 2 == count)
        {
            // Eight-bit entries packed two to a word.
            var packed = new byte[count];
            for (var i = 0; i < count; i++) packed[i] = (byte)(words[i / 2] >> (i % 2 == 0 ? 0 : 8));
            return (first, packed);
        }
        if (words.Length < count) return null;
        var entries = new byte[count];
        // Sixteen-bit entries keep their high byte; eight-bit entries one to a word are used as they are, unless a writer put them in the high byte.
        var high = bits > 8 || HasHighByte(words, count);
        for (var i = 0; i < count; i++) entries[i] = (byte)(high ? words[i] >> 8 : words[i] & 0xFF);
        return (first, entries);
    }

    private static bool HasHighByte(ushort[] words, int count)
    {
        for (var i = 0; i < count; i++) if (words[i] > 0xFF) return true;
        return false;
    }

    /// <summary>
    /// The entries a segmented table describes (PS3.3 C.7.9.2): discrete segments (opcode 0) and linear segments
    /// (opcode 1). Null for an indirect segment (opcode 2) or a table that doesn't add up to <paramref name="count"/>.
    /// </summary>
    internal static ushort[]? Expand(ushort[] segments, int count)
    {
        var result = new List<ushort>(count);
        var i = 0;
        while (i + 1 < segments.Length)
        {
            var opcode = segments[i];
            var length = segments[i + 1];
            i += 2;
            switch (opcode)
            {
                case 0:
                    if (i + length > segments.Length) return null;
                    for (var k = 0; k < length; k++) result.Add(segments[i + k]);
                    i += length;
                    break;
                case 1:
                    if (result.Count == 0 || i >= segments.Length) return null;
                    var start = (double)result[^1];
                    var end = (double)segments[i++];
                    for (var k = 1; k <= length; k++) result.Add((ushort)Math.Round(start + (end - start) * k / length));
                    break;
                default:
                    return null;
            }
        }
        return result.Count >= count ? result.GetRange(0, count).ToArray() : null;
    }
}
