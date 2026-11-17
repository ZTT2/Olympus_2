using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// A content-addressed cache of pipeline stage results: the key is the SHA-256 of exactly a stage's inputs (<see cref="StageKey"/>).
/// Cached values are shared and must be treated as immutable. The app's disk cache (Phase 4) implements the same interface.
/// </summary>
public interface IStageCache
{
    /// <summary>The cached value for <paramref name="key"/>, if any.</summary>
    bool TryGet(string key, out object? value);

    /// <summary>Stores <paramref name="value"/> under <paramref name="key"/>.</summary>
    void Set(string key, object value);
}

/// <summary>
/// An in-memory <see cref="IStageCache"/> (thread-safe), unbounded by default or capped at a size in bytes (<see cref="StageResultSize"/>),
/// least recently used first out; an entry larger than the cap is not kept.
/// </summary>
public sealed class InMemoryStageCache : IStageCache
{
    private readonly Dictionary<string, LinkedListNode<(string Key, object Value, long Bytes)>> _items = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Key, object Value, long Bytes)> _order = new(); // most recently used first
    private readonly Lock _gate = new();

    /// <summary>A cache of at most <paramref name="capBytes"/> bytes of entries (unbounded when null).</summary>
    public InMemoryStageCache(long? capBytes = null)
    {
        if (capBytes is <= 0) throw new ArgumentOutOfRangeException(nameof(capBytes), capBytes, "The cap must be positive.");
        CapBytes = capBytes;
    }

    /// <summary>The cap, bytes (null = unbounded).</summary>
    public long? CapBytes { get; }

    /// <summary>Number of cached entries.</summary>
    public int Count
    {
        get { lock (_gate) return _items.Count; }
    }

    /// <summary>Estimated bytes held (<see cref="StageResultSize.Bytes"/>).</summary>
    public long SizeBytes { get; private set; }

    /// <summary>The keys held, most recently used first.</summary>
    public IReadOnlyList<string> Keys
    {
        get { lock (_gate) return _order.Select(e => e.Key).ToList(); }
    }

    /// <inheritdoc />
    public bool TryGet(string key, out object? value)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(key, out var node))
            {
                value = null;
                return false;
            }
            _order.Remove(node);
            _order.AddFirst(node);
            value = node.Value.Value;
            return true;
        }
    }

    /// <inheritdoc />
    public void Set(string key, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        long bytes = StageResultSize.Bytes(value);
        lock (_gate)
        {
            Remove(key);
            if (CapBytes is { } cap && bytes > cap) return;
            _items[key] = _order.AddFirst((key, value, bytes));
            SizeBytes += bytes;
            while (CapBytes is { } c && SizeBytes > c && _order.Last is { } oldest) Remove(oldest.Value.Key);
        }
    }

    private void Remove(string key)
    {
        if (!_items.Remove(key, out var node)) return;
        _order.Remove(node);
        SizeBytes -= node.Value.Bytes;
    }
}

/// <summary>
/// Where a cached stage result was made (its fingerprint's back end and API), kept in the stage cache beside the result under
/// <see cref="KeyFor"/> (the stage key itself is unchanged), so a cache hit reports the producer, not the operator that asks for it: a
/// result a GPU set made on the CPU after a fallback stays CPU. A result cached without one reads as before (the operator the key names).
/// </summary>
public sealed record StageProducer(Compute.ComputeBackend Backend, string Api)
{
    /// <summary>The cache key of the producer of the result cached under <paramref name="stageKey"/>.</summary>
    public static string KeyFor(string stageKey) => StageKey.Sha256("producer\n" + stageKey);
}

/// <summary>Estimated memory of a stage cache entry, bytes: the arrays of the known results, a nominal size for the small derived values.</summary>
public static class StageResultSize
{
    /// <summary>Nominal size of a value of no known form (beam, spectrum, beam-hardening corrections: tables of at most a few MB).</summary>
    public const long OtherBytes = 4L * 1024 * 1024;

    /// <summary>The estimate for <paramref name="value"/>.</summary>
    public static long Bytes(object value) => value switch
    {
        Physics.Ct.Sinogram s => s.Values.LongLength * sizeof(float) + s.RowZMm.Count * sizeof(double),
        Compute.DetectedSinogram d => Bytes(d.Mean) + d.Quanta.SizeBytes,
        ScatterStageResult r => Bytes(r.Signal) + r.Rotations.Sum(x => Estimate(x.Estimate)),
        Physics.Ct.CtImageVolume v => v.Hu.LongLength * sizeof(float),
        Physics.Ct.HuCalibration or ScatterKernelCalibration or Physics.Ct.ReconKernels.KernelCalibration or Physics.Ct.ReconKernels.KernelCalibrationState
            or Physics.Ct.IrWaterCheckResult or StageProducer => 1024,
        _ => OtherBytes,
    };

    private static long Estimate(Physics.Transport.CtScatterResult e) =>
        2L * e.Views * e.Bins1 * e.Bins2 * sizeof(double) + e.Views * (2L * sizeof(double) + sizeof(long));
}

/// <summary>
/// Builds a stage key: named parts appended as "name=value" lines (invariant culture, doubles round-trip), hashed with SHA-256 and
/// written as lower-case hex. The upstream stage's key is one of the parts, so a key covers every input up the chain. Every key starts with
/// the stage name and the library's <see cref="PhysicsDataVersion"/>, so results cached by an older physics version are never reused.
/// </summary>
public sealed class StageKey
{
    private readonly StringBuilder _text = new();

    /// <summary>Starts the key of stage <paramref name="stage"/>.</summary>
    public StageKey(string stage) => Add("stage", stage).Add("physics", PhysicsDataVersion.Value);

    /// <summary>Adds a text part.</summary>
    public StageKey Add(string name, string? value)
    {
        _text.Append(name).Append('=').Append(value ?? "<null>").Append('\n');
        return this;
    }

    /// <summary>Adds a number part.</summary>
    public StageKey Add(string name, double value) => Add(name, value.ToString("R", CultureInfo.InvariantCulture));

    /// <summary>Adds an integer part.</summary>
    public StageKey Add(string name, long value) => Add(name, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Adds a list of numbers.</summary>
    public StageKey Add(string name, IEnumerable<double> values) =>
        Add(name, string.Join(",", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));

    /// <summary>The canonical text that is hashed (for diagnostics).</summary>
    public string Text => _text.ToString();

    /// <summary>The SHA-256 of <see cref="Text"/> (UTF-8), lower-case hex.</summary>
    public string Hash() => Sha256(Text);

    /// <summary>SHA-256 of a UTF-8 string, lower-case hex.</summary>
    public static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
