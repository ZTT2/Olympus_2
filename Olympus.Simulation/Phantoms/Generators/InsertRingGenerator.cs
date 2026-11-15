using static Olympus.Simulation.Phantoms.Generators.GeneratorMath;

namespace Olympus.Simulation.Phantoms.Generators;

/// <summary>One insert of an insert ring: name (used in the id), angle (degrees counter-clockwise from +x) and material key.</summary>
public sealed record RingInsert(string Name, double AngleDeg, string MaterialKey);

/// <summary>
/// Insert ring: cylinders of one diameter and depth along z, centred at <see cref="CentreZMm"/>, on a ring of
/// <see cref="RingRadiusMm"/>, each with its own material. Ids <c>prefix/insert-name</c>; minimum feature = the diameter.
/// </summary>
public sealed record InsertRingGenerator(string ModulePrefix, double CentreZMm, double RingRadiusMm, double DiameterMm, double DepthMm,
    IReadOnlyList<RingInsert> Inserts, int Priority) : ITestPatternGenerator
{
    /// <inheritdoc />
    public GeneratedRegions Generate()
    {
        CheckPositive(DiameterMm, nameof(DiameterMm));
        CheckPositive(DepthMm, nameof(DepthMm));
        var regions = Inserts.Select(ins =>
        {
            var c = Polar(RingRadiusMm, ins.AngleDeg, CentreZMm);
            return Region(Id(ModulePrefix, $"insert-{ins.Name}"),
                CylinderSpec.Circular(Round(DiameterMm), Round(DepthMm), TransformSpec.At(c.X, c.Y, c.Z)), ins.MaterialKey, Priority, DiameterMm);
        }).ToList();
        return new GeneratedRegions(regions, Round(DiameterMm));
    }
}
