using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Olympus.Simulation.Io;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The stage cache on disk (glossary: Stage cache), in <c>SimulationCache/.stages/</c>: one content-addressed file per key
/// (the key is the SHA-256 of a stage's inputs, so a file never changes once written). Sinograms and reconstructed volumes
/// are .osim containers (<see cref="OsimFormat"/>, the volume as slices × rows "views" of one detector row), the detector
/// and scatter stages' results and the kernel calibration are .ostage files (<see cref="StageResultFormat"/>; the Monte Carlo
/// scatter is minutes of work, so it survives a restart), an HU calibration and a GPU set's result's producer
/// (<see cref="StageProducer"/>, under its own key) are JSON files; the small derived values with no file
/// form (beam, spectrum, beam-hardening corrections) are kept in a small in-memory cache, at most <see cref="MemoryCapBytes"/>,
/// least recently used out. A file is written to a temporary name and then renamed, so a reader never
/// sees half a file; a missing, damaged or unreadable entry is a miss (the stage is computed again) and a damaged file is
/// deleted. Writing is best effort: a failure is logged and the pipeline goes on.
/// <para>
/// The files are capped (<see cref="GlobalConfig.simulationStageCacheCapBytes"/>), least recently used first out: a read
/// touches the file's write time, and after each write the oldest files are deleted until the folder is under the cap,
/// except those a running job holds (<see cref="Hold"/>, a per-key count). Only acquisitions use this cache; a Preview
/// Image run keeps its stages in memory.
/// </para>
/// </summary>
public sealed class DiskStageCache : IStageCache
{
    /// <summary>The folder under the simulation cache; the dot keeps it apart from study folders (a Uid has no dots).</summary>
    public const string FolderName = ".stages";

    /// <summary>The ending of a file being written; one left by a run that stopped is swept at start-up (<see cref="SimulationStore.SweepStaging"/>).</summary>
    public const string TempExtension = ".tmp";

    private const string OsimExtension = ".osim";
    private const string StageExtension = ".ostage";

    /// <summary>Cap of the in-memory part (the derived values with no file form), bytes: 512 MB, our choice (they are a few MB each).</summary>
    public const long MemoryCapBytes = 512L * 1024 * 1024;
    private const string CalibrationExtension = ".hucal.json";

    /// <summary>Where a cached result was made (<see cref="StageProducer"/>): a small JSON file under its own key, beside the result's file.</summary>
    private const string ProducerExtension = ".producer.json";

    private const string SinogramKind = "sinogram";
    private const string VolumeKind = "ct-volume";

    private static readonly ConcurrentDictionary<string, DiskStageCache> Shared = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly InMemoryStageCache _memory;
    private readonly Func<long> _capBytes;

    /// <summary>Guards <see cref="_inUse"/> and eviction.</summary>
    private readonly Lock _gate = new();

    /// <summary>How many running jobs hold each key (<see cref="Hold"/>); a held entry is never evicted.</summary>
    private readonly Dictionary<string, int> _inUse = new(StringComparer.Ordinal);

    /// <summary>
    /// A cache whose files are in <paramref name="folder"/> (created on the first write), capped at <paramref name="capBytes"/>
    /// (read at each write; the app's setting <see cref="GlobalConfig.simulationStageCacheCapBytes"/> when null), with at most
    /// <paramref name="memoryCapBytes"/> (default <see cref="MemoryCapBytes"/>) of values that have no file form held in memory.
    /// </summary>
    public DiskStageCache(string folder, Func<long>? capBytes = null, long memoryCapBytes = MemoryCapBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = Path.GetFullPath(folder);
        _capBytes = capBytes ?? (() => GlobalConfig.simulationStageCacheCapBytes);
        _memory = new InMemoryStageCache(memoryCapBytes);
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
        if (_memory.TryGet(key, out var held))
        {
            value = held;
            return true;
        }

        foreach (var (extension, read) in FileForms)
        {
            var file = PathOf(key, extension);
            if (!File.Exists(file) || !TryRead(file, read, out value)) continue;
            Touch(file);
            return true;
        }

        return false;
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
            case StageProducer producer:
                Write(PathOf(key, ProducerExtension), s => JsonSerializer.Serialize(s, producer, Json));
                break;
            case var stage when StageResultFormat.Supports(stage):
                Write(PathOf(key, StageExtension), s => StageResultFormat.Write(s, stage));
                break;
            default:
                _memory.Set(key, value);
                return;
        }

        EvictToCap();
    }

    /// <summary>
    /// The cache as one job sees it: every entry the job reads or writes is held (never evicted) until the hold is disposed,
    /// when the job ends.
    /// </summary>
    public DiskStageCacheHold Hold() => new(this);

    /// <summary>The size of the cache files, bytes (files being written excluded).</summary>
    public long SizeBytes() => Entries().Sum(e => e.Bytes);

    /// <summary>Estimated bytes of the values held in memory (at most the memory cap).</summary>
    public long MemoryBytes => _memory.SizeBytes;

    // ------------------------------------------------------------------ the cap

    internal void Retain(string key)
    {
        lock (_gate) _inUse[key] = _inUse.GetValueOrDefault(key) + 1;
    }

    internal void Release(string key)
    {
        lock (_gate)
        {
            if (!_inUse.TryGetValue(key, out var count)) return;
            if (count <= 1) _inUse.Remove(key);
            else _inUse[key] = count - 1;
        }
    }

    /// <summary>Deletes the least recently used files that no job holds until the folder is at most the cap.</summary>
    private void EvictToCap()
    {
        lock (_gate)
        {
            var entries = Entries();
            var total = entries.Sum(e => e.Bytes);
            var cap = _capBytes();
            if (total <= cap) return;
            var evicted = 0;
            foreach (var entry in entries.OrderBy(e => e.LastUsedUtc).ThenBy(e => e.File, StringComparer.Ordinal))
            {
                if (total <= cap) break;
                if (_inUse.ContainsKey(entry.Key) || !TryDelete(entry.File)) continue;
                total -= entry.Bytes;
                evicted++;
            }

            if (evicted > 0) LogService.Info($"Simulation stage cache: evicted {evicted.ToString(System.Globalization.CultureInfo.InvariantCulture)} least recently used results to stay under the cap.");
        }
    }

    private sealed record Entry(string File, string Key, long Bytes, DateTime LastUsedUtc);

    /// <summary>The cache files (not those being written), each with its key (the name up to the first dot).</summary>
    private List<Entry> Entries()
    {
        var entries = new List<Entry>();
        if (!Directory.Exists(Folder)) return entries;
        foreach (var file in Directory.EnumerateFiles(Folder))
        {
            if (file.EndsWith(TempExtension, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var info = new FileInfo(file);
                entries.Add(new Entry(file, info.Name.Split('.')[0], info.Length, info.LastWriteTimeUtc));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Deleted or locked meanwhile: not counted.
            }
        }

        return entries;
    }

    /// <summary>A read marks the file as recently used (its write time; the content never changes). Best effort.</summary>
    private static void Touch(string file)
    {
        try
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Simulation stage cache: could not mark {Path.GetFileName(file)} as used", e);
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

    private static object ReadProducer(Stream stream) =>
        JsonSerializer.Deserialize<StageProducer>(stream, Json) is { Api: not null } producer ? producer : throw new InvalidDataException("An empty producer entry.");

    /// <summary>The file forms a key may have on disk, in the order <see cref="TryGet"/> looks for them.</summary>
    private static readonly (string Extension, Func<Stream, object> Read)[] FileForms =
        [(OsimExtension, ReadOsim), (StageExtension, StageResultFormat.Read), (CalibrationExtension, ReadCalibration), (ProducerExtension, ReadProducer)];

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

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Simulation stage cache: could not delete {Path.GetFileName(file)}", e);
            return false;
        }
    }

    /// <summary>The keys held in memory only (for tests).</summary>
    internal IReadOnlyCollection<string> MemoryKeys => _memory.Keys;
}

/// <summary>
/// One job's view of a <see cref="DiskStageCache"/> (<see cref="DiskStageCache.Hold"/>): every entry it reads or writes is
/// held, so the cap never evicts it, until <see cref="Dispose"/> (the job ended).
/// </summary>
public sealed class DiskStageCacheHold : IStageCache, IDisposable
{
    private readonly DiskStageCache _cache;
    private readonly HashSet<string> _held = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private bool _disposed;

    internal DiskStageCacheHold(DiskStageCache cache) => _cache = cache;

    /// <inheritdoc />
    public bool TryGet(string key, out object? value)
    {
        var hit = _cache.TryGet(key, out value);
        if (hit) Keep(key);
        return hit;
    }

    /// <inheritdoc />
    public void Set(string key, object value)
    {
        Keep(key);   // before the write, so the eviction the write starts never takes this entry
        _cache.Set(key, value);
    }

    /// <summary>The job ended: its entries may be evicted again.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var key in _held) _cache.Release(key);
            _held.Clear();
        }
    }

    private void Keep(string key)
    {
        lock (_gate)
        {
            if (_disposed || !_held.Add(key)) return;
            _cache.Retain(key);
        }
    }
}
