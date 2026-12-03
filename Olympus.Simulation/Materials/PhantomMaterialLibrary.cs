namespace Olympus.Simulation.Materials;

/// <summary>
/// Resolves phantom material keys: the built-ins (<see cref="BuiltInMaterials"/> and <see cref="CtPhantomMaterials"/>) plus overrides,
/// which replace a built-in of the same key or add a new key.
/// </summary>
public sealed class PhantomMaterialLibrary
{
    private readonly Dictionary<string, PhantomMaterial> _byKey = new(StringComparer.Ordinal);

    /// <summary>Creates a library of the built-ins with <paramref name="overrides"/> applied (later overrides win).</summary>
    public PhantomMaterialLibrary(IEnumerable<PhantomMaterial>? overrides = null)
    {
        foreach (PhantomMaterial m in BuiltInMaterials.All.Concat(CtPhantomMaterials.All)) _byKey.Add(m.Key, m);
        // Tissue classes of the tissue library, keys tissue-<key> (D159), for anatomical phantoms.
        foreach (PhantomMaterial m in Tissues.TissueLibrary.BuiltIn.AsPhantomMaterials()) _byKey.Add(m.Key, m);
        foreach (PhantomMaterial m in overrides ?? []) _byKey[m.Key] = m;
    }

    /// <summary>The library with only the built-ins.</summary>
    public static PhantomMaterialLibrary BuiltIn { get; } = new();

    /// <summary>Every key, sorted.</summary>
    public IReadOnlyList<string> Keys => _byKey.Keys.Order(StringComparer.Ordinal).ToList();

    /// <summary>True when <paramref name="key"/> resolves.</summary>
    public bool Contains(string key) => _byKey.ContainsKey(key);

    /// <summary>The material with <paramref name="key"/>; throws <see cref="KeyNotFoundException"/> naming the key when it is unknown.</summary>
    public PhantomMaterial Resolve(string key) =>
        _byKey.TryGetValue(key, out PhantomMaterial? m) ? m
            : throw new KeyNotFoundException($"Unknown phantom material '{key}'. Known materials: {string.Join(", ", Keys)}.");
}
