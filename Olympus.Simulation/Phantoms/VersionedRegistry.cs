using System.Reflection;

namespace Olympus.Simulation.Phantoms;

/// <summary>
/// Read-only registry of definitions keyed <c>key@version</c>. Several versions of one key live side by side: old versions are kept for
/// ever so saved studies keep resolving.
/// </summary>
public sealed class VersionedRegistry<T> where T : class
{
    private readonly SortedDictionary<string, SortedDictionary<int, T>> _byKey = new(StringComparer.Ordinal);
    private readonly string _what;

    /// <summary>Creates a registry; throws <see cref="InvalidDataException"/> when a <c>key@version</c> appears twice.</summary>
    public VersionedRegistry(IEnumerable<T> items, Func<T, string> key, Func<T, int> version, string what)
    {
        _what = what;
        foreach (T item in items)
        {
            string k = key(item);
            int v = version(item);
            if (!_byKey.TryGetValue(k, out var versions)) _byKey[k] = versions = [];
            if (!versions.TryAdd(v, item)) throw new InvalidDataException($"The {what} '{k}@{v}' is defined twice.");
        }
    }

    /// <summary>Every <c>key@version</c>, sorted by key then version.</summary>
    public IReadOnlyList<string> KeysAtVersion => _byKey.SelectMany(p => p.Value.Keys.Select(v => $"{p.Key}@{v}")).ToList();

    /// <summary>The versions of <paramref name="key"/>, ascending (empty when unknown).</summary>
    public IReadOnlyList<int> Versions(string key) => _byKey.TryGetValue(key, out var v) ? v.Keys.ToList() : [];

    /// <summary>The definition for <c>key@version</c>; throws <see cref="KeyNotFoundException"/> naming it when unknown.</summary>
    public T Get(string keyAtVersion)
    {
        var (key, version) = RegistryKeys.Parse(keyAtVersion);
        return Get(key, version);
    }

    /// <summary>The definition for <paramref name="key"/> at <paramref name="version"/>; throws <see cref="KeyNotFoundException"/> when unknown.</summary>
    public T Get(string key, int version) =>
        _byKey.TryGetValue(key, out var versions) && versions.TryGetValue(version, out T? item) ? item
            : throw new KeyNotFoundException($"Unknown {_what} '{key}@{version}'. Known: {string.Join(", ", KeysAtVersion)}.");

    /// <summary>The newest version of <paramref name="key"/>; throws <see cref="KeyNotFoundException"/> when unknown.</summary>
    public T Latest(string key) =>
        _byKey.TryGetValue(key, out var versions) ? versions.Values.Last()
            : throw new KeyNotFoundException($"Unknown {_what} '{key}'. Known: {string.Join(", ", KeysAtVersion)}.");
}

/// <summary>The built-in synthetic phantoms and simulated units, read from the embedded JSON resources.</summary>
public static class BuiltInDefinitions
{
    /// <summary>Embedded-resource prefix of the built-in phantoms (Resources/phantoms/*.json).</summary>
    public const string PhantomResourcePrefix = "Olympus.Simulation.Resources.phantoms.";

    /// <summary>Embedded-resource prefix of the built-in simulated units (Resources/units/*.json).</summary>
    public const string UnitResourcePrefix = "Olympus.Simulation.Resources.units.";

    private static readonly Lazy<VersionedRegistry<PhantomDefinition>> PhantomRegistry = new(() =>
        new VersionedRegistry<PhantomDefinition>(ReadAll(PhantomResourcePrefix).Select(PhantomJson.Read), p => p.Key, p => p.Version, "synthetic phantom"));

    private static readonly Lazy<VersionedRegistry<SimulatedUnitDefinition>> UnitRegistry = new(() =>
        new VersionedRegistry<SimulatedUnitDefinition>(ReadAll(UnitResourcePrefix).Select(SimulatedUnitJson.Read), u => u.Key, u => u.Version, "simulated unit"));

    /// <summary>The built-in synthetic phantoms.</summary>
    public static VersionedRegistry<PhantomDefinition> Phantoms => PhantomRegistry.Value;

    /// <summary>The built-in simulated units.</summary>
    public static VersionedRegistry<SimulatedUnitDefinition> Units => UnitRegistry.Value;

    /// <summary>The text of one embedded resource by its logical name, e.g. <c>Olympus.Simulation.Resources.phantoms.acr-ct-464.json</c>.</summary>
    public static string ReadResource(string logicalName)
    {
        using Stream s = typeof(BuiltInDefinitions).Assembly.GetManifestResourceStream(logicalName)
            ?? throw new FileNotFoundException($"Embedded resource '{logicalName}' is missing.");
        using var reader = new StreamReader(s);
        return reader.ReadToEnd();
    }

    private static IEnumerable<string> ReadAll(string prefix)
    {
        Assembly asm = typeof(BuiltInDefinitions).Assembly;
        return asm.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(ReadResource)
            .ToList();
    }
}
