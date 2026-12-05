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

    /// <summary>A central venous catheter through the right internal jugular vein, its tip at the cavoatrial junction (D247).</summary>
    CentralLine,

    /// <summary>Two defibrillation pads, anterolateral: right of the sternum below the clavicle, and the apical one at V6 (D247).</summary>
    DefibPads,

    /// <summary>Three ECG electrodes on the torso (Mason-Likar: under each clavicle and the left lower chest), with their leads (D247).</summary>
    EcgElectrodes,
}

/// <summary>A device's shapes: its tubes and wires, and its flat layers (pads).</summary>
public sealed record ChestDeviceShapes(IReadOnlyList<RadiographDevice> Tubes, IReadOnlyList<RadiographPlate> Plates);

/// <summary>One device to place: its kind, the patient's side for a chest one, and a tracheal tube's inner diameter (mm).</summary>
public sealed record ChestDevice(ChestDeviceKind Kind, bool PatientLeft = false, double TubeInnerDiameterMm = 7.0);

/// <summary>
/// Where the devices go in one anatomy, LPS (mm): the trachea's centre line from its top to the carina, each lung's box and the height
/// of the 5th intercostal space at each side's lateral chest wall (midway between the 5th and 6th ribs where they are furthest out).
/// </summary>
public sealed record ChestLandmarks(IReadOnlyList<Vec3> Trachea, Box3 RightLung, Box3 LeftLung, double RightFifthSpaceZ, double LeftFifthSpaceZ)
{
    /// <summary>The right internal jugular vein, right brachiocephalic vein and superior vena cava's centre line, top down (D247); empty when unknown.</summary>
    public IReadOnlyList<Vec3> RightVein { get; init; } = [];

    /// <summary>The front of the sternum (LPS y, the most anterior bone point) and its right edge (LPS x); NaN when unknown.</summary>
    public double SternumFrontY { get; init; } = double.NaN;

    /// <inheritdoc cref="SternumFrontY"/>
    public double SternumRightX { get; init; } = double.NaN;

    /// <summary>The lowest point of each clavicle (LPS z); NaN when unknown.</summary>
    public double RightClavicleLowZ { get; init; } = double.NaN;

    /// <inheritdoc cref="RightClavicleLowZ"/>
    public double LeftClavicleLowZ { get; init; } = double.NaN;
}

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
        var veins = Rib("Right internal jugular vein").Concat(Rib("Right brachiocephalic vein")).Concat(Rib("Superior vena cava")).ToList();
        var sternum = Rib("Body of sternum").Concat(Rib("Manubrium")).ToList();
        var rc = Rib("Right clavicle").ToList();
        var lc = Rib("Left clavicle").ToList();
        return new ChestLandmarks(line, right, left,
            SpaceZ(Rib("Right fifth rib"), Rib("Right sixth rib"), midX), SpaceZ(Rib("Left fifth rib"), Rib("Left sixth rib"), midX))
        {
            RightVein = veins.Count > 0 ? Centreline(veins) : [],
            SternumFrontY = sternum.Count > 0 ? sternum.Min(p => p.Y) : double.NaN,
            SternumRightX = sternum.Count > 0 ? sternum.Min(p => p.X) : double.NaN,
            RightClavicleLowZ = rc.Count > 0 ? rc.Min(p => p.Z) : double.NaN,
            LeftClavicleLowZ = lc.Count > 0 ? lc.Min(p => p.Z) : double.NaN,
        };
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
        foreach (string rib in new[] { "rib_left_5", "rib_left_6", "rib_right_5", "rib_right_6", "superior_vena_cava", "brachiocephalic_vein_right",
                     "common_carotid_artery_right", "sternum", "clavicula_right", "clavicula_left" })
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
        // no jugular label: the vein runs beside the common carotid, lateral and in front of it (InternalJugularFromCarotidMm)
        double bcvTop = found.TryGetValue("brachiocephalic_vein_right", out var bv) && bv.Count > 0 ? bv.Max(q => q.Z) : double.NegativeInfinity;
        var veins = Rib("common_carotid_artery_right").Select(p => p + InternalJugularFromCarotidMm)
            .Where(p => p.Z > bcvTop)
            .Concat(Rib("brachiocephalic_vein_right")).Concat(Rib("superior_vena_cava")).ToList();
        var sternum = Rib("sternum").ToList();
        var rc = Rib("clavicula_right").ToList();
        var lc = Rib("clavicula_left").ToList();
        return new ChestLandmarks(line, Box("lungR"), Box("lungL"),
            SpaceZ(Rib("rib_right_5"), Rib("rib_right_6"), midX), SpaceZ(Rib("rib_left_5"), Rib("rib_left_6"), midX))
        {
            RightVein = veins.Count > 0 ? Centreline(veins) : [],
            SternumFrontY = sternum.Count > 0 ? sternum.Min(p => p.Y) : double.NaN,
            SternumRightX = sternum.Count > 0 ? sternum.Min(p => p.X) : double.NaN,
            RightClavicleLowZ = rc.Count > 0 ? rc.Min(p => p.Z) : double.NaN,
            LeftClavicleLowZ = lc.Count > 0 ? lc.Min(p => p.Z) : double.NaN,
        };
    }

    /// <summary>
    /// Where the right internal jugular vein lies from the right common carotid artery's centre, LPS mm: 12 mm toward the patient's right
    /// and 5 mm in front (a stand-in: the vein lies anterolateral to the artery in the carotid sheath; no measured offset is used).
    /// </summary>
    public static readonly Vec3 InternalJugularFromCarotidMm = new(-12, -5, 0);

    /// <summary>
    /// A central venous catheter: 7 Fr (2.33 mm), the size of the usual adult triple-lumen catheters (BD CentroVena and Arrow 7 Fr
    /// triple-lumen kits, 16 and 20 cm), its polyurethane radiopaque throughout (barium-loaded, <see cref="BuiltInMaterials.RadiopaquePvc"/>
    /// as its stand-in); the lumens taken as one of 1.2 mm (a stand-in). Its tip sits at the cavoatrial junction, the lowest point of the
    /// superior vena cava, the tip position with the best safety profile in adults (the 1998 NAVAN position statement; reviewed 2024).
    /// </summary>
    public const double CentralLineOuterMm = 7.0 / 3, CentralLineInnerMm = 1.2;

    /// <summary>
    /// A defibrillation pad: 75 cm² (a radiolucent adult pad's conductor area, Philips pad data sheet; adult pads 8-12 cm across, AHA via
    /// ZOLL), taken as 10 × 7.5 cm of <see cref="PadGelMm"/> hydrogel (water) under a <see cref="PadBackingMm"/> PVC backing (stand-ins:
    /// radiolucent pads "cast slight shadow" at adult X-ray levels, and a metal foil far thinner than a pixel would be point-sampled into a
    /// solid line edge-on), with its cable's connector at the centre (a copper disc, <see cref="PadConnectorMm"/> across, a stand-in).
    /// Placed anterolateral (ERC 2021 adult ALS: one pad right of the sternum below the clavicle, the apical one in the mid-axillary line
    /// level with V6).
    /// </summary>
    public const double PadLongMm = 100, PadShortMm = 75, PadBackingMm = 0.5, PadGelMm = 1.0, PadConnectorMm = 6.0;

    /// <summary>
    /// An ECG electrode's snap: a metal stud about 4 mm across (nickel-plated brass or steel: Med-Linket, Radiolucent ECG electrodes, 2026),
    /// <see cref="EcgSnapHeightMm"/> tall (a stand-in), copper as its material's stand-in; its lead a copper core
    /// <see cref="LeadCoreMm"/> across (a stand-in). Placed as Mason and Likar's torso leads (Am Heart J 1966;71:196-205): under each
    /// clavicle, and the left lower chest below the costal margin.
    /// </summary>
    public const double EcgSnapMm = 4.0, EcgSnapHeightMm = 2.5, LeadCoreMm = 0.4;

    /// <summary>Skin over the front of the sternum, and over the side of the chest beyond the lung, mm (stand-ins for where the skin is).</summary>
    public const double SternalSkinMm = 8, LateralWallMm = 25;

    /// <summary>The shapes of <paramref name="device"/> on <paramref name="m"/>, LPS: a tube kind's one tube, or the pads' plates and leads, or the electrodes' snaps and leads.</summary>
    public static ChestDeviceShapes Shapes(ChestDevice device, ChestLandmarks m)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(m);
        switch (device.Kind)
        {
            case ChestDeviceKind.CentralLine:
            {
                if (m.RightVein.Count < 2) throw new InvalidOperationException("The anatomy has no right jugular, brachiocephalic or caval vein.");
                Vec3 top = m.RightVein[0];
                var path = new List<Vec3> { top + new Vec3(-25, -80, 40), top + new Vec3(-8, -30, 12) }; // the hub and lines outside, then in through the neck
                path.AddRange(m.RightVein);
                return new ChestDeviceShapes([new RadiographDevice("central venous catheter", Smooth(path), CentralLineOuterMm / 2, CentralLineInnerMm / 2,
                    BuiltInMaterials.RadiopaquePvc.Key)], []);
            }
            case ChestDeviceKind.DefibPads:
            {
                double front = Front(m);
                double rightX = double.IsNaN(m.SternumRightX) ? (m.RightLung.Min.X + m.RightLung.Max.X) / 2 : m.SternumRightX - PadShortMm / 2 - 10;
                double rightZ = (double.IsNaN(m.RightClavicleLowZ) ? m.RightLung.Max.Z - 40 : m.RightClavicleLowZ) - PadLongMm / 2 - 10;
                var right = new Vec3(rightX, front, rightZ); // on the skin; the gel and backing lie outward from it
                double apexX = m.LeftLung.Max.X + LateralWallMm;
                var apex = new Vec3(apexX, (m.LeftLung.Min.Y + m.LeftLung.Max.Y) / 2, double.IsNaN(m.LeftFifthSpaceZ) ? m.LeftLung.Min.Z + 0.45 * (m.LeftLung.Max.Z - m.LeftLung.Min.Z) : m.LeftFifthSpaceZ);
                var x = new Vec3(1, 0, 0); var y = new Vec3(0, 1, 0); var z = new Vec3(0, 0, 1);
                IReadOnlyList<RadiographPlate> Pad(string name, Vec3 c, Vec3 u, Vec3 v, Vec3 outward) =>
                [
                    new(name + " backing", c + outward * (PadGelMm + PadBackingMm / 2), u, v, PadShortMm / 2, PadLongMm / 2, PadBackingMm, BuiltInMaterials.Pvc.Key),
                    new(name + " gel", c + outward * (PadGelMm / 2), u, v, PadShortMm / 2, PadLongMm / 2, PadGelMm, BuiltInMaterials.Water.Key),
                ];
                var ahead = new Vec3(0, -1, 0);
                var plates = Pad("right pad", right, x, z, ahead).Concat(Pad("apical pad", apex, y, z, x)).ToList();
                Vec3 rc = right + ahead * (PadGelMm + PadBackingMm), ac = apex + x * (PadGelMm + PadBackingMm);
                var parts = new[]
                {
                    new RadiographDevice("right pad connector", [rc, rc + ahead * 2], PadConnectorMm / 2, 0, BuiltInMaterials.Copper.Key),
                    new RadiographDevice("apical pad connector", [ac, ac + x * 2], PadConnectorMm / 2, 0, BuiltInMaterials.Copper.Key),
                    Lead("right pad lead", rc + ahead * 2, right + new Vec3(-60, -40, 420)),
                    Lead("apical pad lead", ac + x * 2, apex + new Vec3(80, -40, 420)),
                };
                return new ChestDeviceShapes(parts, plates);
            }
            case ChestDeviceKind.EcgElectrodes:
            {
                double front = Front(m);
                double rz = double.IsNaN(m.RightClavicleLowZ) ? m.RightLung.Max.Z - 40 : m.RightClavicleLowZ - 15;
                double lz = double.IsNaN(m.LeftClavicleLowZ) ? m.LeftLung.Max.Z - 40 : m.LeftClavicleLowZ - 15;
                double midX = m.Trachea.Average(p => p.X);
                Vec3[] sites =
                [
                    new((m.RightLung.Min.X + m.RightLung.Max.X) / 2, front + 10, rz),                       // RA: under the right clavicle (the skin curves back from the sternum)
                    new((m.LeftLung.Min.X + m.LeftLung.Max.X) / 2, front + 10, lz),                         // LA: under the left clavicle
                    new(m.LeftLung.Max.X - 20, Math.Min(m.LeftLung.Min.Y, front + 60), m.LeftLung.Min.Z - 30), // LL: left lower chest, round toward the side
                ];
                var tubes = new List<RadiographDevice>();
                string[] names = ["RA", "LA", "LL"];
                for (int i = 0; i < sites.Length; i++)
                {
                    Vec3 s = sites[i];
                    tubes.Add(new RadiographDevice($"ECG electrode {names[i]}", [s, s + new Vec3(0, -EcgSnapHeightMm, 0)], EcgSnapMm / 2, 0, BuiltInMaterials.Copper.Key));
                    tubes.Add(Lead($"ECG lead {names[i]}", s + new Vec3(0, -EcgSnapHeightMm, 0), new Vec3(midX + (s.X - midX) * 0.5, s.Y - 30, Math.Max(s.Z, Math.Max(rz, lz)) + 400)));
                }
                return new ChestDeviceShapes(tubes, []);
            }
            default:
                return new ChestDeviceShapes([Build(device, m)], []);
        }
    }

    // A lead wire's copper core from a device up and away over the shoulders (a gentle curve, off the patient).
    private static RadiographDevice Lead(string name, Vec3 from, Vec3 to)
    {
        Vec3 mid = (from + to) * 0.5 + new Vec3(0, -20, 0);
        return new RadiographDevice(name, Smooth([from, from + new Vec3(0, -8, 15), mid, to]), LeadCoreMm / 2, 0, BuiltInMaterials.Copper.Key);
    }

    // The anterior skin in front of the chest (LPS y): the sternum's front less the skin over it, or the lungs' front less the chest wall.
    private static double Front(ChestLandmarks m) => double.IsNaN(m.SternumFrontY)
        ? Math.Min(m.RightLung.Min.Y, m.LeftLung.Min.Y) - LateralWallMm
        : m.SternumFrontY - SternalSkinMm;

    /// <summary>The tube or catheter <paramref name="device"/> on <paramref name="m"/>, LPS (the tube kinds; see <see cref="Shapes"/> for the rest).</summary>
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
