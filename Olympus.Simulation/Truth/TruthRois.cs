using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Truth;

/// <summary>Which ACR-style test an ROI or a metric belongs to (the Ground truth tab groups its rows by it).</summary>
public enum TruthTest
{
    /// <summary>CT number accuracy (module 1 inserts) and the water CT number.</summary>
    CtNumber,
    /// <summary>Uniformity (module 3: centre and four edge ROIs).</summary>
    Uniformity,
    /// <summary>Noise SD (module 3 centre ROI).</summary>
    Noise,
    /// <summary>Low contrast: the 25 mm rod against the adjacent background (module 2).</summary>
    LowContrast,
    /// <summary>High-contrast (limiting) resolution from the bar patterns (module 4).</summary>
    Resolution,
    /// <summary>Slice width from the wire ramps (module 1).</summary>
    SliceWidth,
}

/// <summary>The ROI sizes of the Ground truth tab.</summary>
public enum RoiPreset
{
    /// <summary>ACR 2017: inserts 80 % of their diameter, low contrast 100 mm², uniformity 400 mm² at the centre and at 12, 3, 6, 9 with one ROI diameter between each and the phantom edge.</summary>
    Acr2017,
    /// <summary>Inserts and the 25 mm rod at 70 % of their diameter (the plan's first choice); uniformity keeps 400 mm².</summary>
    SeventyPercentOfDiameter,
}

/// <summary>One circular ROI of the Ground truth tab in the scanner frame: id, label, test, slice z, centre and radius (mm), and the region it measures.</summary>
public sealed record TruthRoi(string Id, string Label, TruthTest Test, double ZMm, double XMm, double YMm, double RadiusMm, string? RegionId = null);

/// <summary>
/// The ROIs of the ACR-style CT phantom (the lead's digest A, ACR 2017 manual and 2004 testing instructions) for a placement and a preset:
/// one per module-1 insert, the 25 mm rod and its background on the rod ring half-way to the 2 mm cluster (module 2; Phase 5), and the
/// uniformity centre and 12/3/6/9 o'clock edge ROIs (module 3).
/// </summary>
public static class TruthRois
{
    /// <summary>ACR 2017 insert ROI: 80 % of the insert's diameter.</summary>
    public const double AcrInsertDiameterFraction = 0.8;

    /// <summary>The "70 % of diameter" preset's fraction.</summary>
    public const double SeventyPercentFraction = 0.7;

    /// <summary>Low-contrast ROI area, mm² (ACR 2017 manual p68; 2004 §6.3).</summary>
    public const double LowContrastRoiAreaMm2 = 100.0;

    /// <summary>Uniformity and noise ROI area, mm² (ACR 2017 manual p77; 2004 §7.1).</summary>
    public const double UniformityRoiAreaMm2 = 400.0;

    /// <summary>
    /// The ACR 2017 edge ROI's centre lies this many ROI radii in from the phantom edge: one ROI diameter of gap plus its own radius
    /// (2017 manual p77, "about one ROI diameter between the ROI and the phantom edge"; the lead's digest A).
    /// </summary>
    public const double Acr2017EdgeInsetRadii = 3.0;

    /// <summary>The 2004 testing instructions' edge ROI: its centre one ROI diameter (two radii) from the edge (PTI §7.1; the 70 % preset).</summary>
    public const double Acr2004EdgeInsetRadii = 2.0;

    /// <summary>The module-1 inserts measured for CT number, in the order the tab lists them.</summary>
    public static IReadOnlyList<string> Inserts { get; } = ["water", "air", "polyethylene", "acrylic", "bone"];

    /// <summary>Ids of the uniformity ROIs.</summary>
    public const string UniformityCentre = "uniformity-centre";

    /// <summary>The edge ROIs by clock position, and their phantom-frame directions (12 o'clock is +y, anterior).</summary>
    public static IReadOnlyList<(string Hour, double Dx, double Dy)> EdgeHours { get; } = [("12", 0, 1), ("3", 1, 0), ("6", 0, -1), ("9", -1, 0)];

    /// <summary>Ids of the low-contrast ROIs.</summary>
    public const string Rod = "low-contrast-rod", RodBackground = "low-contrast-background";

    private const string RodRegion = "m2/rod-25mm", RodBackgroundRegion = "m2/background", SmallestRodPrefix = "m2/rod-2mm-", UniformityBody = "m3/body";

    /// <summary>True when <paramref name="phantom"/> has the ACR-style regions these ROIs need (inserts, the 25 mm rod, the module-3 body).</summary>
    public static bool IsAcrStyle(PhantomDefinition phantom)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        var ids = phantom.AllRegions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        return Inserts.All(i => ids.Contains(InsertRegion(i))) && ids.Contains(RodRegion) && ids.Contains(UniformityBody);
    }

    /// <summary>The region id of a module-1 insert ("m1/insert-water").</summary>
    public static string InsertRegion(string insert) => $"m1/insert-{insert}";

    /// <summary>The radius of the phantom's body (the module-3 cylinder), mm.</summary>
    internal static double BodyRadiusMm(PhantomDefinition phantom) =>
        phantom.AllRegions.First(r => r.Id == UniformityBody).Solid is CylinderSpec c ? Math.Min(c.RadiusXMm, c.RadiusYMm) : 0;

    /// <summary>The radius of the 25 mm low-contrast rod, mm.</summary>
    internal static double RodRadiusMm(PhantomDefinition phantom) => DiameterOf(phantom, RodRegion) / 2;

    /// <summary>The edge ROI id of a clock hour ("uniformity-12").</summary>
    public static string Edge(string hour) => $"uniformity-{hour}";

    /// <summary>The ROIs of <paramref name="phantom"/> (ACR-style; see <see cref="IsAcrStyle"/>) under <paramref name="placement"/>.</summary>
    public static IReadOnlyList<TruthRoi> For(PhantomDefinition phantom, PhantomPlacement placement, RoiPreset preset)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(placement);
        if (!IsAcrStyle(phantom)) throw new ArgumentException("The ROI presets need the ACR-style CT phantom's regions.", nameof(phantom));
        double fraction = preset == RoiPreset.Acr2017 ? AcrInsertDiameterFraction : SeventyPercentFraction;
        var rois = new List<TruthRoi>();
        foreach (string insert in Inserts)
        {
            string region = InsertRegion(insert);
            (double x, double y, double z) = Centre(phantom, region, placement);
            double r = DiameterOf(phantom, region) * fraction / 2;
            rois.Add(new TruthRoi(insert, Capitalise(insert), TruthTest.CtNumber, z, x, y, r, region));
        }

        (double rx, double ry, double rz) = Centre(phantom, RodRegion, placement);
        double rodRadius = preset == RoiPreset.Acr2017 ? Math.Sqrt(LowContrastRoiAreaMm2 / Math.PI) : DiameterOf(phantom, RodRegion) * fraction / 2;
        rois.Add(new TruthRoi(Rod, "25 mm rod", TruthTest.LowContrast, rz, rx, ry, rodRadius, RodRegion));
        (double bx, double by) = RodBackgroundCentre(phantom, placement, rx, ry);
        rois.Add(new TruthRoi(RodBackground, "Background beside the rod", TruthTest.LowContrast, rz, bx, by, rodRadius, RodBackgroundRegion));

        PhantomRegion body = phantom.AllRegions.First(r => r.Id == UniformityBody);
        double bodyRadius = body.Solid is CylinderSpec c ? Math.Min(c.RadiusXMm, c.RadiusYMm) : 0;
        // ACR 2017 manual p77: one ROI diameter (2u) between the edge ROI and the phantom edge, so its centre is 3u in; the
        // 70 % preset keeps the 2004 testing instructions' placement (the ROI centre one ROI diameter from the edge, 2u in).
        double u = Math.Sqrt(UniformityRoiAreaMm2 / Math.PI);
        double at = bodyRadius - (preset == RoiPreset.Acr2017 ? Acr2017EdgeInsetRadii : Acr2004EdgeInsetRadii) * u;
        Vec3 bodyCentre = body.Solid.Transform?.TranslationMm ?? Vec3.Zero;
        (double cx, double cy, double cz) = ToScanner(placement, bodyCentre);
        rois.Add(new TruthRoi(UniformityCentre, "Centre", TruthTest.Uniformity, cz, cx, cy, u, UniformityBody));
        foreach ((string hour, double dx, double dy) in EdgeHours)
        {
            (double ex, double ey, _) = ToScanner(placement, bodyCentre + new Vec3(dx * at, dy * at, 0));
            rois.Add(new TruthRoi(Edge(hour), $"{hour} o'clock", TruthTest.Uniformity, cz, ex, ey, u, UniformityBody));
        }
        return rois;
    }

    /// <summary>The CNR background ROI centre: on the rod ring, half-way (in angle) between the 25 mm rod and the 2 mm cluster (Phase 5).</summary>
    private static (double X, double Y) RodBackgroundCentre(PhantomDefinition phantom, PhantomPlacement placement, double rx, double ry)
    {
        var origin = ToScanner(placement, Vec3.Zero);
        var small = phantom.AllRegions.Where(x => x.Id.StartsWith(SmallestRodPrefix, StringComparison.Ordinal))
            .Select(x => Centre(phantom, x.Id, placement)).ToList();
        double ax = rx - origin.X, ay = ry - origin.Y;
        if (small.Count == 0) return (origin.X - ax, origin.Y - ay); // no 2 mm cluster: opposite the rod
        double a = Math.Atan2(ay, ax), b = Math.Atan2(small.Average(p => p.Y) - origin.Y, small.Average(p => p.X) - origin.X);
        double d = Math.IEEERemainder(b - a, 2 * Math.PI), mid = a + d / 2, radius = Math.Sqrt(ax * ax + ay * ay);
        return (origin.X + radius * Math.Cos(mid), origin.Y + radius * Math.Sin(mid));
    }

    private static (double X, double Y, double Z) Centre(PhantomDefinition phantom, string regionId, PhantomPlacement placement) =>
        ToScanner(placement, phantom.AllRegions.First(r => r.Id == regionId).Solid.Transform?.TranslationMm ?? Vec3.Zero);

    private static (double X, double Y, double Z) ToScanner(PhantomPlacement placement, Vec3 p)
    {
        Vec3 s = placement.ToTransform().TransformPoint(p);
        return (s.X, s.Y, s.Z);
    }

    private static double DiameterOf(PhantomDefinition phantom, string regionId) =>
        phantom.AllRegions.First(r => r.Id == regionId).Solid is CylinderSpec c ? 2 * Math.Min(c.RadiusXMm, c.RadiusYMm)
            : throw new ArgumentException($"Region '{regionId}' is not a cylinder.", nameof(regionId));

    private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
