using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>
/// The <c>.ovox</c> file of a <see cref="CtVoxelVolume"/>: "OVOX", format version (uint16 LE), header length (int32 LE), UTF-8 JSON
/// header (key, version, dimensions, voxel size, origin, source kV, source and licence notes, SHA-256 of the raw values), then the
/// values (int16 LE, slice-major) compressed with Brotli. Written by <c>tools/PhantomVoxelGen</c>; the reader refuses a file whose
/// values do not match the hash. Downloaded on first use, never in git (architecture D-voxel).
/// </summary>
public static class OvoxFormat
{
    public const ushort FormatVersion = 1;
    private static readonly byte[] Magic = "OVOX"u8.ToArray();

    /// <summary>What the header says besides the grid: where the scan came from and under which licence.</summary>
    public sealed record Provenance(string Source, string Licence);

    private sealed record Header(string Key, int Version, int Nx, int Ny, int Nz, double Dx, double Dy, double Dz,
        double Ox, double Oy, double Oz, double SourceKv, string Source, string Licence, string Sha256);

    public static void Write(Stream stream, CtVoxelVolume volume, Provenance provenance)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(provenance);
        byte[] raw = new byte[volume.Hu.Length * 2];
        Buffer.BlockCopy(volume.Hu, 0, raw, 0, raw.Length);
        if (!BitConverter.IsLittleEndian) SwapPairs(raw);
        var header = new Header(volume.Key, volume.Version, volume.Nx, volume.Ny, volume.Nz, volume.DxMm, volume.DyMm, volume.DzMm,
            volume.OriginMm.X, volume.OriginMm.Y, volume.OriginMm.Z, volume.SourceKv, provenance.Source, provenance.Licence,
            Convert.ToHexString(SHA256.HashData(raw)));
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(header);
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write(FormatVersion);
        w.Write(json.Length);
        w.Write(json);
        w.Flush();
        using var brotli = new BrotliStream(stream, CompressionLevel.SmallestSize, leaveOpen: true);
        brotli.Write(raw);
    }

    /// <summary>What an .ovox header says without reading its values (D259): the key, version, grid and provenance.</summary>
    public sealed record HeaderInfo(string Key, int Version, int Nx, int Ny, int Nz, double DxMm, double DyMm, double DzMm, double SourceKv, Provenance Provenance);

    /// <summary>The header of the .ovox in <paramref name="stream"/>, the values left unread (cheap: a listing needs no 100 MB decompression).</summary>
    public static HeaderInfo ReadHeader(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Header h = ReadHeaderJson(stream);
        return new HeaderInfo(h.Key, h.Version, h.Nx, h.Ny, h.Nz, h.Dx, h.Dy, h.Dz, h.SourceKv, new Provenance(h.Source, h.Licence));
    }

    private static Header ReadHeaderJson(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (!r.ReadBytes(4).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Not an .ovox file.");
        ushort format = r.ReadUInt16();
        if (format != FormatVersion) throw new InvalidDataException($"Unsupported .ovox format version {format}.");
        int length = r.ReadInt32();
        if (length is <= 0 or > 1 << 20) throw new InvalidDataException("Bad .ovox header length.");
        return JsonSerializer.Deserialize<Header>(r.ReadBytes(length)) ?? throw new InvalidDataException("Empty .ovox header.");
    }

    public static (CtVoxelVolume Volume, Provenance Provenance) Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Header h = ReadHeaderJson(stream);
        long count = (long)h.Nx * h.Ny * h.Nz;
        if (count <= 0 || count > int.MaxValue / 2) throw new InvalidDataException("Bad .ovox dimensions.");
        byte[] raw = new byte[count * 2];
        using (var brotli = new BrotliStream(stream, CompressionMode.Decompress, leaveOpen: true)) brotli.ReadExactly(raw);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(raw)), h.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The .ovox values do not match their SHA-256: the file is damaged.");
        if (!BitConverter.IsLittleEndian) SwapPairs(raw);
        var hu = new short[count];
        Buffer.BlockCopy(raw, 0, hu, 0, raw.Length);
        var volume = new CtVoxelVolume(h.Key, h.Version, h.Nx, h.Ny, h.Nz, h.Dx, h.Dy, h.Dz, new Vec3(h.Ox, h.Oy, h.Oz), h.SourceKv, hu);
        return (volume, new Provenance(h.Source, h.Licence));
    }

    private static void SwapPairs(byte[] b)
    {
        for (int i = 0; i + 1 < b.Length; i += 2) (b[i], b[i + 1]) = (b[i + 1], b[i]);
    }
}
