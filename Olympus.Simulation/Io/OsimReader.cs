using System.Buffers.Binary;
using System.Text;

namespace Olympus.Simulation.Io;

/// <summary>Reads a .osim container from a stream, refusing a damaged or oversized file before allocating for it.</summary>
public static class OsimReader
{
    private const int ChunkSamples = 16 * 1024;

    /// <summary>Reads one container; throws <see cref="OsimFormatException"/> with a readable message for any problem.</summary>
    public static OsimData Read(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var header = new byte[OsimFormat.HeaderSize];
        if (!TryFill(input, header)) throw new OsimFormatException("The file is truncated: it is shorter than the 44-byte header.");
        if (!header.AsSpan(0, OsimFormat.Magic.Length).SequenceEqual(OsimFormat.Magic))
            throw new OsimFormatException("This is not a .osim file (wrong signature).");
        var version = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(8));
        if (version > OsimFormat.CurrentVersion)
            throw new OsimFormatException($"This file is format version {version}; this program reads up to version {OsimFormat.CurrentVersion}. Update Olympus to open it.");
        if (version < 1) throw new OsimFormatException($"Unknown .osim format version {version}.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(40)) != OsimFormat.Crc32(header.AsSpan(0, 40)))
            throw new OsimFormatException("The header checksum does not match: the file is damaged.");

        var metadataLength = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12));
        var views = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16));
        var rows = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(20));
        var channels = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(24));
        var declared = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(28));
        if (metadataLength > OsimFormat.MaxMetadataBytes)
            throw new OsimFormatException($"The metadata length {metadataLength} is larger than the {OsimFormat.MaxMetadataBytes}-byte limit.");
        var payload = OsimFormat.PayloadBytes(views, rows, channels);
        if (declared != (ulong)payload)
            throw new OsimFormatException($"The declared payload length {declared} does not match {views} x {rows} x {channels} samples ({payload} bytes).");

        // Nothing large is allocated until the stream is known to hold what the header says (when it can tell).
        if (input.CanSeek)
        {
            var remaining = input.Length - input.Position;
            if (remaining < metadataLength + payload) throw new OsimFormatException("The file is truncated: it holds less data than its header declares.");
            if (remaining > metadataLength + payload) throw new OsimFormatException("The file is longer than its header declares (trailing bytes).");
        }

        var metadata = new byte[metadataLength];
        if (!TryFill(input, metadata)) throw new OsimFormatException("The file is truncated inside the metadata.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(36)) != OsimFormat.Crc32(metadata))
            throw new OsimFormatException("The metadata checksum does not match: the file is damaged.");

        var sinogram = new float[payload / OsimFormat.SampleBytes];
        var buffer = new byte[ChunkSamples * OsimFormat.SampleBytes];
        for (var done = 0; done < sinogram.Length; done += ChunkSamples)
        {
            var count = Math.Min(ChunkSamples, sinogram.Length - done);
            if (!TryFill(input, buffer.AsSpan(0, count * OsimFormat.SampleBytes)))
                throw new OsimFormatException("The file is truncated: it holds less data than its header declares.");
            for (var i = 0; i < count; i++) sinogram[done + i] = BinaryPrimitives.ReadSingleLittleEndian(buffer.AsSpan(i * OsimFormat.SampleBytes));
        }
        if (input.ReadByte() >= 0) throw new OsimFormatException("The file is longer than its header declares (trailing bytes).");
        return new OsimData((int)views, (int)rows, (int)channels, Encoding.UTF8.GetString(metadata), sinogram);
    }

    /// <summary>Fills <paramref name="into"/> completely; false when the stream ends first.</summary>
    private static bool TryFill(Stream input, Span<byte> into)
    {
        var done = 0;
        while (done < into.Length)
        {
            var n = input.Read(into[done..]);
            if (n <= 0) return false;
            done += n;
        }
        return true;
    }
}
