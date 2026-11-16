using Olympus.Simulation.Io;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// A stage cache that keeps what the disk cache writes as stage files only as those bytes (a restart's view of the cache): a value
/// <see cref="StageResultFormat"/> stores comes back read from its bytes, any other value as it was set.
/// </summary>
internal sealed class StageFileCache : IStageCache
{
    private readonly Dictionary<string, object> _items = new(StringComparer.Ordinal);

    /// <summary>Keys whose value is held as stage file bytes.</summary>
    public IEnumerable<string> StageFileKeys => _items.Where(p => p.Value is byte[]).Select(p => p.Key);

    public bool TryGet(string key, out object? value)
    {
        if (!_items.TryGetValue(key, out object? v))
        {
            value = null;
            return false;
        }
        value = v is byte[] bytes ? StageResultFormat.Read(new MemoryStream(bytes)) : v;
        return true;
    }

    public void Set(string key, object value)
    {
        if (!StageResultFormat.Supports(value))
        {
            _items[key] = value;
            return;
        }
        using var stream = new MemoryStream();
        StageResultFormat.Write(stream, value);
        _items[key] = stream.ToArray();
    }

    /// <summary>A copy holding only the stage files (what survives a restart).</summary>
    public StageFileCache StageFilesOnly()
    {
        var copy = new StageFileCache();
        foreach (string key in StageFileKeys) copy._items[key] = _items[key];
        return copy;
    }
}
