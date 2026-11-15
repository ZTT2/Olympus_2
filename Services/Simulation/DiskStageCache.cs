using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus.Simulation.Io;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The stage cache on disk (glossary: Stage cache), in <c>SimulationCache/.stages/</c>: one content-addressed file per key
/// (the key is the SHA-256 of a stage's inputs, so a file never changes once written). Sinograms and reconstructed volumes
/// are .osim containers (<see cref="OsimFormat"/>, the volume as slices × rows "views" of one detector row), an HU
/// calibration is a JSON file; the small derived values with no file form (beam, spectrum, beam-hardening correction) are
/// kept in memory for the life of the process. A file is written to a temporary name and then renamed, so a reader never
/// sees half a file; a missing, damaged or unreadable entry is a miss (the stage is computed again) and a damaged file is
/// deleted. Writing is best effort: a failure is logged and the pipeline goes on.
/// </summary>
public sealed class DiskStageCache : IStageCache
{
    /// <summary>The folder under the simulation cache; the dot keeps it apart from study folders (a Uid has no dots).</summary>
    public const string FolderName = ".stages";

    private const string OsimExtension = ".osim";
    private const string CalibrationExtension = ".hucal.json";
    private const string TempExtension = ".tmp";
    private const string SinogramKind = "sinogram";
    private const string VolumeKind = "ct-volume";

    private static readonly ConcurrentDictionary<string, DiskStageCache> Shared = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly ConcurrentDictionary<string, object> _memory = new(StringComparer.Ordinal);

    /// <summary>A cache whose files are in <paramref name="folder"/> (created on the first write).</summary>
    public DiskStageCache(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = Path.GetFullPath(folder);
    }

    /// <summary>The one cache of <paramref name="store"/>'s simulation cache folder, shared by every job of this process.</summary>
    public static DiskStageCache For(SimulationStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return Shared.GetOrAdd(Path.Combine(store.CacheRoot, FolderName), folder => new DiskStageCache(folder));
    }

    /// <summary>The folder of the cache files.</summary>
    public string Folder { get; }

    /// <inheritdoc />
    public bool TryGet(string key, out object? value)
    {
        CheckKey(key);
        value = null;
        if (_memory.TryGetValue(key, out var held))
        {
            value = held;
            return true;
        }

        var osim = PathOf(key, OsimExtension);
        if (File.Exists(osim) && TryRead(osim, ReadOsim, out value)) return true;
        var calibration = PathOf(key, CalibrationExtension);
        return File.Exists(calibration) && TryRead(calibration, ReadCalibration, out value);
    }

    /// <inheritdoc />
    public void Set(string key, object value)
    {
        CheckKey(key);
        ArgumentNullException.ThrowIfNull(value);
        switch (value)
        {
            case Sinogram sinogram:
                Write(PathOf(key, OsimExtension), s => OsimWriter.Write(s, ToOsim(sinogram)));
                break;
            case CtImageVolume volume:
                Write(PathOf(key, OsimExtension), s => OsimWriter.Write(s, ToOsim(volume)));
                break;
            case HuCalibration calibration:
                Write(PathOf(key, CalibrationExtension), s => JsonSerializer.Serialize(s, calibration, Json));
                break;
            default:
                _memory[key] = value;
                break;
        }
    }

    // ------------------------------------------------------------------ file forms

    private sealed record SinogramMeta(string Kind, double[] RowZMm);

    private sealed record VolumeMeta(string Kind, int Columns, int Rows, double PixelSpacingMm, double SliceThicknessMm, double FirstPixelCentreXMm,
        double FirstPixelCentreYMm, double[] SliceCentresZMm, string Method, string Kernel);

    private sealed record KindOnly(string? Kind);

    private static OsimData ToOsim(Sinogram s) =>
        OsimData.FromSinogram(s, JsonSerializer.Serialize(new SinogramMeta(SinogramKind, s.RowZMm.ToArray()), Json));

    private static OsimData ToOsim(CtImageVolume v)
    {
        var meta = new VolumeMeta(VolumeKind, v.Columns, v.Rows, v.PixelSpacingMm, v.SliceThicknessMm, v.FirstPixelCentreMm.X, v.FirstPixelCentreMm.Y,
            v.SliceCentresZMm.ToArray(), v.Method, v.Kernel);
        // One detector row of slices × rows "views" of Columns channels: the same flat order as CtImageVolume.Hu.
        return new OsimData(v.SliceCount * v.Rows, 1, v.Columns, JsonSerializer.Serialize(meta, Json), v.Hu);
    }

    private static object ReadOsim(Stream stream)
    {
        var data = OsimReader.Read(stream);
        var kind = JsonSerializer.Deserialize<KindOnly>(data.MetadataJson, Json)?.Kind;
        switch (kind)
        {
            case SinogramKind:
            {
                var meta = JsonSerializer.Deserialize<SinogramMeta>(data.MetadataJson, Json) ?? throw new InvalidDataException("No sinogram metadata.");
                return data.ToSinogram(meta.RowZMm);
            }
            case VolumeKind:
            {
                var m = JsonSerializer.Deserialize<VolumeMeta>(data.MetadataJson, Json) ?? throw new InvalidDataException("No volume metadata.");
                if ((long)m.SliceCentresZMm.Length * m.Rows != data.Views || m.Columns != data.Channels || data.Rows != 1)
                    throw new InvalidDataException("The volume's size does not match its metadata.");
                return new CtImageVolume
                {
                    Columns = m.Columns, Rows = m.Rows, PixelSpacingMm = m.PixelSpacingMm, SliceThicknessMm = m.SliceThicknessMm,
                    FirstPixelCentreMm = (m.FirstPixelCentreXMm, m.FirstPixelCentreYMm), SliceCentresZMm = m.SliceCentresZMm, Hu = data.Sinogram,
                    Method = m.Method, Kernel = m.Kernel,
                };
            }
            default:
                throw new InvalidDataException($"Unknown stage cache entry kind '{kind}'.");
        }
    }

    private static object ReadCalibration(Stream stream) =>
        JsonSerializer.Deserialize<HuCalibration>(stream, Json) ?? throw new InvalidDataException("An empty calibration entry.");

    // ------------------------------------------------------------------ files

    private string PathOf(string key, string extension) => Path.Combine(Folder, key + extension);

    /// <summary>Keys are lower-case hexadecimal hashes (<see cref="StageKey.Hash"/>), so they are safe file names.</summary>
    private static void CheckKey(string key)
    {
        if (string.IsNullOrEmpty(key) || !key.All(char.IsAsciiHexDigitLower))
            throw new ArgumentException($"'{key}' is not a stage cache key (lower-case hexadecimal).", nameof(key));
    }

    private static bool TryRead(string file, Func<Stream, object> read, out object? value)
    {
        value = null;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            value = read(stream);
            return true;
        }
        catch (Exception e) when (e is OsimFormatException or InvalidDataException or JsonException or ArgumentException or EndOfStreamException)
        {
            LogService.Warn($"Simulation stage cache: {Path.GetFileName(file)} is damaged and will be computed again", e);
            TryDelete(file);
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Simulation stage cache: could not read {Path.GetFileName(file)}; it will be computed again", e);
            return false;
        }
    }

    private void Write(string file, Action<Stream> write)
    {
        var temp = file + "." + Guid.NewGuid().ToString("N") + TempExtension;
        try
        {
            Directory.CreateDirectory(Folder);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                write(stream);
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OsimFormatException)
        {
            LogService.Warn($"Simulation stage cache: could not store {Path.GetFileName(file)}", e);
            TryDelete(temp);
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Simulation stage cache: could not delete {Path.GetFileName(file)}", e);
        }
    }

    /// <summary>The keys held in memory only (for tests).</summary>
    internal IReadOnlyCollection<string> MemoryKeys => _memory.Keys.ToList();
}
