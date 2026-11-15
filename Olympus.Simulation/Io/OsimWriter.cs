using System.Buffers.Binary;
using System.Text;

namespace Olympus.Simulation.Io;

/// <summary>Writes a .osim container to a stream (see <see cref="OsimFormat"/> for the layout).</summary>
public static class OsimWriter
{
    /// <summary>Samples converted per write, so a large sinogram is streamed rather than copied whole.</summary>
    private const int ChunkSamples = 16 * 1024;

    /// <summary>Writes <paramref name="data"/> to <paramref name="output"/>; throws <see cref="OsimFormatException"/> when its dimensions or sizes are invalid.</summary>
    public static void Write(Stream output, OsimData data)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(data);
        var payload = OsimFormat.PayloadBytes(data.Views, data.Rows, data.Channels);
        if (data.Sinogram.LongLength * OsimFormat.SampleBytes != payload)
            throw new OsimFormatException($"The sinogram has {data.Sinogram.LongLength} samples but {data.Views} x {data.Rows} x {data.Channels} were declared.");
        var metadata = Encoding.UTF8.GetBytes(data.MetadataJson ?? string.Empty);
        if (metadata.Length > OsimFormat.MaxMetadataBytes)
            throw new OsimFormatException($"The metadata is {metadata.Length} bytes; the limit is {OsimFormat.MaxMetadataBytes}.");

        var header = new byte[OsimFormat.HeaderSize];
        OsimFormat.Magic.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), OsimFormat.CurrentVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), (uint)metadata.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), (uint)data.Views);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), (uint)data.Rows);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), (uint)data.Channels);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(28), (ulong)payload);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(36), OsimFormat.Crc32(metadata));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), OsimFormat.Crc32(header.AsSpan(0, 40)));
        output.Write(header, 0, header.Length);
        output.Write(metadata, 0, metadata.Length);

        var buffer = new byte[ChunkSamples * OsimFormat.SampleBytes];
        for (var done = 0; done < data.Sinogram.Length; done += ChunkSamples)
        {
            var count = Math.Min(ChunkSamples, data.Sinogram.Length - done);
            for (var i = 0; i < count; i++)
                BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(i * OsimFormat.SampleBytes), data.Sinogram[done + i]);
            output.Write(buffer, 0, count * OsimFormat.SampleBytes);
        }
    }
}
