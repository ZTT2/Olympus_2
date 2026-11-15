using Olympus.Simulation.Geometry;
using static Olympus.Simulation.Phantoms.Generators.GeneratorMath;

namespace Olympus.Simulation.Phantoms.Generators;

/// <summary>
/// Wire ramp: a row of thin straight wires along x, each wire lying along y, stepping <see cref="ZStepMm"/> in z per wire so a slice
/// shows (slice width / step) wires. Wire i (0-based) is at centre + ((i − c) · spacing, 0, (i − c) · z step) with c = (n − 1)/2.
/// Ids <c>prefix/name-wire-1</c> …; minimum feature = the wire diameter.
/// </summary>
public sealed record WireRampGenerator(string ModulePrefix, string Name, Vec3 CentreMm, int WireCount, double WireDiameterMm,
    double InPlaneSpacingMm, double WireLengthMm, double ZStepMm, string MaterialKey, int Priority) : ITestPatternGenerator
{
    /// <summary>z step per wire, mm (ACR 2004 testing instructions: wires visible in 0.5 mm z increments; verified).</summary>
    public const double AcrZStepMm = 0.5;

    /// <summary>Wire diameter, mm. ASSUMED: the ACR documents do not give it; replace from the user's scans.</summary>
    public const double AssumedWireDiameterMm = 0.25;

    /// <summary>In-plane spacing between wires, mm. ASSUMED: not in the ACR documents; replace from the user's scans.</summary>
    public const double AssumedInPlaneSpacingMm = 1.0;

    /// <summary>Length of each wire, mm. ASSUMED: not in the ACR documents; replace from the user's scans.</summary>
    public const double AssumedWireLengthMm = 4.0;

    /// <summary>Wires per ramp. ASSUMED: 31 wires cover ±7.5 mm in z at 0.5 mm per wire.</summary>
    public const int AssumedWireCount = 31;

    /// <summary>Wire material. ASSUMED: the ACR documents do not name it.</summary>
    public const string AssumedWireMaterialKey = "aluminium-6061";

    /// <summary>Quarter turn, degrees: turns a z-axis cylinder to lie along y.</summary>
    private const double QuarterTurnDeg = 90.0;

    /// <inheritdoc />
    public GeneratedRegions Generate()
    {
        CheckPositive(WireDiameterMm, nameof(WireDiameterMm));
        CheckPositive(WireLengthMm, nameof(WireLengthMm));
        if (WireCount < 1) throw new ArgumentOutOfRangeException(nameof(WireCount), WireCount, "A ramp needs at least one wire.");
        var regions = new List<PhantomRegion>(WireCount);
        double c = (WireCount - 1) / 2.0;
        for (int i = 0; i < WireCount; i++)
        {
            Vec3 p = Round(CentreMm + new Vec3((i - c) * InPlaneSpacingMm, 0.0, (i - c) * ZStepMm));
            var wire = CylinderSpec.Circular(Round(WireDiameterMm), Round(WireLengthMm),
                new TransformSpec(p, new Vec3(1, 0, 0), QuarterTurnDeg));
            regions.Add(Region(Id(ModulePrefix, $"{Name}-wire-{i + 1}"), wire, MaterialKey, Priority, WireDiameterMm));
        }
        return new GeneratedRegions(regions, Round(WireDiameterMm));
    }
}
