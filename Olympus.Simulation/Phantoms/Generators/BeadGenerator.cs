using static Olympus.Simulation.Phantoms.Generators.GeneratorMath;

namespace Olympus.Simulation.Phantoms.Generators;

/// <summary>
/// Beads (BBs): spheres of one diameter and material at named centres. Ids <c>prefix/name-point</c>, e.g. <c>m1/bb-12</c>;
/// minimum feature = the diameter (0.28 mm for the ACR tungsten carbide beads).
/// </summary>
public sealed record BeadGenerator(string ModulePrefix, string Name, double DiameterMm, string MaterialKey, IReadOnlyList<NamedPoint> Centres,
    int Priority) : ITestPatternGenerator
{
    /// <inheritdoc />
    public GeneratedRegions Generate()
    {
        CheckPositive(DiameterMm, nameof(DiameterMm));
        var regions = Centres.Select(p =>
        {
            var c = Round(p.CentreMm);
            return Region(Id(ModulePrefix, $"{Name}-{p.Name}"), new SphereSpec(Round(DiameterMm / 2.0)) { Transform = TransformSpec.At(c.X, c.Y, c.Z) },
                MaterialKey, Priority, DiameterMm);
        }).ToList();
        return new GeneratedRegions(regions, Round(DiameterMm));
    }
}
