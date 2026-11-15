using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Olympus.Simulation.Reference;

/// <summary>One element's atomic form factor F(x) and incoherent scattering function S(x) nodes; x = sin(θ/2)/λ in 1/Å, ascending.</summary>
internal sealed record ScatteringFactorRecord(int Z, double[] FormFactorX, double[] FormFactor, double[] IncoherentX, double[] Incoherent);

/// <summary>Header fields of scattering-factors.bin (everything before the compressed payload).</summary>
internal sealed record ScatteringFactorHeader(int FormatVersion, int ElementCount, string SourceTag, string GenerationDate, byte[] PayloadSha256);

/// <summary>
/// The scattering-factors.bin layout, written by tools/FormFactorGen and read by <see cref="ScatteringFactorTables"/>. Little-endian.
/// Header: magic "OSFF", uint16 version, int32 element count, two length-prefixed UTF-8 strings (source tag, generation date
/// yyyy-MM-dd), 32-byte SHA-256 of the uncompressed payload, int32 payload length, int32 compressed length, then the Brotli-compressed
/// payload. Payload per element: int32 Z, int32 n, double[n] x (1/Å), double[n] F, int32 m, double[m] x (1/Å), double[m] S.
/// The file has no clock-derived content, so the same inputs give the same bytes.
/// </summary>
internal static class ScatteringFactorFormat
{
    /// <summary>File signature.</summary>
    public static ReadOnlySpan<byte> Magic => "OSFF"u8;

    /// <summary>Current layout version; bump on any change to the layout above.</summary>
    public const int Version = 1;

    private const int BrotliQuality = 11;
    private const int BrotliWindow = 22;
    private const int Sha256Length = 32;

    /// <summary>Writes the complete file and returns the SHA-256 of the uncompressed payload.</summary>
    public static byte[] Write(Stream output, string sourceTag, string generationDate, IReadOnlyList<ScatteringFactorRecord> elements)
    {
        byte[] payload = BuildPayload(elements);
        byte[] sha = SHA256.HashData(payload);
        byte[] buffer = new byte[BrotliEncoder.GetMaxCompressedLength(payload.Length)];
        if (!BrotliEncoder.TryCompress(payload, buffer, out int written, BrotliQuality, BrotliWindow))
            throw new InvalidOperationException("Brotli compression did not complete.");
        using var w = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write((ushort)Version);
        w.Write(elements.Count);
        w.Write(sourceTag);
        w.Write(generationDate);
        w.Write(sha);
        w.Write(payload.Length);
        w.Write(written);
        w.Write(buffer, 0, written);
        return sha;
    }

    /// <summary>Reads and verifies a file; throws <see cref="InvalidDataException"/> on a bad signature, version or checksum.</summary>
    public static (ScatteringFactorHeader Header, List<ScatteringFactorRecord> Elements) Read(Stream input)
    {
        using var r = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
        if (!r.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Not a scattering-factor table file (bad signature).");
        int version = r.ReadUInt16();
        if (version != Version)
            throw new InvalidDataException($"Scattering-factor format version {version} is not supported (expected {Version}). Regenerate it with tools/FormFactorGen.");
        int count = r.ReadInt32();
        string source = r.ReadString(), date = r.ReadString();
        byte[] sha = r.ReadBytes(Sha256Length);
        int payloadLength = r.ReadInt32(), compressedLength = r.ReadInt32();
        byte[] payload = new byte[payloadLength];
        if (!BrotliDecoder.TryDecompress(r.ReadBytes(compressedLength), payload, out int got) || got != payloadLength)
            throw new InvalidDataException("Scattering-factor tables are corrupt: the payload does not decompress to the recorded length.");
        byte[] actual = SHA256.HashData(payload);
        if (!actual.AsSpan().SequenceEqual(sha))
            throw new InvalidDataException(
                $"Scattering-factor tables are corrupt: payload SHA-256 is {Convert.ToHexString(actual)} but the header records {Convert.ToHexString(sha)}.");
        return (new ScatteringFactorHeader(version, count, source, date, sha), ReadPayload(payload, count));
    }

    private static byte[] BuildPayload(IReadOnlyList<ScatteringFactorRecord> elements)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            foreach (ScatteringFactorRecord e in elements)
            {
                w.Write(e.Z);
                w.Write(e.FormFactorX.Length);
                foreach (double v in e.FormFactorX) w.Write(v);
                foreach (double v in e.FormFactor) w.Write(v);
                w.Write(e.IncoherentX.Length);
                foreach (double v in e.IncoherentX) w.Write(v);
                foreach (double v in e.Incoherent) w.Write(v);
            }
        }
        return ms.ToArray();
    }

    private static List<ScatteringFactorRecord> ReadPayload(byte[] payload, int count)
    {
        var list = new List<ScatteringFactorRecord>(count);
        using var r = new BinaryReader(new MemoryStream(payload), Encoding.UTF8);
        for (int i = 0; i < count; i++)
        {
            int z = r.ReadInt32();
            int n = r.ReadInt32();
            double[] fx = Doubles(r, n), f = Doubles(r, n);
            int m = r.ReadInt32();
            double[] sx = Doubles(r, m), s = Doubles(r, m);
            list.Add(new ScatteringFactorRecord(z, fx, f, sx, s));
        }
        if (r.BaseStream.Position != payload.Length)
            throw new InvalidDataException("Scattering-factor payload has trailing bytes; the file does not match its header.");
        return list;
    }

    private static double[] Doubles(BinaryReader r, int n)
    {
        var a = new double[n];
        for (int i = 0; i < n; i++) a[i] = r.ReadDouble();
        return a;
    }
}
