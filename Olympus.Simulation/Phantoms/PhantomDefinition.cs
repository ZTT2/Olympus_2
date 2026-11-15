using System.Text.Json.Serialization;

namespace Olympus.Simulation.Phantoms;

/// <summary>
/// One solid of a synthetic phantom with a material key and a priority (higher wins where solids overlap; on a tie the region listed
/// later wins). Coordinates are the phantom frame in mm: x to the viewer's right and y up on an HFS axial display, z along the
/// phantom's axis (for the ACR phantom, from module 1 towards module 4).
/// </summary>
public sealed record PhantomRegion(string Id, SolidSpec Solid, string MaterialKey, int Priority)
{
    /// <summary>True for a read-only region made by a test-pattern generator.</summary>
    public bool IsGenerated { get; init; }

    /// <summary>Smallest feature of the region (mm), e.g. a bar width or bead diameter; null when not declared.</summary>
    public double? MinFeatureMm { get; init; }

    /// <summary>Multiplier on the material density (null means 1); feeds the voxel grid's density-scale volume.</summary>
    public double? DensityScale { get; init; }

    /// <summary>The density scale with the default applied.</summary>
    [JsonIgnore]
    public double EffectiveDensityScale => DensityScale ?? 1.0;
}

/// <summary>
/// How a synthetic phantom was made with the generator parameters form: the <c>key@version</c> of the built-in it is based on and the
/// parameter values as invariant text, keyed by parameter id (<see cref="Generators.GeneratorParameter.Id"/>).
/// </summary>
public sealed record PhantomGeneratorRecipe(string BasedOn, IReadOnlyDictionary<string, string> Values);

/// <summary>A named group of phantom regions, e.g. one 40 mm module of the ACR CT phantom.</summary>
public sealed record PhantomModule(string Name, IReadOnlyList<PhantomRegion> Regions);

/// <summary>
/// A synthetic phantom: identity (<c>key@version</c>), description and modules of regions. Space not covered by any region is
/// <see cref="WorldMaterialKey"/> (air by default).
/// </summary>
public sealed record PhantomDefinition(int SchemaVersion, string Key, int Version, string Name, string Description, IReadOnlyList<PhantomModule> Modules)
{
    /// <summary>Material outside every region.</summary>
    public string WorldMaterialKey { get; init; } = "air-dry";

    /// <summary>
    /// For a synthetic phantom made with the generator parameters form: the built-in it was copied from and the values entered
    /// (<see cref="Generators.ParametricPhantoms"/>), so the form can open it again; null for a built-in (and left out of its JSON).
    /// </summary>
    public PhantomGeneratorRecipe? Generator { get; init; }

    /// <summary>The registry key, <c>key@version</c>.</summary>
    [JsonIgnore]
    public string KeyAtVersion => $"{Key}@{Version}";

    /// <summary>Every region in declaration order (module by module).</summary>
    [JsonIgnore]
    public IEnumerable<PhantomRegion> AllRegions => Modules.SelectMany(m => m.Regions);

    /// <summary>Checks identity, unique region ids and value ranges; throws <see cref="InvalidDataException"/> naming the problem.</summary>
    public void Validate()
    {
        RegistryKeys.CheckKey(Key, Version, "synthetic phantom");
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidDataException($"Synthetic phantom '{KeyAtVersion}' has no name.");
        if (Modules is null || Modules.Count == 0) throw new InvalidDataException($"Synthetic phantom '{KeyAtVersion}' has no modules.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (PhantomModule module in Modules)
        {
            if (module.Regions is null) throw new InvalidDataException($"Module '{module.Name}' of '{KeyAtVersion}' has no region list.");
            foreach (PhantomRegion r in module.Regions)
            {
                if (string.IsNullOrWhiteSpace(r.Id)) throw new InvalidDataException($"A region of module '{module.Name}' has no id.");
                if (!ids.Add(r.Id)) throw new InvalidDataException($"Region id '{r.Id}' appears twice in '{KeyAtVersion}'.");
                if (r.Solid is null) throw new InvalidDataException($"Region '{r.Id}' has no solid.");
                if (string.IsNullOrWhiteSpace(r.MaterialKey)) throw new InvalidDataException($"Region '{r.Id}' has no material key.");
                if (r.MinFeatureMm is { } f && !(f > 0.0)) throw new InvalidDataException($"Region '{r.Id}' has a non-positive minimum feature size.");
                if (!(r.EffectiveDensityScale > 0.0)) throw new InvalidDataException($"Region '{r.Id}' has a non-positive density scale.");
            }
        }
    }

    /// <summary>Checks that every material key (regions and world) resolves; throws <see cref="KeyNotFoundException"/> naming the key and region.</summary>
    public void ValidateMaterials(Materials.PhantomMaterialLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        if (!library.Contains(WorldMaterialKey))
            throw new KeyNotFoundException($"Unknown phantom material '{WorldMaterialKey}' (world material of '{KeyAtVersion}').");
        foreach (PhantomRegion r in AllRegions)
            if (!library.Contains(r.MaterialKey))
                throw new KeyNotFoundException($"Unknown phantom material '{r.MaterialKey}' (region '{r.Id}' of '{KeyAtVersion}').");
    }
}
