using System.Numerics;

namespace Olympus.Simulation.Geometry.Scanner.Room;

/// <summary>
/// What the room needs to know to draw one moment of an exam (D272): the scanner, where the table is, the patient's outline and how
/// they lie, and whether the arms are up (body scans) or at the sides (head and neck).
/// </summary>
/// <param name="VertexZ">Room z of the patient's vertex.</param>
/// <param name="ArmsUp">True for body scans: the arms lie above the head, out of the beam.</param>
public sealed record CtRoomInput(
    CtTableSpec Spec,
    CtTableState State,
    PatientBodyProfile Profile,
    ScannerPatientPosition Position,
    double VertexZ,
    bool ArmsUp);

/// <summary>A positioning laser as a thin plane of light: where it lands on any surface inside its box, the surface glows its colour.</summary>
public sealed record LaserPlane(Vector3 Normal, float Offset, RoomColor Color, Vector3 BoxMin, Vector3 BoxMax, float HalfWidthMm = 2.5f);

/// <summary>The meshes of the scanner room and the points the views label (D272).</summary>
public sealed record CtRoomScene(IReadOnlyList<RoomMesh> Meshes, Vector3 GantryDisplayCentre, Vector3 GantryDisplayNormal)
{
    // Colours after typical CT rooms: off-white covers, a grey bore liner, a dark carbon cradle, a black mattress; no vendor's styling.
    public static readonly RoomMaterial Cover = new(RoomColor.Rgb(0xE4, 0xE8, 0xEB), 0.35f, 40);
    public static readonly RoomMaterial CoverShade = new(RoomColor.Rgb(0xC9, 0xCF, 0xD4), 0.3f, 32);
    public static readonly RoomMaterial BoreLiner = new(RoomColor.Rgb(0xB7, 0xBE, 0xC4), 0.25f, 24);
    public static readonly RoomMaterial Accent = new(RoomColor.Rgb(0x5B, 0x66, 0x70), 0.4f, 48);
    public static readonly RoomMaterial Dark = new(RoomColor.Rgb(0x2E, 0x34, 0x3A), 0.35f, 40);
    public static readonly RoomMaterial Carbon = new(RoomColor.Rgb(0x26, 0x2A, 0x2E), 0.5f, 60);
    public static readonly RoomMaterial Mattress = new(RoomColor.Rgb(0x30, 0x35, 0x3B), 0.08f, 12);
    public static readonly RoomMaterial FloorTile = new(RoomColor.Rgb(0x8E, 0x96, 0x9C), 0.1f, 16);
    public static readonly RoomMaterial Skin = new(RoomColor.Rgb(0xD8, 0xA9, 0x8A), 0.12f, 18);
    public static readonly RoomMaterial Hair = new(RoomColor.Rgb(0x4A, 0x36, 0x2A), 0.1f, 12);
    public static readonly RoomMaterial Gown = new(RoomColor.Rgb(0x9C, 0xC3, 0xDB), 0.06f, 10);

    /// <summary>Gantry size (mm): half-width, height of the top above the floor, depth behind the scan plane.</summary>
    public const float GantryHalfWidth = 1050, GantryTop = 1980, GantryBack = 480;

    /// <summary>Flare of the bore's entrance (mm wider at the face) and how deep the flare runs.</summary>
    public const float BoreFlare = 70, BoreFlareDepth = 110;

    /// <summary>The table top's length and how far it reaches past the head end of the patient support (mm).</summary>
    public const float TableLength = 2100, TableHalfWidth = 255;

    /// <summary>Builds the room for <paramref name="input"/>.</summary>
    public static CtRoomScene Build(CtRoomInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var meshes = new List<RoomMesh> { Floor() };
        var (gantry, display, displayNormal) = Gantry(input.Spec);
        meshes.AddRange(gantry);
        meshes.AddRange(Couch(input.Spec, input.State));
        meshes.AddRange(PatientModel.Build(input));
        return new CtRoomScene(meshes, display, displayNormal);
    }

    /// <summary>The lasers of the scanner as planes of light (none when they are off).</summary>
    public static IReadOnlyList<LaserPlane> Lasers(CtTableSpec spec, CtTableState state)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(state);
        if (!state.LasersOn) return [];
        var red = RoomColor.Rgb(0xFF, 0x3B, 0x30);
        var green = RoomColor.Rgb(0x3D, 0xFF, 0x6E);
        var front = -(float)spec.GantryFrontMm;
        var ext = -(float)spec.ExternalLaserOffsetMm;
        var iso = (float)spec.IsocentreHeightMm;
        var big = new Vector3(4000);
        return
        [
            // External lasers, in front of the gantry: axial at the offset, sagittal down the middle, coronal at the isocentre's height.
            new LaserPlane(Vector3.UnitZ, -ext, red, new(-1200, 0, -4000), new(1200, 2500, front - 2)),
            new LaserPlane(Vector3.UnitX, 0, red, new(-1, 0, -4000), new(1, 2500, front - 2)),
            new LaserPlane(Vector3.UnitY, -iso, red, new(-1200, iso - 1, -4000), new(1200, iso + 1, front - 2)),
            // The scan-plane laser inside the bore.
            new LaserPlane(Vector3.UnitZ, 0, green, new(-(float)spec.BoreRadiusMm - 80, 0, -big.Z), new((float)spec.BoreRadiusMm + 80, iso + (float)spec.BoreRadiusMm + 80, big.Z)),
        ];
    }

    private static RoomMesh Floor()
    {
        var m = new RoomMesh("Floor", RoomPart.Floor, FloorTile);
        RoomShapes.Box(m, new Vector3(-2600, -20, -4200), new Vector3(2600, 0, 2200));
        return m;
    }

    /// <summary>The superellipse outline of the gantry's covers, as a radius from the isocentre at angle <paramref name="theta"/>.</summary>
    private static float Outline(float theta, float halfWidth, float halfHeight, float power = 4.2f)
    {
        var c = MathF.Abs(MathF.Cos(theta)) / halfWidth;
        var s = MathF.Abs(MathF.Sin(theta)) / halfHeight;
        return 1 / MathF.Pow(MathF.Pow(c, power) + MathF.Pow(s, power), 1 / power);
    }

    private static (List<RoomMesh> Meshes, Vector3 Display, Vector3 DisplayNormal) Gantry(CtTableSpec spec)
    {
        var iso = (float)spec.IsocentreHeightMm;
        var bore = (float)spec.BoreRadiusMm;
        var z0 = -(float)spec.GantryFrontMm;
        var z1 = GantryBack;
        var halfH = Math.Max(iso, GantryTop - iso);
        const int n = 120;
        const float bevel = 60;

        // The shell: outer covers rounded at the front and back edges, the faces, and the bore with a flared entrance at each end.
        var shell = new RoomMesh("Gantry", RoomPart.Gantry, Cover);
        Vector3 Outer(int k, float z, float inset)
        {
            var th = 2 * MathF.PI * k / n;
            var r = Outline(th, GantryHalfWidth - inset, halfH - inset);
            return new Vector3(MathF.Cos(th) * r, iso + MathF.Sin(th) * r, z);
        }
        Vector3 Inner(int k, float z, float radius)
        {
            var th = 2 * MathF.PI * k / n;
            return new Vector3(MathF.Cos(th) * radius, iso + MathF.Sin(th) * radius, z);
        }
        // The outer covers, rounded at the front and back edges; the bore, flared at each end. Each smooth on its own.
        RingStrip(shell, n,
        [
            k => Outer(k, z0, bevel * 0.9f),
            k => Outer(k, z0 + bevel * 0.3f, bevel * 0.3f),
            k => Outer(k, z0 + bevel, 0),
            k => Outer(k, z1 - bevel, 0),
            k => Outer(k, z1 - bevel * 0.3f, bevel * 0.3f),
            k => Outer(k, z1, bevel * 0.9f),
        ]);
        RingStrip(shell, n,
        [
            k => Inner(k, z1, bore + BoreFlare),
            k => Inner(k, z1 - BoreFlareDepth, bore),
            k => Inner(k, z0 + BoreFlareDepth, bore),
            k => Inner(k, z0, bore + BoreFlare),
        ]);
        // Flat faces: the front and back face rings carry a flat normal (no smoothing across the face's edge).
        FlatFace(shell, Outer, Inner, n, z0, bevel, bore, front: true);
        FlatFace(shell, Outer, Inner, n, z1, bevel, bore, front: false);

        // The accent ring round the bore on the front face, and the bore liner.
        var accent = new RoomMesh("Gantry accent", RoomPart.Gantry, Accent);
        Annulus(accent, iso, z0 - 3, bore + BoreFlare, bore + BoreFlare + 120, -Vector3.UnitZ, n);
        var liner = new RoomMesh("Bore liner", RoomPart.Gantry, BoreLiner);
        var linerStart = liner.Positions.Count;
        for (var k = 0; k < n; k++)
        {
            liner.Add(Inner(k, z0 + BoreFlareDepth, bore - 1), Vector3.Zero);
            liner.Add(Inner(k, z1 - BoreFlareDepth, bore - 1), Vector3.Zero);
        }
        for (var k = 0; k < n; k++)
        {
            int a = linerStart + 2 * k, b = linerStart + 2 * ((k + 1) % n);
            liner.Quad(a, b, b + 1, a + 1);
        }
        liner.SmoothNormals(linerStart);

        // The plinth under the covers, the control panels each side of the bore and the display above it.
        var dark = new RoomMesh("Gantry trim", RoomPart.Gantry, Dark);
        RoomShapes.Box(dark, new Vector3(-GantryHalfWidth + 140, 0, z0 + 90), new Vector3(GantryHalfWidth - 140, 70, z1 - 90));
        foreach (var side in new[] { -1f, 1f })
        {
            var x = side * (bore + BoreFlare + 230);
            RoomShapes.Box(dark, new Vector3(x - 55, iso - 120, z0 - 14), new Vector3(x + 55, iso + 120, z0 + 2));
        }
        var displayCentre = new Vector3(0, iso + bore + BoreFlare + 220, z0 - 8);
        RoomShapes.Box(dark, displayCentre - new Vector3(150, 55, 6), displayCentre + new Vector3(150, 55, 8));
        return ([shell, accent, liner, dark], displayCentre - new Vector3(0, 0, 7), -Vector3.UnitZ);
    }

    /// <summary>A smooth band through rings of <paramref name="n"/> points each.</summary>
    private static void RingStrip(RoomMesh m, int n, IReadOnlyList<Func<int, Vector3>> rings)
    {
        var start = m.Positions.Count;
        var startI = m.Indices.Count;
        foreach (var ring in rings)
            for (var k = 0; k < n; k++) m.Add(ring(k), Vector3.Zero);
        for (var r = 0; r < rings.Count - 1; r++)
            for (var k = 0; k < n; k++)
            {
                int a = start + r * n + k, b = start + r * n + (k + 1) % n;
                m.Quad(a, b, b + n, a + n);
            }
        m.SmoothNormals(start, startI);
    }

    private static void FlatFace(RoomMesh m, Func<int, float, float, Vector3> outer, Func<int, float, float, Vector3> inner, int n, float z, float bevel,
        float bore, bool front)
    {
        var normal = front ? -Vector3.UnitZ : Vector3.UnitZ;
        var start = m.Positions.Count;
        var innerRadius = front ? bore + BoreFlare + 120 : bore + BoreFlare;
        for (var k = 0; k < n; k++)
        {
            m.Add(outer(k, z, bevel * 0.9f), normal);
            m.Add(inner(k, z, innerRadius), normal);
        }
        for (var k = 0; k < n; k++)
        {
            int a = start + 2 * k, b = start + 2 * ((k + 1) % n);
            m.Quad(a, b, b + 1, a + 1);
        }
    }

    private static void Annulus(RoomMesh m, float iso, float z, float r0, float r1, Vector3 normal, int n)
    {
        var start = m.Positions.Count;
        for (var k = 0; k < n; k++)
        {
            var th = 2 * MathF.PI * k / n;
            var d = new Vector3(MathF.Cos(th), MathF.Sin(th), 0);
            m.Add(new Vector3(0, iso, z) + d * r0, normal);
            m.Add(new Vector3(0, iso, z) + d * r1, normal);
        }
        for (var k = 0; k < n; k++)
        {
            int a = start + 2 * k, b = start + 2 * ((k + 1) % n);
            m.Quad(a, b, b + 1, a + 1);
        }
    }

    /// <summary>
    /// The patient couch: a fixed base and lifting column in front of the gantry, a support frame at the table's height, and the cradle
    /// with its mattress, which slides into the bore. The mattress top is the table top (<see cref="CtTableState.HeightMm"/>).
    /// </summary>
    private static List<RoomMesh> Couch(CtTableSpec spec, CtTableState state)
    {
        var h = (float)state.HeightMm;
        var head = (float)state.HeadMm;
        var front = -(float)spec.GantryFrontMm;
        var baseFront = front - 260;
        var basePart = new RoomMesh("Couch base", RoomPart.Couch, Dark);
        RoomShapes.Box(basePart, new Vector3(-330, 0, baseFront - 1600), new Vector3(330, 90, baseFront));
        var cover = new RoomMesh("Couch cover", RoomPart.Couch, Cover);
        var columnTop = Math.Max(140, h - 150);
        // The lifting column's cover: horizontal rings up from the base, flaring under the frame.
        RoomShapes.Loft(cover,
        [
            new RoomShapes.Section(new Vector3(0, 88, baseFront - 820), Vector3.UnitX, Vector3.UnitZ, 250, 520, 5),
            new RoomShapes.Section(new Vector3(0, columnTop, baseFront - 820), Vector3.UnitX, Vector3.UnitZ, 225, 470, 5),
            new RoomShapes.Section(new Vector3(0, h - 95, baseFront - 820), Vector3.UnitX, Vector3.UnitZ, 245, 620, 5),
        ], 32);
        // The support frame under the cradle reaches toward the gantry.
        var frame = new RoomMesh("Couch frame", RoomPart.Couch, CoverShade);
        RoomShapes.Box(frame, new Vector3(-215, h - 100, baseFront - 1500), new Vector3(215, h - 58, front - 40));
        // Cradle and mattress, as long rounded slabs from the head end back.
        var cradle = new RoomMesh("Cradle", RoomPart.Couch, Carbon);
        var mattress = new RoomMesh("Mattress", RoomPart.Couch, Mattress);
        RoomShapes.Loft(cradle, Slab(head + 40, head - TableLength + 40, h - 44, TableHalfWidth, 16, 6), 32);
        RoomShapes.Loft(mattress, Slab(head, head - TableLength + 140, h - 17, TableHalfWidth - 18, 17, 8), 32);
        return [basePart, cover, frame, cradle, mattress];
    }

    /// <summary>A long slab along z, rounded at the ends.</summary>
    private static List<RoomShapes.Section> Slab(float zHead, float zFoot, float y, float halfWidth, float halfThick, float power)
    {
        var list = new List<RoomShapes.Section>();
        float[] ends = [0f, 0.35f, 0.7f, 0.9f, 1f];
        foreach (var e in ends.Reverse()) list.Add(Ring(zFoot + (1 - e) * 30, e));
        foreach (var e in ends) list.Add(Ring(zHead - (1 - e) * 30, e));
        return list;
        RoomShapes.Section Ring(float z, float e) =>
            new(new Vector3(0, y, z), Vector3.UnitX, Vector3.UnitY, halfWidth * (0.6f + 0.4f * e), halfThick * (0.5f + 0.5f * e), power);
    }
}
