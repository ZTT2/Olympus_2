using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>A tube or catheter Sim Rad places in the chest (D237).</summary>
public enum ChestDeviceKind
{
    /// <summary>An oral endotracheal tube, its tip <see cref="ChestDevices.EndotrachealTipAboveCarinaMm"/> above the carina.</summary>
    EndotrachealTube,

    /// <summary>A tube through the cricothyroid membrane (surgical airway), down the trachea.</summary>
    CricothyroidotomyTube,

    /// <summary>A chest drain through the 5th intercostal space, its tip toward the apex.</summary>
    ChestDrain,

    /// <summary>A needle decompression catheter through the 5th intercostal space at the anterior axillary line.</summary>
    NeedleDecompression,
}

/// <summary>One device to place: its kind, the patient's side for a chest one, and a tracheal tube's inner diameter (mm).</summary>
public sealed record ChestDevice(ChestDeviceKind Kind, bool PatientLeft = false, double TubeInnerDiameterMm = 7.0);

/// <summary>
/// Where the devices go in one anatomy, LPS (mm): the trachea's centre line from its top to the carina, each lung's box and the height
/// of the 5th intercostal space at each side's lateral chest wall (midway between the 5th and 6th ribs where they are furthest out).
/// </summary>
public sealed record ChestLandmarks(IReadOnlyList<Vec3> Trachea, Box3 RightLung, Box3 LeftLung, double RightFifthSpaceZ, double LeftFifthSpaceZ);

/// <summary>
/// Tubes and catheters on a chest radiograph (D237): their landmarks from a mesh or a labelled CT anatomy, and their shapes and sizes.
/// Every size and place is cited on its constant; the exact paths outside those (the tube's curve through the mouth, the drain's sweep
/// to the apex) are drawn by hand.
/// </summary>
public static class ChestDevices
{
    /// <summary>
    /// An endotracheal tube's tip above the carina, mm, head and neck neutral: 5 ± 2 cm (Goodman, Conrardy, Laing &amp; Singer, AJR
    /// 1976;127:433-434).
    /// </summary>
    public const double EndotrachealTipAboveCarinaMm = 50;

    /// <summary>
    /// Outer diameter of a cuffed PVC tracheal tube by its inner diameter, mm: 7.0 → 9.6 and 8.0 → 10.9 (Mallinckrodt Tracheal Tubes
    /// Airway Product Catalogue, 2013, cuffed endotracheal tubes 9570E and 9480E); between and beyond, linear in the inner diameter.
    /// </summary>
    public static double TubeOuterDiameterMm(double innerMm) => 9.6 + (innerMm - 7.0) * (10.9 - 9.6);

    /// <summary>
    /// A trauma chest drain's size, French: 28, the small end of the 28-32 Fr ATLS 10th edition advises (down from 36-40 Fr; Bertoglio
    /// et al., J Thorac Dis 2019;11:S186-S191). French is 3 × the outer diameter in mm.
    /// </summary>
    public const double ChestDrainFrench = 28;

    /// <summary>A chest drain's wall, mm (a stand-in: no cited wall thickness; a 28 Fr drain's lumen is then 6.5 mm).</summary>
    public const double ChestDrainWallMm = 1.4;

    /// <summary>
    /// Width of a tube's radiopaque line, mm (a stand-in: no cited width; it shows as a thin white line along the tube, as on films).
    /// </summary>
    public const double StripeWidthMm = 1.0;

    /// <summary>
    /// A needle decompression catheter: 14 gauge (outer diameter 2.11 mm by the Stubs gauge), 8 cm long ("8-cm needles are more
    /// successful than 5-cm needles"), through the 4th or 5th intercostal space at the anterior axillary line (MSD Manual Professional,
    /// How To Do Needle Thoracostomy, 2025). Its wall is taken as radiopaque throughout (barium-loaded, as cannula plastics are).
    /// </summary>
    public const double NeedleOuterDiameterMm = 2.11, NeedleInnerDiameterMm = 1.6, NeedleLengthMm = 80;

    /// <summary>
    /// The landmarks of a mesh anatomy (LPS): the "Trachea" (air) structure's vertices in 2 mm slabs, their centres from the top to
    /// the bottom (the carina); the lung structures' boxes by side; the 5th and 6th ribs' lateral heights.
    /// </summary>
    public static ChestLandmarks FromMesh(AnatomicalPhantom anatomy)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        AnatomyStructure trachea = anatomy.Structures.FirstOrDefault(s => s.Name == "Trachea")
            ?? throw new InvalidOperationException("The anatomy has no trachea.");
        var points = new List<Vec3>(trachea.Vertices.Length / 3);
        for (int i = 0; i + 2 < trachea.Vertices.Length; i += 3) points.Add(new Vec3(trachea.Vertices[i], trachea.Vertices[i + 1], trachea.Vertices[i + 2]));
        Box3 right = Box3.Empty, left = Box3.Empty;
        foreach (AnatomyStructure s in anatomy.Structures.Where(s => s.TissueKey == "lung"))
        {
            var (min, max) = s.Bounds;
            var b = new Box3(min, max);
            if (min.X + max.X < 0) right = right.Union(b); else left = left.Union(b);
        }
        IReadOnlyList<Vec3> line = Centreline(points);
        double midX = line.Average(p => p.X);
        IEnumerable<Vec3> Rib(string name) => anatomy.Structures.Where(s => s.Name == name)
            .SelectMany(s => Enumerable.Range(0, s.Vertices.Length / 3).Select(i => new Vec3(s.Vertices[3 * i], s.Vertices[3 * i + 1], s.Vertices[3 * i + 2])));
        return new ChestLandmarks(line, right, left,
            SpaceZ(Rib("Right fifth rib"), Rib("Right sixth rib"), midX), SpaceZ(Rib("Left fifth rib"), Rib("Left sixth rib"), midX));
    }

    /// <summary>
    /// The landmarks of a labelled CT anatomy (LPS: the phantom frame with y flipped, <see cref="CtVoxelRadiographTracer.PhantomToLps"/>):
    /// the "trachea" label's centre per label slice, the "lung_" labels' boxes by side, the "rib_left_5/6" and "rib_right_5/6" lateral heights.
    /// </summary>
    public static ChestLandmarks FromCt(CtVoxelVolume volume, BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(labels);
        Transform3 toLps = CtVoxelRadiographTracer.PhantomToLps;
        Vec3 At(int a, int b, int c) => toLps.TransformPoint(volume.OriginMm + new Vec3(a * labels.DxMm, b * labels.DyMm, c * labels.DzMm));
        int tracheaId = labels.IdOf("trachea");
        if (tracheaId < 0) throw new InvalidOperationException("The labels have no trachea.");
        var want = new Dictionary<int, string> { [tracheaId] = "trachea" };
        foreach (int id in labels.IdsStartingWith("lung_")) want[id] = labels.Classes[id].Contains("left", StringComparison.OrdinalIgnoreCase) ? "lungL" : "lungR";
        foreach (string rib in new[] { "rib_left_5", "rib_left_6", "rib_right_5", "rib_right_6" })
            if (labels.IdOf(rib) is var r and >= 0) want[r] = rib;
        // points for the trachea and ribs (small); only a box for each lung (millions of voxels)
        var found = want.Values.Where(k => !k.StartsWith("lung", StringComparison.Ordinal)).Distinct().ToDictionary(k => k, _ => new List<Vec3>());
        var boxes = new Dictionary<string, Box3> { ["lungL"] = Box3.Empty, ["lungR"] = Box3.Empty };
        for (int c = 0; c < labels.Nz; c++)
            for (int b = 0; b < labels.Ny; b++)
                for (int a = 0; a < labels.Nx; a++)
                {
                    if (!want.TryGetValue(labels.Ids[((long)c * labels.Ny + b) * labels.Nx + a], out string? what)) continue;
                    Vec3 q = At(a, b, c);
                    if (found.TryGetValue(what, out var list)) list.Add(q);
                    else boxes[what] = boxes[what].Union(new Box3(q, q));
                }
        IReadOnlyList<Vec3> line = Centreline(found["trachea"]);
        double midX = line.Average(p => p.X);
        Box3 Box(string k) => boxes[k];
        IEnumerable<Vec3> Rib(string k) => found.TryGetValue(k, out var ps) ? ps : [];
        return new ChestLandmarks(line, Box("lungR"), Box("lungL"),
            SpaceZ(Rib("rib_right_5"), Rib("rib_right_6"), midX), SpaceZ(Rib("rib_left_5"), Rib("rib_left_6"), midX));
    }

    /// <summary>The device <paramref name="device"/> on <paramref name="m"/>, LPS.</summary>
    public static RadiographDevice Build(ChestDevice device, ChestLandmarks m)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(m);
        string pvc = BuiltInMaterials.Pvc.Key, opaque = BuiltInMaterials.RadiopaquePvc.Key;
        switch (device.Kind)
        {
            case ChestDeviceKind.EndotrachealTube:
            {
                Vec3 top = m.Trachea[0];
                var path = new List<Vec3> { top + new Vec3(0, -150, 95), top + new Vec3(0, -40, 85), top + new Vec3(0, -10, 45) };
                path.AddRange(DownTrachea(m.Trachea, 0, TipFromTop(m.Trachea, EndotrachealTipAboveCarinaMm)));
                return new RadiographDevice("endotracheal tube", Smooth(path), TubeOuterDiameterMm(device.TubeInnerDiameterMm) / 2,
                    device.TubeInnerDiameterMm / 2, pvc, StripeWidthMm / 2, opaque);
            }
            case ChestDeviceKind.CricothyroidotomyTube:
            {
                Vec3 top = m.Trachea[0];
                var path = new List<Vec3> { top + new Vec3(0, -140, -5), top + new Vec3(0, -30, -5), top + new Vec3(0, -8, -12) };
                path.AddRange(DownTrachea(m.Trachea, 20, Math.Min(80, TipFromTop(m.Trachea, EndotrachealTipAboveCarinaMm))));
                return new RadiographDevice("cricothyroidotomy tube", Smooth(path), TubeOuterDiameterMm(device.TubeInnerDiameterMm) / 2,
                    device.TubeInnerDiameterMm / 2, pvc, StripeWidthMm / 2, opaque);
            }
            case ChestDeviceKind.ChestDrain:
            {
                (Box3 lung, double z, double side) = Side(m, device.PatientLeft);
                double xl = side > 0 ? lung.Max.X : lung.Min.X, depth = lung.Max.Y - lung.Min.Y, y = lung.Min.Y + 0.45 * depth;
                var path = new List<Vec3>
                {
                    new(xl + side * 120, y, z - 40), new(xl + side * 30, y, z), new(xl - side * 8, y, z + 12),
                    new(xl - side * 22, lung.Min.Y + 0.6 * depth, (z + lung.Max.Z) / 2), new(xl - side * 35, lung.Min.Y + 0.65 * depth, lung.Max.Z - 40),
                };
                double od = ChestDrainFrench / 3;
                return new RadiographDevice("chest drain", Smooth(path), od / 2, od / 2 - ChestDrainWallMm, pvc, StripeWidthMm / 2, opaque);
            }
            case ChestDeviceKind.NeedleDecompression:
            {
                (Box3 lung, double z, double side) = Side(m, device.PatientLeft);
                double xl = side > 0 ? lung.Max.X : lung.Min.X, y = lung.Min.Y + 0.3 * (lung.Max.Y - lung.Min.Y);
                Vec3 hub = new(xl + side * 35, y, z);
                return new RadiographDevice("needle decompression catheter", [hub, hub - new Vec3(side * NeedleLengthMm, 0, 0)],
                    NeedleOuterDiameterMm / 2, NeedleInnerDiameterMm / 2, opaque);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(device), device.Kind, "No such device.");
        }
    }

    private static (Box3 Lung, double Z, double Side) Side(ChestLandmarks m, bool left)
    {
        Box3 lung = left ? m.LeftLung : m.RightLung;
        if (lung.IsEmpty) throw new InvalidOperationException("The anatomy has no lung on that side.");
        double z = left ? m.LeftFifthSpaceZ : m.RightFifthSpaceZ;
        if (double.IsNaN(z)) z = lung.Min.Z + 0.45 * (lung.Max.Z - lung.Min.Z); // no rib labels: about the 5th space's height
        return (lung, z, left ? +1 : -1); // LPS +x is the patient's left
    }

    /// <summary>The distance down the centre line from its top to the point <paramref name="aboveCarinaMm"/> above its bottom.</summary>
    private static double TipFromTop(IReadOnlyList<Vec3> line, double aboveCarinaMm)
    {
        double total = 0;
        for (int i = 1; i < line.Count; i++) total += (line[i] - line[i - 1]).Length;
        return Math.Max(10, total - aboveCarinaMm);
    }

    /// <summary>Points down the centre line from <paramref name="fromMm"/> to <paramref name="toMm"/> (distances from its top).</summary>
    private static IEnumerable<Vec3> DownTrachea(IReadOnlyList<Vec3> line, double fromMm, double toMm)
    {
        double s = 0;
        for (int i = 0; i < line.Count; i++)
        {
            if (i > 0)
            {
                double step = (line[i] - line[i - 1]).Length;
                if (s + step >= toMm)
                {
                    yield return line[i - 1] + (line[i] - line[i - 1]) * ((toMm - s) / step);
                    yield break;
                }
                s += step;
            }
            if (s >= fromMm) yield return line[i];
        }
    }

    /// <summary>Centres of <paramref name="points"/> in 4 mm slabs of z, from the top down, lightly smoothed.</summary>
    internal static IReadOnlyList<Vec3> Centreline(IReadOnlyList<Vec3> points)
    {
        if (points.Count == 0) throw new InvalidOperationException("No airway points.");
        const double slab = 4;
        var centres = points.GroupBy(p => (int)Math.Floor(p.Z / slab)).OrderByDescending(g => g.Key)
            .Select(g => new Vec3(g.Average(p => p.X), g.Average(p => p.Y), g.Average(p => p.Z))).ToList();
        if (centres.Count < 3) return centres;
        var smooth = new List<Vec3> { centres[0] };
        for (int i = 1; i < centres.Count - 1; i++) smooth.Add((centres[i - 1] + centres[i] * 2 + centres[i + 1]) * 0.25);
        smooth.Add(centres[^1]);
        return smooth;
    }

    /// <summary>The height of the space between two ribs at the side: each rib's points within 15 % of its furthest reach from the midline, their mean z, halved.</summary>
    private static double SpaceZ(IEnumerable<Vec3> upper, IEnumerable<Vec3> lower, double midX)
    {
        static double Lateral(List<Vec3> ps, double mid)
        {
            if (ps.Count == 0) return double.NaN;
            double reach = ps.Max(p => Math.Abs(p.X - mid));
            return ps.Where(p => Math.Abs(p.X - mid) >= 0.85 * reach).Average(p => p.Z);
        }
        double a = Lateral(upper.ToList(), midX), b = Lateral(lower.ToList(), midX);
        return (a + b) / 2;
    }

    /// <summary>A path's corners rounded (Chaikin, two passes; the ends kept).</summary>
    private static IReadOnlyList<Vec3> Smooth(List<Vec3> path)
    {
        IReadOnlyList<Vec3> p = path;
        for (int pass = 0; pass < 2; pass++)
        {
            var next = new List<Vec3> { p[0] };
            for (int i = 0; i + 1 < p.Count; i++)
            {
                next.Add(p[i] * 0.75 + p[i + 1] * 0.25);
                next.Add(p[i] * 0.25 + p[i + 1] * 0.75);
            }
            next.Add(p[^1]);
            p = next;
        }
        return p;
    }
}
