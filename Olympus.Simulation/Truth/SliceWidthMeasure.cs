using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Generators;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Truth;

/// <summary>A slice width read from one wire ramp: how many wires were at least half as bright as the brightest, and the width (mm; NaN when the ramp lies outside the image).</summary>
public sealed record SliceWidthReading(string Ramp, int WireCount, double WidthMm);

/// <summary>
/// Slice width from an ACR module-1 wire ramp (ACR 2004 testing instructions §5.9, via the lead's digest; Phase 5): each wire's
/// brightness is the mean over ±1.5 mm along it minus the local background (±7 mm beside the ramp, averaged over ±10 mm along it);
/// wires at least half as bright as the brightest (mean of the top three) are counted; width = count × the ramp's 0.5 mm z step.
/// </summary>
public static class SliceWidthMeasure
{
    /// <summary>The two ramps of the ACR-style phantom (region ids "m1/&lt;ramp&gt;-wire-n").</summary>
    public static IReadOnlyList<string> Ramps { get; } = ["ramp-top", "ramp-bottom"];

    /// <summary>A wire counts when its brightness is at least this fraction of the brightest wires' (ACR: 50 %).</summary>
    public const double BrightFraction = 0.5;

    /// <summary>How many of the brightest wires make "the brightest" (their mean).</summary>
    private const int TopWires = 3;

    /// <summary>Along-wire sampling: ±1.5 mm in 0.1 mm steps.</summary>
    private const int AlongSteps = 15;
    private const double AlongStepMm = 0.1;

    /// <summary>Background: two lines ±7 mm beside the ramp, each ±10 mm long in 0.5 mm steps.</summary>
    private const double BackgroundOffsetMm = 7.0, BackgroundStepMm = 0.5;
    private const int BackgroundSteps = 20;

    /// <summary>True when <paramref name="phantom"/> has the ACR wire ramps.</summary>
    public static bool HasRamps(PhantomDefinition phantom)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        return Ramps.All(ramp => phantom.AllRegions.Any(r => r.Id.StartsWith(Prefix(ramp), StringComparison.Ordinal)));
    }

    /// <summary>Reads the slice width of <paramref name="ramp"/> on <paramref name="slice"/> (scanner frame of <paramref name="placement"/>).</summary>
    public static SliceWidthReading Measure(CtImageVolume volume, int slice, PhantomDefinition phantom, PhantomPlacement placement, string ramp)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(placement);
        Transform3 toScanner = placement.ToTransform();
        var wires = phantom.AllRegions.Where(r => r.Id.StartsWith(Prefix(ramp), StringComparison.Ordinal))
            .Select(r => toScanner.TransformPoint(r.Solid.Transform?.TranslationMm ?? Vec3.Zero)).ToList();
        if (wires.Count == 0) throw new ArgumentException($"The phantom has no wire ramp '{ramp}'.", nameof(ramp));
        Vec3 across = toScanner.TransformVector(new Vec3(1, 0, 0)), along = toScanner.TransformVector(new Vec3(0, 1, 0));
        double cx = wires.Average(w => w.X), cy = wires.Average(w => w.Y);
        double bg = new[] { -BackgroundOffsetMm, BackgroundOffsetMm }.Average(d => Enumerable.Range(-BackgroundSteps, 2 * BackgroundSteps + 1)
            .Average(k => CtImageMeasure.Sample(volume, slice, cx + k * BackgroundStepMm * across.X + d * along.X, cy + k * BackgroundStepMm * across.Y + d * along.Y)));
        double[] bright = wires.Select(w => Enumerable.Range(-AlongSteps, 2 * AlongSteps + 1)
            .Average(k => CtImageMeasure.Sample(volume, slice, w.X + AlongStepMm * k * along.X, w.Y + AlongStepMm * k * along.Y)) - bg).ToArray();
        // a sample line outside the image reads NaN: the ramp is not measurable there (not "0 wires")
        if (double.IsNaN(bg) || bright.Any(double.IsNaN)) return new SliceWidthReading(ramp, 0, double.NaN);
        double top = bright.OrderByDescending(b => b).Take(TopWires).Average();
        int count = bright.Count(b => b >= BrightFraction * top);
        return new SliceWidthReading(ramp, count, count * WireRampGenerator.AcrZStepMm);
    }

    private static string Prefix(string ramp) => $"m1/{ramp}-wire-";
}
