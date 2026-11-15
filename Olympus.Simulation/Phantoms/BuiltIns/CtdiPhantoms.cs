using Olympus.Simulation.Materials;

namespace Olympus.Simulation.Phantoms.BuiltIns;

/// <summary>
/// Builds the CTDI dosimetry phantoms: PMMA cylinders of 160 mm (head, <c>ctdi-16@1</c>) and 320 mm (body, <c>ctdi-32@1</c>) diameter,
/// 150 mm long, with five through-bored holes along z — one at the centre and four 10 mm in from the surface at 12, 3, 6 and 9
/// o'clock — filled with air: the ionisation chamber's cavity. Sources (lead's digest B, §1): ICRU Report 87 §4.2.1, AAPM Report 96
/// §3.2 (geometry, PMMA 1.19 g/cm³); peripheral axis at R − 10 mm (ICRU 87 §4.2.1). The committed
/// <c>Resources/phantoms/ctdi-16.json</c> and <c>ctdi-32.json</c> are this code's output (a test regenerates them). The test-only
/// <c>ctdi-32-long@1</c> (<see cref="BuildLongBody"/>) is the body phantom 450 mm long, the equilibrium length of AAPM Report 111 §2.A,
/// for the CTDI100-to-equilibrium check; it is not a built-in.
/// </summary>
/// <remarks>
/// Hole diameter 12.7 mm (½ inch, as the brief and US commercial phantoms give it); ICRU 87 states 12 mm. In a measurement only one
/// hole holds the chamber and the others are plugged with PMMA; here all five are air so one run scores all five. The extra air is
/// 0.8 % (body) and 3 % (head) of the cross-section, a small low bias of the attenuation (not corrected).
/// 12 o'clock is anterior, −y in the scanner frame (DICOM LPS, the top row of the image); 3 o'clock is +x (the image's right).
/// </remarks>
public static class CtdiPhantoms
{
    /// <summary>Registry key of the head phantom.</summary>
    public const string HeadKey = "ctdi-16";

    /// <summary>Registry key of the body phantom.</summary>
    public const string BodyKey = "ctdi-32";

    /// <summary>Key of the test-only long body phantom.</summary>
    public const string LongBodyKey = "ctdi-32-long";

    /// <summary>Head phantom diameter, mm (ICRU 87 §4.2.1: 16 cm).</summary>
    public const double HeadDiameterMm = 160.0;

    /// <summary>Body phantom diameter, mm (ICRU 87 §4.2.1: 32 cm).</summary>
    public const double BodyDiameterMm = 320.0;

    /// <summary>Phantom length along z, mm (ICRU 87 §4.2.1, AAPM 96 §3.2: 15 cm).</summary>
    public const double LengthMm = 150.0;

    /// <summary>Length of the test-only long body phantom, mm (AAPM 111 §2.A: equilibrium length ≈ 450 mm in 32 cm PMMA).</summary>
    public const double LongLengthMm = 450.0;

    /// <summary>Hole diameter, mm (12.7 mm, ½ inch; ICRU 87 gives 12 mm).</summary>
    public const double HoleDiameterMm = 12.7;

    /// <summary>Depth of the peripheral hole axes below the surface, mm (ICRU 87 §4.2.1: R − 10 mm).</summary>
    public const double PeripheralDepthMm = 10.0;

    /// <summary>Active length of the pencil chamber, mm (AAPM 96 §3.3: 100 mm; integration limits ±50 mm).</summary>
    public const double ChamberLengthMm = 100.0;

    /// <summary>Names of the holes: the centre, then the periphery at 12, 3, 6 and 9 o'clock.</summary>
    public static IReadOnlyList<string> HoleNames { get; } = ["centre", "12", "3", "6", "9"];

    private const int BodyPriority = 0;
    private const int HolePriority = 10;

    /// <summary>The head phantom <c>ctdi-16@1</c>.</summary>
    public static PhantomDefinition BuildHead() => Build(HeadKey, "CTDI head phantom, 160 mm PMMA", HeadDiameterMm, LengthMm);

    /// <summary>The body phantom <c>ctdi-32@1</c>.</summary>
    public static PhantomDefinition BuildBody() => Build(BodyKey, "CTDI body phantom, 320 mm PMMA", BodyDiameterMm, LengthMm);

    /// <summary>The test-only long body phantom <c>ctdi-32-long@1</c> (450 mm).</summary>
    public static PhantomDefinition BuildLongBody() => Build(LongBodyKey, "CTDI body phantom, 320 mm PMMA, 450 mm long (test only)", BodyDiameterMm, LongLengthMm);

    /// <summary>Centre (x, y) of hole <paramref name="hole"/> (index into <see cref="HoleNames"/>) of a phantom of <paramref name="diameterMm"/>, mm.</summary>
    public static (double X, double Y) HoleCentreMm(int hole, double diameterMm)
    {
        double d = diameterMm / 2.0 - PeripheralDepthMm;
        return hole switch
        {
            0 => (0.0, 0.0),
            1 => (0.0, -d), // 12 o'clock: anterior, −y
            2 => (d, 0.0),  // 3 o'clock: +x
            3 => (0.0, d),  // 6 o'clock: posterior, +y
            4 => (-d, 0.0), // 9 o'clock: −x
            _ => throw new ArgumentOutOfRangeException(nameof(hole), hole, "Holes are 0 (centre) to 4 (9 o'clock)."),
        };
    }

    private static PhantomDefinition Build(string key, string name, double diameterMm, double lengthMm) =>
        Build(key, name, diameterMm, lengthMm, HoleDiameterMm);

    /// <summary>
    /// A CTDI-style phantom of any size (the generator parameters form): <paramref name="diameterMm"/> and <paramref name="lengthMm"/>
    /// of PMMA with five air holes of <paramref name="holeDiameterMm"/> placed as in the built-ins.
    /// </summary>
    public static PhantomDefinition Build(string key, string name, double diameterMm, double lengthMm, double holeDiameterMm)
    {
        var regions = new List<PhantomRegion>
        {
            new("body/pmma", CylinderSpec.Circular(diameterMm, lengthMm), BuiltInMaterials.Pmma.Key, BodyPriority),
        };
        for (int h = 0; h < HoleNames.Count; h++)
        {
            (double x, double y) = HoleCentreMm(h, diameterMm);
            regions.Add(new PhantomRegion("hole/" + HoleNames[h], CylinderSpec.Circular(holeDiameterMm, lengthMm, TransformSpec.At(x, y, 0.0)),
                BuiltInMaterials.Air.Key, HolePriority));
        }
        string description = FormattableString.Invariant(
            $"A {diameterMm:0} mm diameter, {lengthMm:0} mm long PMMA cylinder centred on the origin, axis along z, with {holeDiameterMm} mm air-filled holes at the centre and {PeripheralDepthMm:0} mm below the surface at the clock positions 12, 3, 6 and 9 (ICRU Report 87 section 4.2.1; AAPM Report 96 section 3.2). The air in a hole is the cavity of a {ChamberLengthMm:0} mm pencil chamber.");
        return new PhantomDefinition(PhantomJson.CurrentSchemaVersion, key, 1, name, description, [new PhantomModule("CTDI phantom", regions)]);
    }
}
