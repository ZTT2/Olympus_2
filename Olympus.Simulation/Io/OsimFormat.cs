using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Io;

/// <summary>
/// The .osim container for noise-free simulated projections (a sinogram of floats plus a metadata JSON).
/// Layout, all integers little-endian:
/// <code>
///   0  8 bytes  magic  89 'O' 'S' 'I' 'M' 0D 0A 1A   (a non-text first byte, then a line-ending check)
///   8  u16      format version (currently 1)
///  10  u16      reserved, 0
///  12  u32      metadata length, bytes (UTF-8 JSON)
///  16  u32      views (projections)
///  20  u32      detector rows
///  24  u32      detector channels (columns)
///  28  u64      payload length, bytes (= views x rows x channels x 4)
///  36  u32      CRC-32 of the metadata bytes
///  40  u32      CRC-32 of header bytes 0..39
///  44  metadata JSON, then the payload: float32 line integrals (dimensionless, -ln(I/I0)),
///      detector row, then view, then channel (channel fastest): index = (row x views + view) x channels + channel,
///      the same order as <see cref="Sinogram"/>, so no transposition is needed either way.
/// </code>
/// </summary>
public static class OsimFormat
{
    /// <summary>File signature (PNG-style: high-bit byte, name, CR LF, Ctrl-Z) so text-mode damage is caught.</summary>
    public static readonly byte[] Magic = { 0x89, (byte)'O', (byte)'S', (byte)'I', (byte)'M', 0x0D, 0x0A, 0x1A };

    /// <summary>The version this code writes; a file with a higher version is refused.</summary>
    public const ushort CurrentVersion = 1;

    /// <summary>Header size, bytes.</summary>
    public const int HeaderSize = 44;

    /// <summary>Most views accepted (a very long helical scan is far below this).</summary>
    public const int MaxViews = 200_000;

    /// <summary>Most detector rows accepted (wide-cone CT detectors have a few hundred).</summary>
    public const int MaxRows = 4_096;

    /// <summary>Most detector channels accepted per row (clinical CT detectors have under 1 000).</summary>
    public const int MaxChannels = 16_384;

    /// <summary>Largest payload accepted, bytes (2 GiB): bounds every allocation made from header values.</summary>
    public const long MaxPayloadBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>Largest metadata JSON accepted, bytes.</summary>
    public const int MaxMetadataBytes = 16 * 1024 * 1024;

    /// <summary>Bytes per sample (float32).</summary>
    public const int SampleBytes = sizeof(float);

    /// <summary>Payload size for the given dimensions, or throws <see cref="OsimFormatException"/> when a dimension is out of range or the size exceeds the cap.</summary>
    public static long PayloadBytes(long views, long rows, long channels)
    {
        if (views < 1 || views > MaxViews) throw new OsimFormatException($"View count {views} is outside 1..{MaxViews}.");
        if (rows < 1 || rows > MaxRows) throw new OsimFormatException($"Detector row count {rows} is outside 1..{MaxRows}.");
        if (channels < 1 || channels > MaxChannels) throw new OsimFormatException($"Detector channel count {channels} is outside 1..{MaxChannels}.");
        // Each factor is capped, so the product of the three fits in a long (200 000 x 4 096 x 16 384 x 4 < 2^63).
        var bytes = checked(views * rows * channels * SampleBytes);
        if (bytes > MaxPayloadBytes) throw new OsimFormatException($"Payload of {bytes} bytes is larger than the {MaxPayloadBytes}-byte limit.");
        return bytes;
    }

    private static readonly uint[] CrcTable = BuildTable();

    private static uint[] BuildTable()
    {
        const uint polynomial = 0xEDB88320;   // reflected CRC-32 (IEEE 802.3), as used by zip and PNG
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? polynomial ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    /// <summary>CRC-32 (IEEE) of <paramref name="data"/>.</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return ~crc;
    }
}

/// <summary>A .osim file that is damaged, from a newer version or outside the accepted limits; the message says which.</summary>
public sealed class OsimFormatException : Exception
{
    /// <summary>Creates the exception with a message the user can read.</summary>
    public OsimFormatException(string message) : base(message) { }
}

/// <summary>The contents of a .osim file: sinogram line integrals (row, then view, then channel, as <see cref="Physics.Ct.Sinogram"/>) and the metadata JSON.</summary>
public sealed record OsimData(int Views, int Rows, int Channels, string MetadataJson, float[] Sinogram)
{
    /// <summary>The container for <paramref name="sinogram"/> (its values are copied) with <paramref name="metadataJson"/>.</summary>
    public static OsimData FromSinogram(Physics.Ct.Sinogram sinogram, string metadataJson)
    {
        ArgumentNullException.ThrowIfNull(sinogram);
        return new OsimData(sinogram.Views, sinogram.RowZMm.Count, sinogram.Channels, metadataJson, sinogram.Values.ToArray());
    }

    /// <summary>
    /// The sinogram (values copied) for detector rows at isocentre z <paramref name="rowZMm"/> (mm; the header has no positions, so the
    /// caller gives them, typically from the metadata). Throws when the row count or the sample count does not match.
    /// </summary>
    public Physics.Ct.Sinogram ToSinogram(IReadOnlyList<double> rowZMm)
    {
        ArgumentNullException.ThrowIfNull(rowZMm);
        if (rowZMm.Count != Rows) throw new ArgumentException($"{rowZMm.Count} row positions were given for {Rows} detector rows.", nameof(rowZMm));
        var s = new Physics.Ct.Sinogram(rowZMm, Views, Channels);
        if (Sinogram.LongLength != s.Values.LongLength)
            throw new OsimFormatException($"The sinogram has {Sinogram.LongLength} samples but {Views} x {Rows} x {Channels} were declared.");
        Sinogram.AsSpan().CopyTo(s.Values);
        return s;
    }
}
