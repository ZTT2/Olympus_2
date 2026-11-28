using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>One row of a <see cref="NormalisedCtdiTable"/>: CTDIw per mAs of one rotation at a tube voltage, bowtie and phantom.</summary>
public sealed record NormalisedCtdiEntry(double Kv, string Bowtie, CtdiPhantomSize Phantom, double CtdiwMGyPerMas, double CentreMGyPerMas,
    double PeripheryMGyPerMas, double FreeInAirMGyPerMas);

/// <summary>
/// The per-unit table of normalised CTDIw (mGy/mAs) by kV, bowtie and CTDI phantom, made once by the dose run (<see cref="CtdiDose"/>)
/// and cached, so the UI can show a CTDIvol estimate at once (plan 6.5b). Between tabulated kV the value is interpolated linearly;
/// outside them it is held at the nearest end.
/// </summary>
public sealed record NormalisedCtdiTable(string Key, string UnitKeyAtVersion, double TotalCollimationMm, IReadOnlyList<NormalisedCtdiEntry> Entries)
{
    /// <summary>Normalised CTDIw (mGy/mAs) at <paramref name="kv"/> for <paramref name="bowtie"/> and <paramref name="phantom"/>.</summary>
    public double CtdiwMGyPerMas(double kv, string bowtie, CtdiPhantomSize phantom)
    {
        var rows = Entries.Where(e => e.Bowtie == bowtie && e.Phantom == phantom).OrderBy(e => e.Kv).ToList();
        if (rows.Count == 0) throw new KeyNotFoundException($"No CTDI entry for bowtie '{bowtie}' in {Ctdi.Label(phantom)}.");
        if (kv <= rows[0].Kv) return rows[0].CtdiwMGyPerMas;
        if (kv >= rows[^1].Kv) return rows[^1].CtdiwMGyPerMas;
        int i = rows.FindIndex(r => r.Kv >= kv);
        NormalisedCtdiEntry a = rows[i - 1], b = rows[i];
        return a.CtdiwMGyPerMas + (kv - a.Kv) / (b.Kv - a.Kv) * (b.CtdiwMGyPerMas - a.CtdiwMGyPerMas);
    }

    /// <summary>The CTDIvol estimate for a technique: normalised CTDIw × mAs per rotation / pitch, labelled with its phantom.</summary>
    public CtdiVolume Estimate(double kv, string bowtie, CtdiPhantomSize phantom, double mAsPerRotation, double pitch) =>
        new(Ctdi.Volume(CtdiwMGyPerMas(kv, bowtie, phantom) * mAsPerRotation, pitch), phantom);

    /// <summary>
    /// The cache key of a table: the unit's content hash (an edited definition under the same key and version gets a new table), tube
    /// voltages, bowties, collimation, run size, seed and the physics data version.
    /// </summary>
    public static string KeyFor(SimulatedUnitDefinition unit, IReadOnlyList<double> kvs, CtdiDoseOptions options) =>
        KeyFor(unit, kvs, options, null, null);

    /// <summary>The key of a table restricted to <paramref name="bowties"/> and <paramref name="phantoms"/> (null = every bowtie, both phantoms).</summary>
    public static string KeyFor(SimulatedUnitDefinition unit, IReadOnlyList<double> kvs, CtdiDoseOptions options, IReadOnlyList<string>? bowties,
        IReadOnlyList<CtdiPhantomSize>? phantoms)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(kvs);
        ArgumentNullException.ThrowIfNull(options);
        CtUnitParameters ct = unit.Ct ?? throw new ArgumentException($"Simulated unit '{unit.KeyAtVersion}' is not a CT unit.", nameof(unit));
        string kvText = string.Join(",", kvs.Select(k => k.ToString("R", CultureInfo.InvariantCulture)));
        return string.Create(CultureInfo.InvariantCulture,
            $"ctdi;{CtdiTables.AlgorithmVersion};{CtAcquisitionPipeline.UnitHash(unit)};kv={kvText};bowties={string.Join(",", bowties ?? ct.Bowties.Select(b => b.Name).ToList())};phantoms={string.Join(",", phantoms ?? CtdiTables.BothPhantoms)};nt={(options.TotalCollimationMm ?? CtdiDose.TotalCollimationMm(unit)):R};batches={options.Batches}x{options.Transport.HistoriesPerBatch};air={options.AirBatches};voxel={options.VoxelMm:R};bins={options.SpectrumBins};seed={options.Seed};sf={ScatteringFactorTables.Load().PayloadSha256};{PhysicsDataVersion.Value}{TransportSuffix(options.Transport)}");
    }

    /// <summary>
    /// The transport settings that change the result (cut-off, roulette, stationary exposure, primary only), empty when all are the defaults so
    /// that the keys of default runs stay as they were; the batch size is already in the key, threads and wave size do not change the result.
    /// </summary>
    private static string TransportSuffix(DoseSimulationOptions t)
    {
        var d = new DoseSimulationOptions();
        if (t.CutoffKeV == d.CutoffKeV && t.RouletteWeightFraction == d.RouletteWeightFraction && t.RouletteSurvival == d.RouletteSurvival
            && t.FullRotation == d.FullRotation && t.PrimaryOnly == d.PrimaryOnly) return "";
        return string.Create(CultureInfo.InvariantCulture, $";cut={t.CutoffKeV:R};rw={t.RouletteWeightFraction:R};rs={t.RouletteSurvival:R};rot={t.FullRotation};po={t.PrimaryOnly}");
    }
}

/// <summary>A store of normalised CTDI tables, keyed by <see cref="NormalisedCtdiTable.Key"/>.</summary>
public interface INormalisedCtdiCache
{
    /// <summary>The table stored under <paramref name="key"/>, or null.</summary>
    NormalisedCtdiTable? TryGet(string key);

    /// <summary>Stores <paramref name="table"/> under its key.</summary>
    void Put(NormalisedCtdiTable table);
}

/// <summary>An in-memory cache (per process).</summary>
public sealed class MemoryNormalisedCtdiCache : INormalisedCtdiCache
{
    private readonly ConcurrentDictionary<string, NormalisedCtdiTable> _tables = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public NormalisedCtdiTable? TryGet(string key) => _tables.TryGetValue(key, out NormalisedCtdiTable? t) ? t : null;

    /// <inheritdoc />
    public void Put(NormalisedCtdiTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _tables[table.Key] = table;
    }
}

/// <summary>A cache of JSON files <c>&lt;sha256(key)&gt;.ctdi.json</c> in a directory; a damaged or mismatched file is ignored.</summary>
public sealed class DirectoryNormalisedCtdiCache(string directory) : INormalisedCtdiCache
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <inheritdoc />
    public NormalisedCtdiTable? TryGet(string key)
    {
        string path = PathOf(key);
        if (!File.Exists(path)) return null;
        try
        {
            NormalisedCtdiTable? t = JsonSerializer.Deserialize<NormalisedCtdiTable>(File.ReadAllText(path), Json);
            return t is not null && t.Key == key && t.Entries is not null ? t : null;
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Put(NormalisedCtdiTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        Directory.CreateDirectory(directory);
        string path = PathOf(table.Key), tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp"; // unique: two writers of one key never share a file
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(table, Json));
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private string PathOf(string key) => Path.Combine(directory, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".ctdi.json");
}

/// <summary>Making and caching the normalised CTDI table of a simulated unit.</summary>
public static class CtdiTables
{
    /// <summary>Version of the dose-run algorithm inside every cache key; change it when the dose run's output changes for the same inputs.</summary>
    public const string AlgorithmVersion = "dose-1";

    /// <summary>Both CTDI phantoms, head first.</summary>
    public static IReadOnlyList<CtdiPhantomSize> BothPhantoms { get; } = [CtdiPhantomSize.Head16, CtdiPhantomSize.Body32];

    /// <summary>The unit's table for every bowtie × {CTDI 16, CTDI 32} × <paramref name="kvs"/>, from <paramref name="cache"/> or computed and stored.</summary>
    public static NormalisedCtdiTable GetOrCompute(SimulatedUnitDefinition unit, IReadOnlyList<double> kvs, INormalisedCtdiCache cache,
        CtdiDoseOptions? options = null, IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
        GetOrCompute(unit, kvs, cache, null, null, options, progress, cancellationToken);

    /// <summary>
    /// The unit's table for <paramref name="bowties"/> × <paramref name="phantoms"/> × <paramref name="kvs"/> (null = every bowtie, both
    /// phantoms; an acquisition asks for its own technique only, one dose run), from <paramref name="cache"/> or computed and stored.
    /// </summary>
    public static NormalisedCtdiTable GetOrCompute(SimulatedUnitDefinition unit, IReadOnlyList<double> kvs, INormalisedCtdiCache cache,
        IReadOnlyList<string>? bowties, IReadOnlyList<CtdiPhantomSize>? phantoms, CtdiDoseOptions? options = null, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cache);
        CtdiDoseOptions o = options ?? new CtdiDoseOptions();
        string key = NormalisedCtdiTable.KeyFor(unit, kvs, o, bowties, phantoms);
        if (cache.TryGet(key) is { } cached) return cached;
        NormalisedCtdiTable table = Compute(unit, kvs, bowties, phantoms ?? BothPhantoms, o, key, progress, cancellationToken);
        try
        {
            cache.Put(table);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a cache that cannot be written (read-only, locked) must not throw the finished Monte Carlo table away
        }
        return table;
    }

    private static NormalisedCtdiTable Compute(SimulatedUnitDefinition unit, IReadOnlyList<double> kvs, IReadOnlyList<string>? bowties,
        IReadOnlyList<CtdiPhantomSize> phantoms, CtdiDoseOptions o, string key, IProgress<double>? progress, CancellationToken ct)
    {
        CtUnitParameters u = unit.Ct!;
        var jobs = (from b in bowties ?? u.Bowties.Select(x => x.Name).ToList() from p in phantoms from kv in kvs select (b, p, kv)).ToList();
        var entries = new List<NormalisedCtdiEntry>();
        foreach (var (bowtie, phantom, kv) in jobs)
        {
            CtdiMeasurement m = CtdiDose.Measure(unit, kv, bowtie, phantom, o, null, ct);
            entries.Add(new NormalisedCtdiEntry(kv, bowtie, phantom, m.CtdiwMGyPerMas, m.Centre.MGyPerMas, m.PeripheryMeanMGyPerMas, m.FreeInAir.MGyPerMas));
            progress?.Report((double)entries.Count / jobs.Count);
        }
        return new NormalisedCtdiTable(key, unit.KeyAtVersion, o.TotalCollimationMm ?? CtdiDose.TotalCollimationMm(unit), entries);
    }
}
