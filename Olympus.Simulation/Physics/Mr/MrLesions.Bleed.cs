using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// The brain bleed on an MR head model (stand-in values, user OK 2026-12-03): the same bleed the CT head shows
/// (<see cref="IntracranialBleed"/>: kind, side, size, centre). Subdural and epidural are painted under the inner table with CT's own
/// profile (<see cref="CtLesions.Profile"/>: the subdural crescent over <see cref="CtLesions.SubduralExtentDeg"/>, the epidural lens of
/// <see cref="CtLesions.EpiduralLensMm"/> over <see cref="CtLesions.EpiduralExtentDeg"/>, stopped at the falx and faded out below the
/// tentorium); an intraparenchymal haemorrhage is CT's clot (site, depth, volume, stretches) as a smooth ellipsoid. Hyperacute blood:
/// the core is oxygenated blood with Silvera's ADC, and a thin rim against the brain is deoxygenated (the T2-dark rim of hyperacute
/// haematomas: Atlas and Thulborn, AJNR 1998;19:1471-1477). The brain is replaced, not pushed: no mass effect on MR yet.
/// </summary>
public static partial class MrLesions
{
    /// <summary>The bleed's fraction maps: core (oxygenated) and rim (deoxygenated).</summary>
    public const string ClotCore = "blood-arterial#clot", ClotRim = "blood-venous#clot-rim";

    /// <summary>
    /// ADC of a hyperacute (oxyhaemoglobin) haematoma's core, mm²/s: 695 ± 106 × 10⁻⁶ at 1.5 T, b = 1000, n = 11 (Silvera et al., AJNR
    /// 2005;26:236-241; ratio to the other hemisphere 0.81). The core is bright on T2 and DWI there, as oxygenated blood is here.
    /// </summary>
    public const double HyperacuteClotAdc = 0.000695;

    /// <summary>
    /// Stand-in: T2 of the deoxygenated rim, ms, the venous blood T2 measured at 3 T (sagittal sinus, Yv 64.8 %: Lu and Ge 2008, the tissue
    /// library's value), used at 1.5 T too because the library has no 1.5 T deoxygenated value. Gives the rim's T2-dark band.
    /// </summary>
    public const double ClotRimT2Ms = 62.4;

    /// <summary>Stand-in: thickness of the deoxygenated rim against the brain, mm (Atlas and Thulborn show a thin band; no width given).</summary>
    public const double ClotRimMm = 1.5;

    /// <summary>A voxel is skull when its cortical-bone fraction is at least this (the inner table).</summary>
    public const double TableBoneFraction = 0.5;

    private const double RayStartMm = 35.0, RayEndMm = 120.0, RayStepMm = 0.25;
    private const int AzimuthSteps = 360, ElevationSteps = 121; // 1° grid, elevation −30° … +90° (CT's grid)
    private const double ElevationMinDeg = -30.0;

    /// <summary>
    /// <paramref name="model"/> with <paramref name="bleed"/> painted (under the inner table, or inside the brain for an intraparenchymal
    /// one), the vault seen from
    /// <paramref name="headCentreMm"/> (LPS mm: +x the patient's left, +y posterior, +z superior; the bleed's azimuth 0 is anterior, 90
    /// lateral). Where blood goes, every non-bone tissue gives up that fraction to <see cref="ClotCore"/> or, within
    /// <see cref="ClotRimMm"/> of the blood's inner surface, <see cref="ClotRim"/>. Returns the new model (untouched maps shared) and the
    /// blood's volume, mL. Kinds <see cref="Draws"/> rejects are not painted (volume 0, the model itself back).
    /// </summary>
    public static (MrHeadModel Model, double VolumeMl) WithBleed(MrHeadModel model, (double X, double Y, double Z) headCentreMm, IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(bleed);
        if (!Draws(bleed.Kind) || !(bleed.ThicknessMm > 0)) return (model, 0);
        if (CtLesions.IsCsfKind(bleed.Kind)) return WithCsfBleed(model, headCentreMm, bleed);
        if (bleed.Kind == BleedKind.Contusion) return WithContusion(model, headCentreMm, bleed);
        var keys = model.TissueKeys.ToList();
        int bone = keys.IndexOf("bone-cortical");
        if (bone < 0) throw new ArgumentException("The model has no bone-cortical map: the inner table cannot be found.", nameof(model));
        float[] table = InnerTable(model, headCentreMm, bone);
        foreach (string key in new[] { ClotCore, ClotRim })
            if (!keys.Contains(key)) keys.Add(key);
        int core = keys.IndexOf(ClotCore), rim = keys.IndexOf(ClotRim);

        // Pass 1: where the blood goes (voxel, fraction, rim or core), per z-slice; the model is only read.
        var found = bleed.Kind == BleedKind.Intraparenchymal
            ? FindParenchymal(model, headCentreMm, bleed, table)
            : FindUnderTable(model, headCentreMm, bleed, table);

        // Pass 2: copy the maps the blood takes from (the rest stay shared), then move each voxel's share into the clot maps.
        long voxels = (long)model.Nx * model.Ny * model.Nz;
        var maps = new byte[keys.Count][];
        for (int t = 0; t < keys.Count; t++)
        {
            if (t >= model.TissueKeys.Count) { maps[t] = new byte[voxels]; continue; }
            byte[] own = model.SharedFractions(t);
            bool touched = t != bone && found.Any(list => list.Any(e => own[e.Idx] != 0));
            maps[t] = touched ? (byte[])own.Clone() : own;
        }
        double voxelMl = model.SpacingMm * model.SpacingMm * model.SpacingMm / 1000.0;
        var partial = new double[model.Nz];
        Parallel.For(0, model.Nz, k =>
        {
            double sum = 0;
            foreach (var (idx, f, isRim) in found[k])
            {
                int soft = 255 - maps[bone][idx]; // the voxel's room outside the bone (tissue, CSF and air)
                if (soft <= 0) continue;
                // Blood takes fraction f of that room: every soft tissue gives up f of itself (the brain is replaced, not pushed).
                for (int t = 0; t < maps.Length; t++)
                {
                    if (t == bone || t == core || t == rim) continue;
                    byte v = maps[t][idx];
                    if (v != 0) maps[t][idx] = (byte)Math.Round(v * (1 - f));
                }
                double blood = f * soft;
                int target = isRim ? rim : core;
                maps[target][idx] = (byte)Math.Clamp(maps[target][idx] + Math.Round(blood), 0, 255);
                sum += blood / 255.0 * voxelMl;
            }
            partial[k] = sum;
        });
        double ml = partial.Sum();
        return (new MrHeadModel(model.Nx, model.Ny, model.Nz, model.SpacingMm, model.OriginMm, keys, maps), ml);
    }

    /// <summary>
    /// The hyperacute clot's overrides at <paramref name="fieldTesla"/>: core = oxygenated blood (the library's blood-arterial) with
    /// <see cref="HyperacuteClotAdc"/> (clotted, not flowing); rim = deoxygenated blood (blood-venous, its susceptibility) with the same ADC
    /// and the stand-in T2 (T2* equal) <see cref="ClotRimT2Ms"/>.
    /// </summary>
    public static IReadOnlyDictionary<string, TissueOverride> HyperacuteClot(double fieldTesla)
    {
        _ = fieldTesla; // the values do not depend on the field (the rim's T2 is a stand-in at both)
        const string reason = "hyperacute haematoma (stand-in): ADC Silvera 2005; T2-dark deoxygenated rim, Atlas & Thulborn 1998";
        return new Dictionary<string, TissueOverride>
        {
            [ClotCore] = new("blood-arterial", reason) { AdcMm2PerS = HyperacuteClotAdc },
            [ClotRim] = new("blood-venous", reason) { AdcMm2PerS = HyperacuteClotAdc, T2Ms = ClotRimT2Ms, T2StarMs = ClotRimT2Ms },
        };
    }

    /// <summary>
    /// The kinds <see cref="WithBleed"/> draws: subdural and epidural under the table, intraparenchymal inside the brain, subarachnoid
    /// and intraventricular in the CSF (<see cref="WithCsfBleed"/>, D206), contusions as CT's clusters (<see cref="WithContusion"/>, D210):
    /// every kind CT paints.
    /// </summary>
    public static bool Draws(BleedKind kind) =>
        kind is BleedKind.AcuteSubdural or BleedKind.Epidural or BleedKind.Intraparenchymal or BleedKind.Contusion || CtLesions.IsCsfKind(kind);

    /// <summary>Unit vector from the head's centre towards <paramref name="bleed"/>'s centre (LPS: anterior is −y; CT's frame has it +y).</summary>
    private static (double X, double Y, double Z) Direction(IntracranialBleed bleed)
    {
        double side = bleed.Side == BleedSide.Left ? 1.0 : -1.0;
        double az = bleed.AzimuthDeg * Math.PI / 180, el = bleed.ElevationDeg * Math.PI / 180;
        return (side * Math.Sin(az) * Math.Cos(el), -Math.Cos(az) * Math.Cos(el), Math.Sin(el));
    }

    /// <summary>The table's distance along <paramref name="d"/> (LPS unit vector), or NaN.</summary>
    private static double TableAlong(float[] table, (double X, double Y, double Z) d) =>
        TableAt(table, Math.Atan2(Math.Abs(d.X), -d.Y), Math.Asin(Math.Clamp(d.Z, -1, 1)) * 180 / Math.PI, d.X >= 0 ? 1.0 : -1.0);

    /// <summary>
    /// A subdural or epidural: blood within CT's thickness profile (<see cref="CtLesions.Profile"/>, with the epidural lens under the table
    /// at the bleed's centre) below the inner table, on the bleed's side of the falx; the rim is the blood within <see cref="ClotRimMm"/> of
    /// its inner surface.
    /// </summary>
    private static List<(long Idx, float F, bool Rim)>[] FindUnderTable(MrHeadModel model, (double X, double Y, double Z) c, IntracranialBleed bleed, float[] table)
    {
        double side = bleed.Side == BleedSide.Left ? 1.0 : -1.0;
        var dir = Direction(bleed);
        double lensTable = TableAlong(table, dir);
        if (double.IsNaN(lensTable)) lensTable = CtLesions.LensTableRadiusMm;
        double extent = bleed.ExtentDeg * Math.PI / 180, edge = model.SpacingMm;
        var found = new List<(long, float, bool)>[model.Nz];
        Parallel.For(0, model.Nz, k =>
        {
            var list = new List<(long, float, bool)>();
            double z = model.OriginMm.Z + k * model.SpacingMm - c.Z;
            for (int j = 0; j < model.Ny; j++)
            {
                double y = model.OriginMm.Y + j * model.SpacingMm - c.Y;
                for (int i = 0; i < model.Nx; i++)
                {
                    double x = model.OriginMm.X + i * model.SpacingMm - c.X;
                    if (side * x < 1.0) continue; // the falx
                    double r = Math.Sqrt(x * x + y * y + z * z);
                    if (r < RayStartMm || r > RayEndMm) continue;
                    double alpha = Math.Acos(Math.Clamp((x * dir.X + y * dir.Y + z * dir.Z) / r, -1, 1));
                    if (alpha >= extent) continue;
                    double elevation = Math.Asin(Math.Clamp(z / r, -1, 1)) * 180 / Math.PI;
                    double rIn = TableAt(table, Math.Atan2(Math.Abs(x), -y), elevation, side);
                    if (double.IsNaN(rIn) || r > rIn + edge) continue;
                    double thick = CtLesions.Profile(bleed, alpha / extent, elevation, lensTable);
                    if (thick <= 0) continue;
                    double inner = rIn - thick;
                    double f = Math.Clamp((r - inner) / edge + 0.5, 0, 1) * Math.Clamp((rIn - r) / edge + 0.5, 0, 1);
                    if (f > 0) list.Add((model.Index(i, j, k), (float)f, r - inner < ClotRimMm));
                }
            }
            found[k] = list;
        });
        return found;
    }

    /// <summary>CT's stretches of an intraparenchymal clot along left–right, front–back and up–down (<see cref="CtLesions"/>' Clot).</summary>
    private const double IphStretchX = 0.97, IphStretchY = 1.08, IphStretchZ = 0.95;

    /// <summary>
    /// The intraparenchymal clot's ellipsoid: centre (LPS mm, <see cref="IntracranialBleed.DepthMm"/> below the inner table along the
    /// site's direction from <paramref name="c"/>) and the radius before CT's stretches, so the ellipsoid holds <see cref="IntracranialBleed.VolumeMl"/>.
    /// </summary>
    private static ((double X, double Y, double Z) Centre, double Radius) IphClot((double X, double Y, double Z) c, IntracranialBleed bleed, float[] table)
    {
        var dir = Direction(bleed);
        double rIn = TableAlong(table, dir);
        if (double.IsNaN(rIn)) rIn = CtLesions.LensTableRadiusMm;
        double d = Math.Max(5.0, rIn - bleed.DepthMm);
        double radius = CtLesions.EquivalentDiameterMm(bleed.VolumeMl) / 2 / Math.Cbrt(IphStretchX * IphStretchY * IphStretchZ);
        return ((c.X + d * dir.X, c.Y + d * dir.Y, c.Z + d * dir.Z), radius);
    }

    /// <summary>
    /// An intraparenchymal haemorrhage: CT's clot (its site's direction, its depth below the inner table, its volume, CT's stretches) as a
    /// smooth ellipsoid (CT's lobulation is not drawn), inside the skull only; the rim is the clot's outer <see cref="ClotRimMm"/>.
    /// </summary>
    private static List<(long Idx, float F, bool Rim)>[] FindParenchymal(MrHeadModel model, (double X, double Y, double Z) c, IntracranialBleed bleed, float[] table)
    {
        var (centre, radius) = IphClot(c, bleed, table);
        double scale = Math.Cbrt(IphStretchX * IphStretchY * IphStretchZ);
        double reach = radius * IphStretchY + 2 * model.SpacingMm, edge = model.SpacingMm;
        int I(double v, double o) => (int)Math.Floor((v - o) / model.SpacingMm);
        int i0 = Math.Max(0, I(centre.X - reach, model.OriginMm.X)), i1 = Math.Min(model.Nx - 1, I(centre.X + reach, model.OriginMm.X) + 1);
        int j0 = Math.Max(0, I(centre.Y - reach, model.OriginMm.Y)), j1 = Math.Min(model.Ny - 1, I(centre.Y + reach, model.OriginMm.Y) + 1);
        int k0 = Math.Max(0, I(centre.Z - reach, model.OriginMm.Z)), k1 = Math.Min(model.Nz - 1, I(centre.Z + reach, model.OriginMm.Z) + 1);
        var found = new List<(long, float, bool)>[model.Nz];
        for (int k = 0; k < model.Nz; k++) found[k] = [];
        if (k0 > k1) return found;
        Parallel.For(k0, k1 + 1, k =>
        {
            var list = found[k];
            double z = model.OriginMm.Z + k * model.SpacingMm;
            for (int j = j0; j <= j1; j++)
            {
                double y = model.OriginMm.Y + j * model.SpacingMm;
                for (int i = i0; i <= i1; i++)
                {
                    double x = model.OriginMm.X + i * model.SpacingMm;
                    double ux = (x - centre.X) / IphStretchX, uy = (y - centre.Y) / IphStretchY, uz = (z - centre.Z) / IphStretchZ;
                    double dist = (Math.Sqrt(ux * ux + uy * uy + uz * uz) - radius) * scale; // ≈ mm from the surface, negative inside
                    double f = Math.Clamp(-dist / edge + 0.5, 0, 1);
                    if (f <= 0) continue;
                    double rx = x - c.X, ry = y - c.Y, rz = z - c.Z, rr = Math.Sqrt(rx * rx + ry * ry + rz * rz);
                    if (rr >= 1)
                    {
                        double under = TableAlong(table, (rx / rr, ry / rr, rz / rr));
                        if (double.IsNaN(under) || rr > under - 0.5) continue; // inside the skull only
                    }
                    list.Add((model.Index(i, j, k), (float)f, -dist < ClotRimMm));
                }
            }
        });
        return found;
    }

    /// <summary>
    /// The inner table's distance from <paramref name="centre"/> on a 1° grid of azimuth (from anterior towards the patient's left, both
    /// sides: [0, 180) left, [180, 360) right) and elevation; NaN where a ray finds no bone.
    /// </summary>
    private static float[] InnerTable(MrHeadModel model, (double X, double Y, double Z) centre, int bone)
    {
        var table = new float[AzimuthSteps * ElevationSteps];
        Parallel.For(0, ElevationSteps, e =>
        {
            double el = (ElevationMinDeg + e) * Math.PI / 180;
            for (int a = 0; a < AzimuthSteps; a++)
            {
                double az = a * Math.PI / 180; // 0 anterior, 90 left, 180 posterior, 270 right
                double dx = Math.Sin(az) * Math.Cos(el), dy = -Math.Cos(az) * Math.Cos(el), dz = Math.Sin(el);
                float found = float.NaN;
                for (double r = RayStartMm; r <= RayEndMm; r += RayStepMm)
                    if (model.FractionAt(bone, centre.X + r * dx, centre.Y + r * dy, centre.Z + r * dz) >= TableBoneFraction) { found = (float)r; break; }
                table[e * AzimuthSteps + a] = found;
            }
        });
        return table;
    }

    /// <summary>The table at <paramref name="azimuth"/> (radians, 0 anterior to π posterior, on <paramref name="side"/>), bilinear on the grid.</summary>
    private static double TableAt(float[] table, double azimuth, double elevationDeg, double side)
    {
        double azDeg = azimuth * 180 / Math.PI;
        if (side < 0) azDeg = 360 - azDeg; // the right side runs 360 → 180
        double fa = (azDeg % 360 + 360) % 360, fe = Math.Clamp(elevationDeg - ElevationMinDeg, 0, ElevationSteps - 1);
        int a0 = (int)Math.Floor(fa) % AzimuthSteps, a1 = (a0 + 1) % AzimuthSteps, e0 = (int)Math.Floor(fe), e1 = Math.Min(e0 + 1, ElevationSteps - 1);
        double wa = fa - Math.Floor(fa), we = fe - e0;
        double v00 = table[e0 * AzimuthSteps + a0], v01 = table[e0 * AzimuthSteps + a1], v10 = table[e1 * AzimuthSteps + a0], v11 = table[e1 * AzimuthSteps + a1];
        return (1 - we) * ((1 - wa) * v00 + wa * v01) + we * ((1 - wa) * v10 + wa * v11); // NaN if any corner is
    }
}
