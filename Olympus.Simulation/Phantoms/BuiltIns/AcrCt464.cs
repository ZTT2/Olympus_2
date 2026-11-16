using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.Generators;
using static Olympus.Simulation.Phantoms.Generators.GeneratorMath;

namespace Olympus.Simulation.Phantoms.BuiltIns;

/// <summary>
/// Builds the ACR-style CT 464 synthetic phantom (<c>acr-ct-464@1</c>). The committed <c>Resources/phantoms/acr-ct-464.json</c> was
/// generated from this code once; a test checks that regenerating gives the same file. Sources: ACR 464 data sheet (DS), ACR 2004
/// phantom testing instructions (PTI) and 2017 CT QC manual, via the lead's digest; insert positions measured on the user's scans.
/// Values marked ASSUMED or BELIEF are not in those sources and are to be replaced from the user's scans.
/// </summary>
public static class AcrCt464
{
    /// <summary>Registry key.</summary>
    public const string Key = "acr-ct-464";

    /// <summary>Phantom radius, mm (DS: 20.0 cm diameter).</summary>
    public const double BodyRadiusMm = 100.0;

    /// <summary>Module length along z, mm (DS, PTI: four 4 cm modules).</summary>
    public const double ModuleLengthMm = 40.0;

    /// <summary>Module centres along z, mm: module 1 at 0, then +40, +80, +120 (PTI §6.1.1: S0, S40, S80, S120).</summary>
    public static IReadOnlyList<double> ModuleCentresZMm { get; } = [0.0, 40.0, 80.0, 120.0];

    /// <summary>Module-1 insert centre offset along x and y, mm (measured on the user's scans: (±44.3, ±44.3)).</summary>
    public const double InsertOffsetMm = 44.3;

    /// <summary>Module-1 insert diameter, mm (PTI p2).</summary>
    public const double InsertDiameterMm = 25.0;

    /// <summary>Module-1 water insert diameter, mm (PTI p2).</summary>
    public const double WaterInsertDiameterMm = 50.0;

    /// <summary>Diameter of the steel BBs, mm (PTI p2).</summary>
    public const double BbDiameterMm = 1.0;

    /// <summary>Low-contrast rod diameters, mm (PTI p2), four rods each.</summary>
    public static IReadOnlyList<double> RodDiametersMm { get; } = [2.0, 3.0, 4.0, 5.0, 6.0];

    /// <summary>Diameter of the single large low-contrast rod, mm (PTI p2).</summary>
    public const double LargeRodDiameterMm = 25.0;

    /// <summary>Rods per cluster (PTI p2).</summary>
    public const int RodsPerCluster = 4;

    /// <summary>Radius of the rod-cluster ring, mm. BELIEF: scaled from the PTI figure (≈ 60 mm); check on the user's scans.</summary>
    public const double RodRingRadiusMm = 60.0;

    /// <summary>Tungsten carbide bead diameter, mm (PTI p2).</summary>
    public const double BeadDiameterMm = 0.28;

    /// <summary>Distance between the two module-3 beads along their diagonal, mm (PTI p2).</summary>
    public const double BeadSeparationMm = 100.0;

    /// <summary>Bar-pattern frequencies, lp/cm, clockwise from 12 o'clock (PTI p2 figure).</summary>
    public static IReadOnlyList<double> BarFrequenciesClockwiseFromTwelve { get; } = [12, 10, 9, 8, 7, 6, 5, 4];

    /// <summary>Bar-pattern square edge, mm (PTI p2).</summary>
    public const double BarSquareMm = 15.0;

    /// <summary>Turn of the bar squares relative to the radial direction, degrees (PTI p2: squares rotated 45°).</summary>
    public const double BarSquareTurnDeg = 45.0;

    /// <summary>Depth of the bar patterns from the module 3/4 interface, mm (PTI p2: 3.8 cm).</summary>
    public const double BarDepthMm = 38.0;

    /// <summary>Radius of the bar-pattern ring, mm. ASSUMED: not in the sources; replace from the user's scans.</summary>
    public const double BarRingRadiusMm = 50.0;

    private const int BodyPriority = 0;
    private const int FeaturePriority = 10; // inserts, rods, bar squares (bars are one higher)
    private const int MarkerPriority = 20;  // BBs, wires, beads
    private const double ClockStepHours = 1.5; // eight bar patterns, 45° apart

    /// <summary>The phantom definition.</summary>
    public static PhantomDefinition Build() => Build(AcrCt464Options.Default);

    /// <summary>The phantom with its test-pattern generators' parameters changed (<see cref="AcrCt464Options.Default"/> gives <see cref="Build()"/>).</summary>
    public static PhantomDefinition Build(AcrCt464Options options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new(PhantomJson.CurrentSchemaVersion, Key, 1, "ACR-style CT phantom (464 geometry)",
            "200 mm Solid-Water-equivalent cylinder of four 40 mm modules: CT number inserts, BBs and wire ramps (1), low contrast (2), "
            + "uniformity with two distance beads (3), bar patterns (4). Geometry from the ACR 464 data sheet and testing instructions; "
            + "insert centres measured on real scans. Wire ramp size, rod and bar ring radii and the bead diagonal are assumed. "
            + "Densities of the Solid Water, bone mimic and module-2 materials are fitted to their 120 kV CT numbers (the reference CT spectrum at 120 kV).",
            [Module1(options), Module2(options), Module3(), Module4(options)]);
    }

    private static PhantomModule Module1(AcrCt464Options o)
    {
        const string m = "m1";
        double z = ModuleCentresZMm[0];
        var regions = new List<PhantomRegion> { Slab(m, "body", z, CtPhantomMaterials.SolidWater.Key) };
        double ringRadius = InsertOffsetMm * Math.Sqrt(2.0);
        regions.AddRange(new InsertRingGenerator(m, z, ringRadius, o.InsertDiameterMm, ModuleLengthMm,
        [
            new RingInsert("polyethylene", 135.0, o.PolyethyleneInsertMaterialKey),
            new RingInsert("bone", 45.0, o.BoneInsertMaterialKey),
            new RingInsert("acrylic", 225.0, o.AcrylicInsertMaterialKey),
            new RingInsert("air", 315.0, o.AirInsertMaterialKey),
        ], FeaturePriority).Generate().Regions);
        // The water insert is the body's own material (invisible in CT); kept as an ROI position. BELIEF: on the insert ring at 9 o'clock.
        regions.AddRange(new InsertRingGenerator(m, z, ringRadius, WaterInsertDiameterMm, ModuleLengthMm,
            [new RingInsert("water", 180.0, CtPhantomMaterials.SolidWater.Key)], FeaturePriority).Generate().Regions);
        // ASSUMED: ramps centred between the inserts, on the insert row, at 12 and 6 o'clock; the 6 o'clock ramp steps the other way in z.
        regions.AddRange(Ramp(m, "ramp-top", new Vec3(0, InsertOffsetMm, z), WireRampGenerator.AcrZStepMm));
        regions.AddRange(Ramp(m, "ramp-bottom", new Vec3(0, -InsertOffsetMm, z), -WireRampGenerator.AcrZStepMm));
        regions.AddRange(SurfaceBbs(m, z));
        return new PhantomModule("Module 1: CT number, alignment, slice width", regions);
    }

    private static PhantomModule Module2(AcrCt464Options o)
    {
        const string m = "m2";
        double z = ModuleCentresZMm[1];
        var regions = new List<PhantomRegion> { Slab(m, "background", z, CtPhantomMaterials.AcrModule2Background.Key) };
        // PTI figure: 25 mm rod at 12 o'clock; 2, 3, 4 mm clockwise on the right; 5, 6 mm on the left. BELIEF: 45° steps, bottom empty.
        double[] clockHours = [1.5, 3.0, 4.5, 7.5, 10.5];
        if (o.RodDiametersMm.Count != clockHours.Length)
            throw new ArgumentException($"The low-contrast module has {clockHours.Length} rod clusters.", nameof(o));
        var clusters = new List<RodCluster> { new(LargeRodDiameterMm, ClockDeg(0), 1) };
        for (int i = 0; i < o.RodDiametersMm.Count; i++) clusters.Add(new RodCluster(o.RodDiametersMm[i], ClockDeg(clockHours[i]), RodsPerCluster));
        var rods = new LowContrastRodGenerator(m, z, ModuleLengthMm, o.RodRingRadiusMm, CtPhantomMaterials.AcrModule2Rod.Key,
            clusters, FeaturePriority).Generate().Regions;
        // A density scale of exactly 1 is left out, so the built-in's JSON does not change.
        regions.AddRange(o.RodDensityScale == 1.0 ? rods : rods.Select(r => r with { DensityScale = o.RodDensityScale }));
        return new PhantomModule("Module 2: low contrast", regions);
    }

    private static PhantomModule Module3()
    {
        const string m = "m3";
        double z = ModuleCentresZMm[2];
        double d = BeadSeparationMm / 2.0 / Math.Sqrt(2.0);
        var regions = new List<PhantomRegion> { Slab(m, "body", z, CtPhantomMaterials.SolidWater.Key) };
        // ASSUMED: the diagonal runs lower-left to upper-right.
        regions.AddRange(new BeadGenerator(m, "bead", BeadDiameterMm, CtPhantomMaterials.TungstenCarbide.Key,
            [new NamedPoint("1", new Vec3(-d, -d, z)), new NamedPoint("2", new Vec3(d, d, z))], MarkerPriority).Generate().Regions);
        return new PhantomModule("Module 3: uniformity, distance", regions);
    }

    private static PhantomModule Module4(AcrCt464Options o)
    {
        const string m = "m4";
        double z = ModuleCentresZMm[3];
        var regions = new List<PhantomRegion> { Slab(m, "body", z, CtPhantomMaterials.SolidWater.Key) };
        var patterns = o.BarFrequencies.Select((f, i) => new BarPattern(f, ClockDeg(i * ClockStepHours))).ToList();
        regions.AddRange(new BarPatternGenerator(m, z - ModuleLengthMm / 2.0, BarDepthMm, o.BarRingRadiusMm, BarSquareMm, BarSquareTurnDeg,
            CtPhantomMaterials.Polystyrene.Key, CtPhantomMaterials.Aluminium6061.Key, patterns, FeaturePriority).Generate().Regions);
        regions.AddRange(SurfaceBbs(m, z));
        return new PhantomModule("Module 4: high contrast", regions);
    }

    private static PhantomRegion Slab(string module, string name, double zMm, string materialKey) =>
        new(Id(module, name), CylinderSpec.Circular(2.0 * BodyRadiusMm, ModuleLengthMm, TransformSpec.At(0, 0, zMm)), materialKey, BodyPriority);

    private static IReadOnlyList<PhantomRegion> Ramp(string module, string name, Vec3 centre, double zStep) =>
        new WireRampGenerator(module, name, centre, WireRampGenerator.AssumedWireCount, WireRampGenerator.AssumedWireDiameterMm,
            WireRampGenerator.AssumedInPlaneSpacingMm, WireRampGenerator.AssumedWireLengthMm, zStep, WireRampGenerator.AssumedWireMaterialKey,
            MarkerPriority).Generate().Regions;

    /// <summary>Four 1 mm steel BBs at the module's z centre, outer surface flush with the phantom surface at 12, 3, 6 and 9 o'clock (PTI p2).</summary>
    private static IReadOnlyList<PhantomRegion> SurfaceBbs(string module, double zMm)
    {
        double r = BodyRadiusMm - BbDiameterMm / 2.0;
        int[] hours = [12, 3, 6, 9];
        return new BeadGenerator(module, "bb", BbDiameterMm, CtPhantomMaterials.SteelBb.Key,
            hours.Select(h => new NamedPoint(h.ToString(System.Globalization.CultureInfo.InvariantCulture), Polar(r, ClockDeg(h), zMm))).ToList(),
            MarkerPriority).Generate().Regions;
    }
}

/// <summary>
/// The test-pattern generator parameters of the ACR-style CT phantom that the generator parameters form may change; the defaults
/// are the built-in's (<see cref="AcrCt464"/>), so <c>Build(Default)</c> is <c>acr-ct-464@1</c>.
/// </summary>
public sealed record AcrCt464Options
{
    /// <summary>The built-in's values.</summary>
    public static AcrCt464Options Default { get; } = new();

    /// <summary>Module-1 CT number insert diameter, mm (the water insert keeps its 50 mm).</summary>
    public double InsertDiameterMm { get; init; } = AcrCt464.InsertDiameterMm;

    /// <summary>Material of the insert at the polyethylene position (135°).</summary>
    public string PolyethyleneInsertMaterialKey { get; init; } = CtPhantomMaterials.Ldpe.Key;

    /// <summary>Material of the insert at the bone position (45°).</summary>
    public string BoneInsertMaterialKey { get; init; } = CtPhantomMaterials.BoneMimic.Key;

    /// <summary>Material of the insert at the acrylic position (225°).</summary>
    public string AcrylicInsertMaterialKey { get; init; } = BuiltInMaterials.Pmma.Key;

    /// <summary>Material of the insert at the air position (315°).</summary>
    public string AirInsertMaterialKey { get; init; } = BuiltInMaterials.Air.Key;

    /// <summary>The five module-2 rod-cluster diameters, mm, clockwise from 1:30 (the single 25 mm rod stays).</summary>
    public IReadOnlyList<double> RodDiametersMm { get; init; } = AcrCt464.RodDiametersMm;

    /// <summary>Radius of the rod-cluster ring, mm.</summary>
    public double RodRingRadiusMm { get; init; } = AcrCt464.RodRingRadiusMm;

    /// <summary>Multiplier on the rods' density (1 = the built-in's contrast); above 1 raises the low contrast, below 1 lowers it.</summary>
    public double RodDensityScale { get; init; } = 1.0;

    /// <summary>The eight bar-pattern frequencies, lp/cm, clockwise from 12 o'clock.</summary>
    public IReadOnlyList<double> BarFrequencies { get; init; } = AcrCt464.BarFrequenciesClockwiseFromTwelve;

    /// <summary>Radius of the bar-pattern ring, mm.</summary>
    public double BarRingRadiusMm { get; init; } = AcrCt464.BarRingRadiusMm;
}
