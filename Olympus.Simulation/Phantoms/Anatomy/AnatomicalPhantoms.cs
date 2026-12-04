using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials.Tissues;

namespace Olympus.Simulation.Phantoms.Anatomy;

/// <summary>
/// The built-in anatomical phantoms by <c>key@version</c>, and their conversion to synthetic-phantom definitions the CT pipeline
/// images: one region per anatomy structure, solid <see cref="MeshSpec"/>, material <c>tissue-&lt;tissue key&gt;</c>, the structure's
/// priority (ties: the smaller structure wins, by its rank), optionally cropped to a z-range and centred (architecture D161).
/// </summary>
public static class AnatomicalPhantoms
{
    /// <summary><c>key@version</c> of the built-in adult male.</summary>
    public const string AdultMale = "bp3d-adult-male@1";

    /// <summary>Every built-in anatomical phantom's <c>key@version</c>.</summary>
    public static IReadOnlyList<string> Keys { get; } = [AdultMale];

    /// <summary>The anatomical phantom <paramref name="keyAtVersion"/>; throws <see cref="KeyNotFoundException"/> naming it when unknown.</summary>
    public static AnatomicalPhantom Get(string keyAtVersion) => keyAtVersion switch
    {
        AdultMale => AnatomicalPhantom.AdultMale,
        _ => throw new KeyNotFoundException($"Unknown anatomical phantom '{keyAtVersion}'. Known: {string.Join(", ", Keys)}."),
    };

    /// <summary>
    /// The anatomy point (LPS) <see cref="ToPhantomDefinition"/> moves to the origin for a crop of [<paramref name="zMinMm"/>,
    /// <paramref name="zMaxMm"/>]: the x, y centre of the structures it keeps and the mid z of the range clipped to them. A point p of the
    /// anatomy is at p − this in the radiograph's frame (the placement's y flip undoes the mesh's mirror).
    /// </summary>
    public static Vec3 CropCentre(AnatomicalPhantom anatomy, double zMinMm = double.NegativeInfinity, double zMaxMm = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        Box3 all = Box3.Empty;
        foreach (AnatomyStructure s in anatomy.Structures)
        {
            var (min, max) = s.Bounds;
            if (max.Z >= zMinMm && min.Z <= zMaxMm) all = all.Union(new Box3(min, max));
        }
        if (all.IsEmpty) throw new ArgumentException($"No structure of {anatomy.KeyAtVersion} lies between z = {zMinMm} and {zMaxMm} mm.");
        double z0 = Math.Max(zMinMm, all.Min.Z), z1 = Math.Min(zMaxMm, all.Max.Z);
        return new Vec3((all.Min.X + all.Max.X) / 2, (all.Min.Y + all.Max.Y) / 2, (z0 + z1) / 2);
    }

    /// <summary>
    /// A synthetic-phantom definition of <paramref name="anatomy"/>: the structures whose z-extent overlaps [<paramref name="zMinMm"/>,
    /// <paramref name="zMaxMm"/>] (whole structures, not cut), translated so the crop's centre (x, y of the body, mid z) is at the
    /// origin. Structure priorities are spread so that, at equal anatomy priority, the smaller structure wins.
    /// </summary>
    public static PhantomDefinition ToPhantomDefinition(AnatomicalPhantom anatomy, double zMinMm = double.NegativeInfinity,
        double zMaxMm = double.PositiveInfinity, string? key = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        if (!(zMaxMm > zMinMm)) throw new ArgumentException("The z-range must have zMax > zMin.");
        var chosen = new List<(int Index, AnatomyStructure S, double Volume)>();
        for (int i = 0; i < anatomy.Structures.Count; i++)
        {
            AnatomyStructure s = anatomy.Structures[i];
            var (min, max) = s.Bounds;
            if (max.Z >= zMinMm && min.Z <= zMaxMm) chosen.Add((i, s, s.VolumeMl));
        }
        if (chosen.Count == 0) throw new ArgumentException($"No structure of {anatomy.KeyAtVersion} lies between z = {zMinMm} and {zMaxMm} mm.");
        // Centre: body's x/y centre within the crop, mid z of the requested range clipped to the anatomy.
        Box3 all = chosen.Select(c => new Box3(c.S.Bounds.Min, c.S.Bounds.Max)).Aggregate(Box3.Empty, (a, b) => a.Union(b));
        double z0 = Math.Max(zMinMm, all.Min.Z), z1 = Math.Min(zMaxMm, all.Max.Z);
        var centre = new Vec3((all.Min.X + all.Max.X) / 2, (all.Min.Y + all.Max.Y) / 2, (z0 + z1) / 2);
        var shift = TransformSpec.At(-centre.X, centre.Y, -centre.Z); // y: the mesh is mirrored into the phantom frame (MeshSpec.LpsToPhantom)
        // Rank within each anatomy priority by volume: the smaller structure gets the higher region priority.
        var regions = chosen
            .OrderBy(c => c.S.Priority).ThenByDescending(c => c.Volume).ThenBy(c => c.Index)
            .Select((c, rank) => new PhantomRegion($"s{c.Index:D4}", new MeshSpec(anatomy.KeyAtVersion, c.Index) { Transform = shift },
                TissueClass.MaterialKeyPrefix + c.S.TissueKey, rank + 1))
            .ToList();
        bool cropped = double.IsFinite(zMinMm) || double.IsFinite(zMaxMm);
        string Mm(double z) => z < 0 ? $"m{-z:0}" : $"{z:0}";
        return new PhantomDefinition(1, key ?? anatomy.Key + (cropped ? $"-z{Mm(z0)}-{Mm(z1)}" : ""), anatomy.Version,
            name ?? (cropped ? $"Anatomical phantom, z {z0:0} to {z1:0} mm" : "Anatomical phantom"),
            $"{anatomy.KeyAtVersion}: {regions.Count} structures. {anatomy.SourceTag}",
            [new PhantomModule("anatomy", regions)]);
    }
}
