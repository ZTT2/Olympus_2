using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Olympus.Simulation.Phantoms.Anatomy;

/// <summary>Header of an anatomy file.</summary>
internal sealed record AnatomyHeader(int FormatVersion, string Key, int PhantomVersion, string SourceTag, string GenerationDate, byte[] PayloadSha256);

/// <summary>
/// Binary layout of an anatomical phantom (<c>Resources/anatomy/*.oana</c>, written by tools/PhantomAnatomyGen/write_oana.py).
/// Header: "OANA", uint16 format version, int32 structure count, string key, int32 phantom version, string source tag, string
/// generation date (yyyy-MM-dd), 32-byte SHA-256 of the uncompressed payload, int32 payload length, int32 compressed length, then the
/// Brotli-compressed payload. Strings are .NET BinaryWriter strings (7-bit length prefix, UTF-8). Payload per structure: string name,
/// string FMA concept (may be empty), string tissue key, int32 priority, string made-by, 3 doubles origin (mm), 3 doubles step (mm per
/// unit), int32 vertex count n, uint16[3n] quantised vertices (x = origin + q·step), int32 triangle count m, int32[3m] vertex
/// indices (counter-clockwise seen from outside). Little-endian throughout. The same inputs give the same bytes.
/// </summary>
internal static class AnatomyFormat
{
    /// <summary>File signature.</summary>
    public static ReadOnlySpan<byte> Magic => "OANA"u8;

    /// <summary>Current layout version; bump on any change to the layout above.</summary>
    public const int Version = 1;

    private const int Sha256Length = 32;

    /// <summary>Writes a complete file (used by tests; the generator writes the same layout) and returns the payload SHA-256.</summary>
    public static byte[] Write(Stream output, string key, int phantomVersion, string sourceTag, string generationDate, IReadOnlyList<AnatomyStructure> structures)
    {
        ArgumentNullException.ThrowIfNull(structures);
        byte[] payload = BuildPayload(structures);
        byte[] sha = SHA256.HashData(payload);
        byte[] compressed;
        using (var ms = new MemoryStream())
        {
            using (var b = new BrotliStream(ms, CompressionLevel.SmallestSize, leaveOpen: true)) b.Write(payload);
            compressed = ms.ToArray();
        }
        using var w = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write((ushort)Version);
        w.Write(structures.Count);
        w.Write(key);
        w.Write(phantomVersion);
        w.Write(sourceTag);
        w.Write(generationDate);
        w.Write(sha);
        w.Write(payload.Length);
        w.Write(compressed.Length);
        w.Write(compressed);
        return sha;
    }

    /// <summary>Reads and verifies a file; throws <see cref="InvalidDataException"/> on a bad signature, version, checksum or index.</summary>
    public static (AnatomyHeader Header, List<AnatomyStructure> Structures) Read(Stream input)
    {
        using var r = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
        if (!r.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Not an anatomy file (bad signature).");
        int version = r.ReadUInt16();
        if (version != Version)
            throw new InvalidDataException($"Anatomy format version {version} is not supported (expected {Version}). Regenerate it with tools/PhantomAnatomyGen.");
        int count = r.ReadInt32();
        string key = r.ReadString();
        int phantomVersion = r.ReadInt32();
        string source = r.ReadString(), date = r.ReadString();
        byte[] sha = r.ReadBytes(Sha256Length);
        int payloadLength = r.ReadInt32(), compressedLength = r.ReadInt32();
        byte[] payload = new byte[payloadLength];
        using (var b = new BrotliStream(new MemoryStream(r.ReadBytes(compressedLength)), CompressionMode.Decompress))
        {
            int read = 0;
            while (read < payloadLength)
            {
                int n = b.Read(payload, read, payloadLength - read);
                if (n == 0) throw new InvalidDataException("The anatomy file is corrupt: the payload does not decompress to the recorded length.");
                read += n;
            }
        }
        byte[] actual = SHA256.HashData(payload);
        if (!actual.AsSpan().SequenceEqual(sha))
            throw new InvalidDataException($"The anatomy file is corrupt: payload SHA-256 is {Convert.ToHexString(actual)} but the header records {Convert.ToHexString(sha)}.");
        return (new AnatomyHeader(version, key, phantomVersion, source, date, sha), ReadPayload(payload, count));
    }

    private static byte[] BuildPayload(IReadOnlyList<AnatomyStructure> structures)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            foreach (AnatomyStructure s in structures)
            {
                w.Write(s.Name);
                w.Write(s.Concept);
                w.Write(s.TissueKey);
                w.Write(s.Priority);
                w.Write(s.MadeBy);
                int n = s.Vertices.Length / 3;
                var lo = new double[3];
                var step = new double[3];
                for (int a = 0; a < 3; a++)
                {
                    double min = double.MaxValue, max = double.MinValue;
                    for (int i = 0; i < n; i++) { min = Math.Min(min, s.Vertices[3 * i + a]); max = Math.Max(max, s.Vertices[3 * i + a]); }
                    lo[a] = n == 0 ? 0 : min;
                    step[a] = n == 0 || max <= min ? 1e-6 : (max - min) / ushort.MaxValue;
                }
                foreach (double v in lo) w.Write(v);
                foreach (double v in step) w.Write(v);
                w.Write(n);
                for (int i = 0; i < 3 * n; i++) w.Write((ushort)Math.Round((s.Vertices[i] - lo[i % 3]) / step[i % 3]));
                w.Write(s.Triangles.Length / 3);
                foreach (int t in s.Triangles) w.Write(t);
            }
        }
        return ms.ToArray();
    }

    private static List<AnatomyStructure> ReadPayload(byte[] payload, int count)
    {
        var list = new List<AnatomyStructure>(count);
        using var r = new BinaryReader(new MemoryStream(payload), Encoding.UTF8);
        for (int k = 0; k < count; k++)
        {
            string name = r.ReadString(), concept = r.ReadString(), tissue = r.ReadString();
            int priority = r.ReadInt32();
            string madeBy = r.ReadString();
            double[] lo = [r.ReadDouble(), r.ReadDouble(), r.ReadDouble()];
            double[] step = [r.ReadDouble(), r.ReadDouble(), r.ReadDouble()];
            int n = r.ReadInt32();
            var vertices = new float[3 * n];
            for (int i = 0; i < 3 * n; i++) vertices[i] = (float)(lo[i % 3] + r.ReadUInt16() * step[i % 3]);
            int m = r.ReadInt32();
            var triangles = new int[3 * m];
            for (int i = 0; i < 3 * m; i++)
            {
                int t = r.ReadInt32();
                if ((uint)t >= (uint)n) throw new InvalidDataException($"The anatomy file is corrupt: structure '{name}' has a vertex index {t} of {n}.");
                triangles[i] = t;
            }
            list.Add(new AnatomyStructure(name, concept, tissue, priority, madeBy, vertices, triangles));
        }
        if (r.BaseStream.Position != payload.Length) throw new InvalidDataException("The anatomy file is corrupt: bytes left after the last structure.");
        return list;
    }
}
