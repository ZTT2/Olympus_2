using System.Globalization;
using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Generators;

/// <summary>The read-only regions a test-pattern generator made, with the smallest feature size among them (mm).</summary>
public sealed record GeneratedRegions(IReadOnlyList<PhantomRegion> Regions, double MinFeatureMm);

/// <summary>A test-pattern generator: a few parameters in, read-only phantom regions out (ids prefixed by the module, e.g. <c>m1/</c>).</summary>
public interface ITestPatternGenerator
{
    /// <summary>Makes the regions.</summary>
    GeneratedRegions Generate();
}

/// <summary>A named point in the phantom frame (mm).</summary>
public sealed record NamedPoint(string Name, Vec3 CentreMm);

/// <summary>Helpers shared by the test-pattern generators.</summary>
public static class GeneratorMath
{
    /// <summary>Decimal places kept for generated lengths in mm (1 nm), so the JSON stays readable and stable.</summary>
    public const int MmDecimals = 6;

    /// <summary>Degrees per clock hour.</summary>
    private const double DegPerHour = 30.0;

    /// <summary>Angle of 12 o'clock, degrees counter-clockwise from +x.</summary>
    private const double TwelveOClockDeg = 90.0;

    /// <summary>Angle (degrees counter-clockwise from +x, +y up) of a clock position: 12 → 90°, 3 → 0°, 6 → −90°, 9 → −180°.</summary>
    public static double ClockDeg(double hours) => TwelveOClockDeg - DegPerHour * hours;

    /// <summary>Point at <paramref name="radiusMm"/> and <paramref name="angleDeg"/> (counter-clockwise from +x) at height z (mm), rounded.</summary>
    public static Vec3 Polar(double radiusMm, double angleDeg, double zMm) => Round(new Vec3(
        radiusMm * Math.Cos(angleDeg * TransformSpec.DegToRad), radiusMm * Math.Sin(angleDeg * TransformSpec.DegToRad), zMm));

    /// <summary>Rounds a length to <see cref="MmDecimals"/> places.</summary>
    public static double Round(double mm) => Math.Round(mm, MmDecimals, MidpointRounding.ToEven) + 0.0;

    /// <summary>Rounds each component to <see cref="MmDecimals"/> places.</summary>
    public static Vec3 Round(Vec3 v) => new(Round(v.X), Round(v.Y), Round(v.Z));

    /// <summary>Region id <c>prefix/name</c>; the prefix is the module's id, e.g. <c>m1</c>.</summary>
    public static string Id(string modulePrefix, string name)
    {
        if (string.IsNullOrWhiteSpace(modulePrefix) || modulePrefix.Contains('/'))
            throw new ArgumentException("A module prefix is a short id without '/', e.g. 'm1'.", nameof(modulePrefix));
        return $"{modulePrefix}/{name}";
    }

    /// <summary>Invariant short number text for ids, e.g. 2 → "2", 0.28 → "0.28".</summary>
    public static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A generated region (read-only) with its declared minimum feature size.</summary>
    public static PhantomRegion Region(string id, SolidSpec solid, string materialKey, int priority, double minFeatureMm) =>
        new(id, solid, materialKey, priority) { IsGenerated = true, MinFeatureMm = Round(minFeatureMm) };

    /// <summary>Throws when <paramref name="value"/> is not a positive finite number.</summary>
    public static void CheckPositive(double value, string name)
    {
        if (!(value > 0.0 && double.IsFinite(value))) throw new ArgumentOutOfRangeException(name, value, "Must be positive.");
    }
}
