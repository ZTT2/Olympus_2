using System;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// A DICOM greyscale lookup table (PS3.3 C.11.1 Modality LUT, C.11.2 VOI LUT): an input value at or below
/// <see cref="FirstMapped"/> takes the first entry, one at or past the last mapped value takes the last entry, and
/// every value between takes its own entry. Pure data, so it can be tested without a file.
/// </summary>
public sealed class GreyscaleLut : IEquatable<GreyscaleLut>
{
    /// <summary>Copies <paramref name="data"/>. Throws <see cref="ArgumentException"/> when it is empty or <paramref name="bits"/> is not 1–16.</summary>
    public GreyscaleLut(int firstMapped, int bits, ushort[] data, string? explanation = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0) throw new ArgumentException("A lookup table needs at least one entry.", nameof(data));
        if (bits is < 1 or > 16) throw new ArgumentException($"A lookup table entry has 1–16 bits, not {bits}.", nameof(bits));
        FirstMapped = firstMapped;
        Bits = bits;
        Data = (ushort[])data.Clone();
        Explanation = explanation;
        var max = 0;
        foreach (var v in Data) if (v > max) max = v;
        // Some writers declare 16 bits and use fewer, others the reverse: the larger of the declared range and the data wins.
        OutputMax = Math.Max(max, (1 << bits) - 1);
    }

    /// <summary>The first input value the table maps (the second value of the LUT Descriptor).</summary>
    public int FirstMapped { get; }

    /// <summary>Bits per entry (the third value of the LUT Descriptor).</summary>
    public int Bits { get; }

    /// <summary>The entries. Do not modify.</summary>
    public ushort[] Data { get; }

    /// <summary>The LUT Explanation (0028,3003), shown as the preset name; null when the file gives none.</summary>
    public string? Explanation { get; }

    /// <summary>The largest output value: 2^bits − 1, or the largest entry when the data goes past it.</summary>
    public int OutputMax { get; }

    /// <summary>The last input value with its own entry.</summary>
    public int LastMapped => FirstMapped + Data.Length - 1;

    /// <summary>Equal when the first mapped value, bits and every entry match (each slice of a series reads its own copy).</summary>
    public bool Equals(GreyscaleLut? other) =>
        other is not null && (ReferenceEquals(this, other)
            || (FirstMapped == other.FirstMapped && Bits == other.Bits && Data.AsSpan().SequenceEqual(other.Data)));

    public override bool Equals(object? obj) => Equals(obj as GreyscaleLut);

    public override int GetHashCode() => HashCode.Combine(FirstMapped, Bits, Data.Length, Data[0], Data[^1]);

    /// <summary>The entry for <paramref name="input"/>, clamped to the table's ends.</summary>
    public int Lookup(double input)
    {
        var i = (long)Math.Floor(input) - FirstMapped;
        return Data[i <= 0 ? 0 : i >= Data.Length ? Data.Length - 1 : (int)i];
    }

    /// <summary>The grey level 0–255 for <paramref name="input"/>, the entry scaled from 0–<see cref="OutputMax"/>.</summary>
    public byte MapToByte(double input) => (byte)Math.Round(Lookup(input) * 255.0 / OutputMax);

    /// <summary>
    /// A table from a LUT Descriptor (entries, first mapped value, bits) and its LUT Data, or null when they don't fit
    /// together. An entry count of 0 means 65 536. A first mapped value read as unsigned above 32 767 is taken as signed
    /// when <paramref name="signedInput"/> (the descriptor's VR follows Pixel Representation). Eight-bit entries packed two
    /// to a 16-bit word are unpacked.
    /// </summary>
    public static GreyscaleLut? FromDescriptor(int[]? descriptor, ushort[]? data, bool signedInput, string? explanation = null)
    {
        if (descriptor is not { Length: 3 } || data is not { Length: > 0 }) return null;
        var count = descriptor[0] == 0 ? 65536 : descriptor[0];
        var first = descriptor[1];
        if (signedInput && first > short.MaxValue) first -= 65536;
        var bits = descriptor[2];
        if (bits is < 1 or > 16 || count < 1) return null;
        if (bits <= 8 && data.Length * 2 == count)
        {
            var unpacked = new ushort[count];
            for (var i = 0; i < count; i++) unpacked[i] = (ushort)((data[i / 2] >> (i % 2 == 0 ? 0 : 8)) & 0xFF);
            data = unpacked;
        }
        if (data.Length < count) return null;
        if (data.Length > count) data = data[..count];
        return new GreyscaleLut(first, bits, data, explanation);
    }
}

/// <summary>VOI LUT Function (0028,1056): how a window maps values to grey (PS3.3 C.11.2.1.2–3).</summary>
public enum VoiLutFunction
{
    /// <summary>LINEAR: the DICOM linear function with the half-pixel offsets; the default.</summary>
    Linear,

    /// <summary>LINEAR_EXACT: a straight line from centre − width/2 to centre + width/2, no offsets.</summary>
    LinearExact,

    /// <summary>SIGMOID: an S-curve around the centre whose slope the width sets (mammography, some radiography).</summary>
    Sigmoid,
}

/// <summary>A window from the file's header: its centre, width and explanation (Window Center &amp; Width Explanation).</summary>
public sealed record HeaderWindow(double Centre, double Width, string? Explanation);
