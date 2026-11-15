using Olympus.Simulation.Geometry;
using static Olympus.Simulation.Phantoms.Generators.GeneratorMath;

namespace Olympus.Simulation.Phantoms.Generators;

/// <summary>One bar pattern: spatial frequency (line pairs per cm) and position angle on the ring (degrees counter-clockwise from +x).</summary>
public sealed record BarPattern(double LinePairsPerCm, double AngleDeg);

/// <summary>
/// Bar patterns: a square of <see cref="SquareMaterialKey"/> (edge <see cref="SquareSizeMm"/>) per pattern on a ring, turned by
/// <see cref="SquareTurnDeg"/> relative to the radial direction, holding bars of <see cref="BarMaterialKey"/>. Bar width = gap =
/// 1/(2f) (12 lp/cm → 0.417 mm). Bars run the full square edge, parallel to one pair of edges, and fill the square: n = the most bars
/// with (2n − 1) widths ≤ the edge, centred. Squares and bars span z from <see cref="ZStartMm"/> for <see cref="DepthMm"/>.
/// Ids <c>prefix/bars-12lpcm</c> (square) and <c>prefix/bars-12lpcm-bar-1</c> …; bars sit one priority above their square.
/// </summary>
public sealed record BarPatternGenerator(string ModulePrefix, double ZStartMm, double DepthMm, double RingRadiusMm, double SquareSizeMm,
    double SquareTurnDeg, string SquareMaterialKey, string BarMaterialKey, IReadOnlyList<BarPattern> Patterns, int Priority) : ITestPatternGenerator
{
    /// <summary>Millimetres per centimetre.</summary>
    private const double MmPerCm = 10.0;

    /// <summary>Slack for the bar count so an exact fit (e.g. 8 bars of 1 mm in 15 mm) is not lost to rounding.</summary>
    private const double CountSlack = 1e-9;

    /// <summary>Bar (and gap) width in mm for <paramref name="linePairsPerCm"/>: 1/(2f).</summary>
    public static double BarWidthMm(double linePairsPerCm) => MmPerCm / (2.0 * linePairsPerCm);

    /// <summary>Number of bars that fill a square of <paramref name="squareSizeMm"/>: the largest n with (2n − 1) w ≤ edge.</summary>
    public static int BarsPerSquare(double linePairsPerCm, double squareSizeMm) =>
        (int)Math.Floor((squareSizeMm / BarWidthMm(linePairsPerCm) + 1.0) / 2.0 + CountSlack);

    /// <inheritdoc />
    public GeneratedRegions Generate()
    {
        CheckPositive(DepthMm, nameof(DepthMm));
        CheckPositive(SquareSizeMm, nameof(SquareSizeMm));
        var regions = new List<PhantomRegion>();
        double zc = ZStartMm + DepthMm / 2.0;
        foreach (BarPattern p in Patterns)
        {
            CheckPositive(p.LinePairsPerCm, nameof(p.LinePairsPerCm));
            double w = BarWidthMm(p.LinePairsPerCm);
            int n = BarsPerSquare(p.LinePairsPerCm, SquareSizeMm);
            if (n < 1) throw new ArgumentOutOfRangeException(nameof(Patterns), p.LinePairsPerCm, "The square is too small for one bar.");
            double turn = p.AngleDeg + SquareTurnDeg;
            Vec3 centre = Polar(RingRadiusMm, p.AngleDeg, zc);
            string baseName = $"bars-{Num(p.LinePairsPerCm)}lpcm";
            regions.Add(Region(Id(ModulePrefix, baseName), new BoxSpec(Round(new Vec3(SquareSizeMm, SquareSizeMm, DepthMm)))
                { Transform = TransformSpec.RotZ(turn, centre.X, centre.Y, centre.Z) }, SquareMaterialKey, Priority, w));
            double cos = Math.Cos(turn * TransformSpec.DegToRad), sin = Math.Sin(turn * TransformSpec.DegToRad);
            for (int i = 0; i < n; i++)
            {
                double u = (i - (n - 1) / 2.0) * 2.0 * w; // offset across the bars, in the square's local x
                Vec3 c = Round(new Vec3(centre.X + u * cos, centre.Y + u * sin, centre.Z));
                regions.Add(Region(Id(ModulePrefix, $"{baseName}-bar-{i + 1}"), new BoxSpec(Round(new Vec3(w, SquareSizeMm, DepthMm)))
                    { Transform = TransformSpec.RotZ(turn, c.X, c.Y, c.Z) }, BarMaterialKey, Priority + 1, w));
            }
        }
        return new GeneratedRegions(regions, Round(Patterns.Min(p => BarWidthMm(p.LinePairsPerCm))));
    }
}
