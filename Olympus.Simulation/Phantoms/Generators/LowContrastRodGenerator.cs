using static Olympus.Simulation.Phantoms.Generators.GeneratorMath;

namespace Olympus.Simulation.Phantoms.Generators;

/// <summary>One rod cluster: rod diameter (mm), cluster angle (degrees counter-clockwise from +x) and number of rods.</summary>
public sealed record RodCluster(double DiameterMm, double AngleDeg, int RodCount);

/// <summary>
/// Low-contrast rod clusters: each cluster is an arc of rods on a ring of <see cref="RingRadiusMm"/>, centred on its angle, with the
/// gap between neighbouring rods equal to the rod diameter (centre-to-centre chord = 2 × diameter). Rods run along z for
/// <see cref="LengthMm"/>, centred at <see cref="CentreZMm"/>. All rods use <see cref="MaterialKey"/> (fitted to a contrast later).
/// Ids <c>prefix/rod-2mm-1</c> … (a single-rod cluster is <c>prefix/rod-25mm</c>); minimum feature = the smallest diameter.
/// </summary>
public sealed record LowContrastRodGenerator(string ModulePrefix, double CentreZMm, double LengthMm, double RingRadiusMm, string MaterialKey,
    IReadOnlyList<RodCluster> Clusters, int Priority) : ITestPatternGenerator
{
    /// <summary>Gap between rods as a multiple of the rod diameter (ACR 2004 testing instructions: gap = diameter).</summary>
    public const double GapPerDiameter = 1.0;

    /// <inheritdoc />
    public GeneratedRegions Generate()
    {
        CheckPositive(LengthMm, nameof(LengthMm));
        CheckPositive(RingRadiusMm, nameof(RingRadiusMm));
        var regions = new List<PhantomRegion>();
        foreach (RodCluster cluster in Clusters)
        {
            CheckPositive(cluster.DiameterMm, nameof(cluster.DiameterMm));
            if (cluster.RodCount < 1) throw new ArgumentOutOfRangeException(nameof(Clusters), cluster.RodCount, "A cluster needs at least one rod.");
            double chord = cluster.DiameterMm * (1.0 + GapPerDiameter);
            double stepDeg = 2.0 * Math.Asin(chord / (2.0 * RingRadiusMm)) / TransformSpec.DegToRad;
            for (int k = 0; k < cluster.RodCount; k++)
            {
                double angle = cluster.AngleDeg - (k - (cluster.RodCount - 1) / 2.0) * stepDeg; // rod 1 first going clockwise
                var c = Polar(RingRadiusMm, angle, CentreZMm);
                string name = cluster.RodCount == 1 ? $"rod-{Num(cluster.DiameterMm)}mm" : $"rod-{Num(cluster.DiameterMm)}mm-{k + 1}";
                regions.Add(Region(Id(ModulePrefix, name), CylinderSpec.Circular(Round(cluster.DiameterMm), Round(LengthMm),
                    TransformSpec.At(c.X, c.Y, c.Z)), MaterialKey, Priority, cluster.DiameterMm));
            }
        }
        return new GeneratedRegions(regions, Round(Clusters.Min(c => c.DiameterMm)));
    }
}
