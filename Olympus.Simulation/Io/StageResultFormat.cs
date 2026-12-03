using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Io;

/// <summary>
/// The binary stage file (.ostage) for the pipeline stage results that are not a plain sinogram or volume: the detector stage's
/// <see cref="DetectedSinogram"/> (mean line integrals and the <see cref="DetectorQuanta"/> tables), the scatter stage's
/// <see cref="ScatterStageResult"/> (signal and each rotation's coarse estimate), the scatter kernel calibration
/// (<see cref="ScatterKernelCalibration"/>), a Siemens-style reconstruction kernel's calibration (<see cref="KernelCalibrationState"/>) and
/// the iterative strength's one-point water check (<see cref="IrWaterCheckResult"/>, 5B review finding 9: a restart does not repeat it)
/// and a voxelised anatomy crop (<see cref="VoxelGrid"/>, its <see cref="VoxelGrid.WriteTo"/> bytes Brotli-compressed at the fastest level).
/// Every value is stored bit-exactly (floats and doubles as written), so a result read back gives the same downstream numbers as the one
/// computed. Layout, little-endian:
/// <code>
///   0  8 bytes  magic  89 'O' 'S' 'T' 'G' 0D 0A 1A
///   8  i32      format version (1)
///  12  i32      kind (1 detected, 2 scatter, 3 scatter kernel calibration, 4 reconstruction kernel calibration, 5 IR water check,
///                6 voxel grid)
///  16  i64      payload length, bytes
///  24  32 bytes SHA-256 of the payload
///  56  payload
/// </code>
/// A damaged, truncated or newer file throws <see cref="InvalidDataException"/>.
/// </summary>
public static class StageResultFormat
{
    /// <summary>The version this code writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Largest payload accepted, bytes (8 GiB: bounds every allocation made from header values).</summary>
    public const long MaxPayloadBytes = 8L * 1024 * 1024 * 1024;

    /// <summary>Largest single array accepted, elements (Array.MaxLength for floats is just below 2³¹).</summary>
    private const long MaxArrayLength = int.MaxValue - 1024;

    private const int HeaderBytes = 56, Sha256Bytes = 32;
    private const int DetectedKind = 1, ScatterKind = 2, CalibrationKind = 3, ReconKernelKind = 4, WaterCheckKind = 5, VoxelGridKind = 6;
    private static readonly byte[] Magic = [0x89, (byte)'O', (byte)'S', (byte)'T', (byte)'G', 0x0D, 0x0A, 0x1A];

    /// <summary>True when <paramref name="value"/> is a type this format stores.</summary>
    public static bool Supports(object value) => value is DetectedSinogram or ScatterStageResult or ScatterKernelCalibration or KernelCalibrationState or IrWaterCheckResult or VoxelGrid;

    /// <summary>Writes <paramref name="value"/> (a type <see cref="Supports"/> accepts) to <paramref name="output"/>.</summary>
    public static void Write(Stream output, object value)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(value);
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Stage files are written on little-endian machines only.");
        if (!output.CanSeek) throw new ArgumentException("The stage file needs a seekable stream (the header is written last).", nameof(output));
        long start = output.Position;
        output.Write(new byte[HeaderBytes]);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var w = new BinaryWriter(new HashingStream(output, hash), Encoding.UTF8, leaveOpen: true);
        int kind;
        switch (value)
        {
            case DetectedSinogram d:
                kind = DetectedKind;
                WriteSinogram(w, d.Mean);
                WriteJagged(w, d.Quanta.LineIntegralTable);
                WriteJagged(w, d.Quanta.LnQuantaTable);
                WriteDoubles(w, d.Quanta.IncidentTable);
                break;
            case ScatterStageResult s:
                kind = ScatterKind;
                WriteSinogram(w, s.Signal);
                w.Write(s.Rotations.Count);
                foreach (RotationScatter r in s.Rotations)
                {
                    w.Write(r.CentreZMm);
                    w.Write(r.Rows.Count);
                    foreach (int row in r.Rows) w.Write(row);
                    WriteEstimate(w, r.Estimate);
                }
                break;
            case ScatterKernelCalibration c:
                kind = CalibrationKind;
                w.Write(c.Rotations.Count);
                foreach (RotationKernelTable t in c.Rotations)
                {
                    w.Write(t.CentreZMm);
                    w.Write(t.TableKey);
                    w.Write(t.AmplitudeFactor);
                }
                break;
            case IrWaterCheckResult c:
                kind = WaterCheckKind;
                w.Write(c.Scale);
                w.Write(c.TableKappa);
                w.Write(c.SolvedKappa);
                w.Write(c.RatioAtTable);
                w.Write(c.RatioAtSolved);
                w.Write(c.Trials);
                break;
            case KernelCalibrationState k:
                kind = ReconKernelKind;
                w.Write(k.Key);
                w.Write(k.FrequencyScale);
                w.Write(k.StopLpPerCm);
                w.Write(k.PeakGain);
                w.Write(k.Limited);
                w.Write(k.AimRho50LpPerCm);
                w.Write(k.WireRho50LpPerCm);
                w.Write(k.WireRho10LpPerCm);
                w.Write(k.WireMeasurements);
                break;
            case VoxelGrid g:
                kind = VoxelGridKind;
                w.Flush();
                using (var brotli = new BrotliStream(w.BaseStream, CompressionLevel.Fastest, leaveOpen: true))
                using (var buffered = new BufferedStream(brotli, 1 << 20)) g.WriteTo(buffered); // the grid writes value by value: Brotli needs big writes
                break;
            default:
                throw new ArgumentException($"{value.GetType().Name} has no stage file form.", nameof(value));
        }
        w.Flush();
        long end = output.Position;
        Span<byte> header = stackalloc byte[HeaderBytes];
        Magic.CopyTo(header);
        BitConverter.TryWriteBytes(header[8..], CurrentVersion);
        BitConverter.TryWriteBytes(header[12..], kind);
        BitConverter.TryWriteBytes(header[16..], end - start - HeaderBytes);
        hash.GetHashAndReset().CopyTo(header[24..]);
        output.Position = start;
        output.Write(header);
        output.Position = end;
    }

    /// <summary>Reads a stage file written by <see cref="Write"/>; throws <see cref="InvalidDataException"/> when it is damaged or of another version.</summary>
    public static object Read(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Stage files are read on little-endian machines only.");
        var header = new byte[HeaderBytes];
        input.ReadExactly(header);
        if (!header.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw new InvalidDataException("Not a stage file (wrong signature).");
        int version = BitConverter.ToInt32(header, 8), kind = BitConverter.ToInt32(header, 12);
        long length = BitConverter.ToInt64(header, 16);
        if (version != CurrentVersion) throw new InvalidDataException($"Stage file version {version}; this program reads version {CurrentVersion}.");
        if (length < 0 || length > MaxPayloadBytes || (input.CanSeek && input.Length - input.Position != length))
            throw new InvalidDataException("The stage file's length does not match its header.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var r = new BinaryReader(new HashingStream(input, hash) { Remaining = length }, Encoding.UTF8, leaveOpen: true);
        object value = kind switch
        {
            DetectedKind => new DetectedSinogram(ReadSinogram(r), new DetectorQuanta(ReadJagged(r), ReadJagged(r), ReadDoubles(r))),
            ScatterKind => ReadScatter(r),
            CalibrationKind => new ScatterKernelCalibration(Enumerable.Range(0, Count(r)).Select(_ => new RotationKernelTable(r.ReadDouble(), r.ReadString(), r.ReadDouble())).ToArray()),
            ReconKernelKind => new KernelCalibrationState(r.ReadString(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadBoolean(), r.ReadDouble(),
                r.ReadDouble(), r.ReadDouble(), r.ReadInt32()),
            WaterCheckKind => new IrWaterCheckResult(r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadInt32()),
            VoxelGridKind => ReadVoxelGrid(r),
            _ => throw new InvalidDataException($"Unknown stage file kind {kind}."),
        };
        if (input.ReadByte() >= 0) throw new InvalidDataException("The stage file is longer than its header declares.");
        if (!hash.GetHashAndReset().AsSpan().SequenceEqual(header.AsSpan(24, Sha256Bytes))) throw new InvalidDataException("The stage file's checksum does not match: it is damaged.");
        return value;
    }

    private static VoxelGrid ReadVoxelGrid(BinaryReader r)
    {
        using var brotli = new BrotliStream(r.BaseStream, CompressionMode.Decompress, leaveOpen: true);
        using var buffered = new BufferedStream(brotli, 1 << 20);
        VoxelGrid g = VoxelGrid.ReadFrom(buffered);
        if (buffered.ReadByte() >= 0) throw new InvalidDataException("The stage file's voxel grid has trailing data.");
        return g;
    }

    private static ScatterStageResult ReadScatter(BinaryReader r)
    {
        Sinogram signal = ReadSinogram(r);
        var rotations = new RotationScatter[Count(r)];
        for (int i = 0; i < rotations.Length; i++)
        {
            double centre = r.ReadDouble();
            int[] rows = Enumerable.Range(0, Count(r)).Select(_ => r.ReadInt32()).ToArray();
            rotations[i] = new RotationScatter(centre, rows, ReadEstimate(r));
        }
        return new ScatterStageResult(signal, rotations);
    }

    private static void WriteEstimate(BinaryWriter w, CtScatterResult e)
    {
        w.Write(e.Views); w.Write(e.Bins1); w.Write(e.Bins2); w.Write(e.ChannelsPerBin); w.Write(e.RowsPerBin); w.Write(e.DetectorRows);
        WriteJagged(w, e.ScatterToBlank);
        WriteJagged(w, e.PrimaryTransmission);
        WriteDoubles(w, e.SigmaBins.ToArray());
        w.Write(e.HistoriesPerView.Count);
        foreach (long n in e.HistoriesPerView) w.Write(n);
        WriteDoubles(w, e.ProxyHu.ToArray());
    }

    private static CtScatterResult ReadEstimate(BinaryReader r)
    {
        int views = r.ReadInt32(), bins1 = r.ReadInt32(), bins2 = r.ReadInt32(), cpb = r.ReadInt32(), rpb = r.ReadInt32(), rows = r.ReadInt32();
        double[][] s = ReadJagged(r), t = ReadJagged(r);
        double[] sigma = ReadDoubles(r);
        long[] histories = Enumerable.Range(0, Count(r)).Select(_ => r.ReadInt64()).ToArray();
        double[] proxy = ReadDoubles(r);
        try
        {
            return new CtScatterResult(views, bins1, bins2, cpb, rpb, s, t, sigma, histories, proxy) { DetectorRows = rows };
        }
        catch (ArgumentException e)
        {
            throw new InvalidDataException("The stage file's scatter estimate is inconsistent.", e);
        }
    }

    private static void WriteSinogram(BinaryWriter w, Sinogram s)
    {
        WriteDoubles(w, s.RowZMm.ToArray());
        w.Write(s.Views);
        w.Write(s.Channels);
        w.Write(s.Values.LongLength);
        w.Write(MemoryMarshal.AsBytes(s.Values.AsSpan()));
    }

    private static Sinogram ReadSinogram(BinaryReader r)
    {
        double[] rows = ReadDoubles(r);
        int views = r.ReadInt32(), channels = r.ReadInt32();
        long n = r.ReadInt64();
        if (views < 1 || channels < 1 || rows.Length < 1 || n != (long)rows.Length * views * channels || n > MaxArrayLength
            || (r.BaseStream is HashingStream h && n * sizeof(float) > h.Remaining))
            throw new InvalidDataException("The stage file's sinogram size does not match its rows, views and channels.");
        var s = new Sinogram(rows, views, channels);
        r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(s.Values.AsSpan()));
        return s;
    }

    private static void WriteDoubles(BinaryWriter w, double[] values)
    {
        w.Write(values.Length);
        w.Write(MemoryMarshal.AsBytes(values.AsSpan()));
    }

    private static double[] ReadDoubles(BinaryReader r)
    {
        var values = new double[Count(r, sizeof(double))];
        r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
        return values;
    }

    private static void WriteJagged(BinaryWriter w, IReadOnlyList<double[]> rows)
    {
        w.Write(rows.Count);
        foreach (double[] row in rows) WriteDoubles(w, row);
    }

    private static double[][] ReadJagged(BinaryReader r) => Enumerable.Range(0, Count(r)).Select(_ => ReadDoubles(r)).ToArray();

    /// <summary>Reads an element count; it must fit an array and the payload bytes still unread (each element takes at least <paramref name="elementBytes"/>).</summary>
    private static int Count(BinaryReader r, int elementBytes = 1)
    {
        int n = r.ReadInt32();
        if (n < 0 || n > MaxArrayLength || (r.BaseStream is HashingStream h && (long)n * elementBytes > h.Remaining))
            throw new InvalidDataException($"The stage file has an invalid element count {n}.");
        return n;
    }

    /// <summary>Passes reads and writes through to <paramref name="inner"/> and adds every byte to <paramref name="hash"/>.</summary>
    private sealed class HashingStream(Stream inner, IncrementalHash hash) : Stream
    {
        /// <summary>Payload bytes not yet read (set when reading, so a count can be checked against what is left).</summary>
        public long Remaining { get; set; } = long.MaxValue;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int n = inner.Read(buffer);
            if (n > 0)
            {
                hash.AppendData(buffer[..n]);
                if (Remaining != long.MaxValue) Remaining -= n;
            }
            return n;
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            hash.AppendData(buffer);
            inner.Write(buffer);
        }
    }
}
