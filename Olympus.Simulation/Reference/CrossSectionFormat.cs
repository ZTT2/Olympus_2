using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Olympus.Simulation.Reference;

/// <summary>One element's tables as stored in xcom.bin. Energies in keV (an absorption edge appears twice: below value, then above value); values in cm²/g.</summary>
internal sealed record ElementRecord(
    int Z,
    double AtomicWeight,
    IReadOnlyList<AbsorptionEdge> Edges,
    double[] EnergyKeV,
    float[] Coherent,
    float[] Incoherent,
    float[] Photoelectric,
    double[] MuEnEnergyKeV,
    float[] MuEn);

/// <summary>Header fields of xcom.bin (everything before the compressed payload).</summary>
internal sealed record CrossSectionHeader(int FormatVersion, int ElementCount, string SourceTag, string MuEnSourceTag, string GenerationDate, byte[] PayloadSha256);

/// <summary>
/// The xcom.bin layout, written by tools/XsecGen and read by <see cref="CrossSectionTables"/>. Little-endian.
/// Header: magic "OXCS", uint16 version, int32 element count, three length-prefixed UTF-8 strings (source tag, mu_en source tag or "",
/// generation date yyyy-MM-dd), 32-byte SHA-256 of the uncompressed payload, int32 payload length, int32 compressed length, then the
/// Brotli-compressed payload. Payload per element: int32 Z, double atomic weight (g/mol), int32 edge count and (string shell, double keV) per edge,
/// int32 n, double[n] energies keV, float[n] coherent, float[n] incoherent, float[n] photoelectric (cm²/g), int32 m, double[m] mu_en energies keV,
/// float[m] mu_en/rho (cm²/g). The file has no clock-derived content, so the same inputs give the same bytes.
/// </summary>
internal static class CrossSectionFormat
{
    /// <summary>File signature.</summary>
    public static ReadOnlySpan<byte> Magic => "OXCS"u8;

    /// <summary>Current layout version; bump on any change to the layout above.</summary>
    public const int Version = 1;

    /// <summary>Brotli quality used by the writer (maximum; fixed so the output is reproducible).</summary>
    private const int BrotliQuality = 11;

    /// <summary>Brotli window log2 used by the writer.</summary>
    private const int BrotliWindow = 22;

    private const int Sha256Length = 32;

    /// <summary>Writes the complete file and returns the SHA-256 of the uncompressed payload.</summary>
    public static byte[] Write(Stream output, string sourceTag, string muEnSourceTag, string generationDate, IReadOnlyList<ElementRecord> elements)
    {
        byte[] payload = BuildPayload(elements);
        byte[] sha = SHA256.HashData(payload);
        byte[] compressed = Compress(payload);
        using var w = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write((ushort)Version);
        w.Write(elements.Count);
        w.Write(sourceTag);
        w.Write(muEnSourceTag);
        w.Write(generationDate);
        w.Write(sha);
        w.Write(payload.Length);
        w.Write(compressed.Length);
        w.Write(compressed);
        return sha;
    }

    /// <summary>Reads and verifies a file; throws <see cref="InvalidDataException"/> on a bad signature, version or checksum.</summary>
    public static (CrossSectionHeader Header, List<ElementRecord> Elements) Read(Stream input)
    {
        using var r = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
        if (!r.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Not a cross-section table file (bad signature).");
        int version = r.ReadUInt16();
        if (version != Version)
            throw new InvalidDataException($"Cross-section table format version {version} is not supported (expected {Version}). Regenerate it with tools/XsecGen.");
        int count = r.ReadInt32();
        string source = r.ReadString(), muEnSource = r.ReadString(), date = r.ReadString();
        byte[] sha = r.ReadBytes(Sha256Length);
        int payloadLength = r.ReadInt32(), compressedLength = r.ReadInt32();
        byte[] payload = Decompress(r.ReadBytes(compressedLength), payloadLength);
        byte[] actual = SHA256.HashData(payload);
        if (!actual.AsSpan().SequenceEqual(sha))
            throw new InvalidDataException(
                $"Cross-section tables are corrupt: payload SHA-256 is {Convert.ToHexString(actual)} but the header records {Convert.ToHexString(sha)}. "
                + "Regenerate Olympus.Simulation/Resources/xcom.bin with tools/XsecGen.");
        var header = new CrossSectionHeader(version, count, source, muEnSource, date, sha);
        return (header, ReadPayload(payload, count));
    }

    private static byte[] BuildPayload(IReadOnlyList<ElementRecord> elements)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            foreach (var e in elements)
            {
                w.Write(e.Z);
                w.Write(e.AtomicWeight);
                w.Write(e.Edges.Count);
                foreach (var edge in e.Edges) { w.Write(edge.Shell); w.Write(edge.EnergyKeV); }
                w.Write(e.EnergyKeV.Length);
                foreach (double x in e.EnergyKeV) w.Write(x);
                foreach (float x in e.Coherent) w.Write(x);
                foreach (float x in e.Incoherent) w.Write(x);
                foreach (float x in e.Photoelectric) w.Write(x);
                w.Write(e.MuEnEnergyKeV.Length);
                foreach (double x in e.MuEnEnergyKeV) w.Write(x);
                foreach (float x in e.MuEn) w.Write(x);
            }
        }
        return ms.ToArray();
    }

    private static List<ElementRecord> ReadPayload(byte[] payload, int count)
    {
        var list = new List<ElementRecord>(count);
        using var r = new BinaryReader(new MemoryStream(payload), Encoding.UTF8);
        for (int i = 0; i < count; i++)
        {
            int z = r.ReadInt32();
            double weight = r.ReadDouble();
            int edgeCount = r.ReadInt32();
            var edges = new AbsorptionEdge[edgeCount];
            for (int k = 0; k < edgeCount; k++) edges[k] = new AbsorptionEdge(r.ReadString(), r.ReadDouble());
            int n = r.ReadInt32();
            double[] energy = ReadDoubles(r, n);
            float[] coh = ReadFloats(r, n), incoh = ReadFloats(r, n), photo = ReadFloats(r, n);
            int m = r.ReadInt32();
            double[] muEnEnergy = ReadDoubles(r, m);
            list.Add(new ElementRecord(z, weight, edges, energy, coh, incoh, photo, muEnEnergy, ReadFloats(r, m)));
        }
        if (r.BaseStream.Position != payload.Length)
            throw new InvalidDataException("Cross-section table payload has trailing bytes; the file does not match its header.");
        return list;
    }

    private static double[] ReadDoubles(BinaryReader r, int n)
    {
        var a = new double[n];
        for (int i = 0; i < n; i++) a[i] = r.ReadDouble();
        return a;
    }

    private static float[] ReadFloats(BinaryReader r, int n)
    {
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = r.ReadSingle();
        return a;
    }

    private static byte[] Compress(byte[] payload)
    {
        byte[] buffer = new byte[BrotliEncoder.GetMaxCompressedLength(payload.Length)];
        if (!BrotliEncoder.TryCompress(payload, buffer, out int written, BrotliQuality, BrotliWindow))
            throw new InvalidOperationException("Brotli compression did not complete.");
        return buffer.AsSpan(0, written).ToArray();
    }

    private static byte[] Decompress(byte[] compressed, int payloadLength)
    {
        byte[] payload = new byte[payloadLength];
        if (!BrotliDecoder.TryDecompress(compressed, payload, out int written) || written != payloadLength)
            throw new InvalidDataException("Cross-section tables are corrupt: the compressed payload does not decompress to the recorded length.");
        return payload;
    }
}
