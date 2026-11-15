using System.Collections.Concurrent;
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

/// <summary>An in-memory <see cref="IStageCache"/> (thread-safe, unbounded).</summary>
public sealed class InMemoryStageCache : IStageCache
{
    private readonly ConcurrentDictionary<string, object> _items = new(StringComparer.Ordinal);

    /// <summary>Number of cached entries.</summary>
    public int Count => _items.Count;

    /// <inheritdoc />
    public bool TryGet(string key, out object? value)
    {
        bool hit = _items.TryGetValue(key, out object? v);
        value = v;
        return hit;
    }

    /// <inheritdoc />
    public void Set(string key, object value) => _items[key] = value;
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
