using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>Where in the brain a parenchymal bleed (<see cref="BleedKind.Intraparenchymal"/>, <see cref="BleedKind.Contusion"/>) sits.</summary>
public enum ParenchymalSite
{
    /// <summary>Lobar: frontal subcortical white matter, ~25 mm under the table (amyloid, anticoagulant and post-thrombolysis bleeds).</summary>
    Lobar,

    /// <summary>Deep: putamen and external capsule beside the lateral ventricle (hypertensive bleeds).</summary>
    Deep,

    /// <summary>Inferior frontal cortex over the orbital roof (the commonest contusion site, coup or contrecoup).</summary>
    InferiorFrontal,

    /// <summary>Anterior temporal pole in the middle cranial fossa (the other common contusion site).</summary>
    AnteriorTemporal,
}

public sealed partial record IntracranialBleed
{
    /// <summary>For a parenchymal bleed: depth of its centre below the inner table along its direction, mm.</summary>
    public double DepthMm { get; init; } = 25.0;

    /// <summary>For a parenchymal bleed: hours since it began; the oedema around it widens and darkens with age.</summary>
    public double AgeHours { get; init; } = 12.0;

    /// <summary>For a parenchymal bleed: its asked volume, mL (<see cref="ThicknessMm"/> holds the diameter of a sphere of that volume).</summary>
    public double VolumeMl => Math.PI / 6.0 * ThicknessMm * ThicknessMm * ThicknessMm / 1000.0;

    /// <summary>
    /// An acute intraparenchymal haemorrhage of <paramref name="volumeMl"/> mL (ABC/2 volume) at <paramref name="site"/> on
    /// <paramref name="side"/>, <paramref name="ageHours"/> old: a lobulated clot of CQ500's density (<see cref="CtLesions.IphBloodHu"/>)
    /// inside a low-density oedema rim, pushing the brain by its volume.
    /// </summary>
    public static IntracranialBleed Intraparenchymal(BleedSide side, double volumeMl, ParenchymalSite site = ParenchymalSite.Lobar, double ageHours = 12.0, int seed = 1)
    {
        (double az, double el, double depth) = CtLesions.SitePlacement(site);
        return new IntracranialBleed(BleedKind.Intraparenchymal, side, CtLesions.EquivalentDiameterMm(volumeMl), az, el, CtLesions.IphBloodHu, CtLesions.IphTextureSdHu, seed)
        { DepthMm = depth, AgeHours = ageHours };
    }

    /// <summary>
    /// A cortical contusion of <paramref name="volumeMl"/> mL of blood in all at <paramref name="site"/> on <paramref name="side"/>,
    /// <paramref name="ageHours"/> old: several small haemorrhages (some mixed with brain) in the cortex with oedema around them. List one
    /// per coup and contrecoup site.
    /// </summary>
    public static IntracranialBleed Contusion(BleedSide side, double volumeMl, ParenchymalSite site = ParenchymalSite.InferiorFrontal, double ageHours = 24.0, int seed = 1)
    {
        (double az, double el, double depth) = CtLesions.SitePlacement(site);
        return new IntracranialBleed(BleedKind.Contusion, side, CtLesions.EquivalentDiameterMm(volumeMl), az, el, CtLesions.ContusionBloodHu, CtLesions.ContusionTextureSdHu, seed)
        { DepthMm = Math.Min(depth, CtLesions.ContusionDepthMm), AgeHours = ageHours };
    }
}

/// <summary>
/// Bleeds inside the brain (D197): an intraparenchymal haemorrhage is one lobulated clot (an ellipsoid whose radius carries low-order
/// value noise, <see cref="IphLobulation"/>) sized to its volume; a contusion is a cluster of small clots in the cortex under the table,
/// some mixed with brain. Around each clot the parenchyma darkens (perihaematomal oedema, <see cref="OedemaDropHu"/> over
/// <see cref="OedemaRimMm"/>, both growing with age), and with mass effect the brain is pushed outwards from the clot (<see cref="PushFromParenchymal"/>).
/// Calibrated on CQ500's unanimous intraparenchymal cases (plain 5 mm): clot median 57–67 HU with an interquartile range of 5–8 HU,
/// radial CV 0.10–0.16 and aspect 1.2–1.35 on its largest slice, parenchyma 2–4 HU below the other side 3–12 mm out; 30 mL lobar and
/// 42 mL deep bleeds shift the septum 4–5 mm.
/// </summary>
public static partial class CtLesions
{
    /// <summary>Mean CT number of an acute intraparenchymal clot, HU (CQ500 unanimous IPH medians 57–67).</summary>
    public const double IphBloodHu = 62.0;

    /// <summary>SD of an intraparenchymal clot's texture, HU (its interquartile range is tighter than a subdural's: 5–8 HU at 5 mm).</summary>
    public const double IphTextureSdHu = 2.5;

    /// <summary>Mean CT number of a contusion's haemorrhages, HU (smaller, partly mixed with brain).</summary>
    public const double ContusionBloodHu = 62.0;

    /// <summary>SD of a contusion's texture, HU (salt-and-pepper haemorrhage).</summary>
    public const double ContusionTextureSdHu = 6.0;

    /// <summary>Greatest depth of a contusion's centre below the inner table, mm (contusions are cortical).</summary>
    public const double ContusionDepthMm = 10.0;

    /// <summary>Amplitude of an intraparenchymal clot's lobulation (relative radius noise).</summary>
    public const double IphLobulation = 0.12;

    /// <summary>Amplitude of a contusion clot's lobulation.</summary>
    public const double ContusionLobulation = 0.25;

    /// <summary>
    /// Volume the brain makes room for around a parenchymal bleed, as a multiple of the clot's (the clot plus its swelling oedema):
    /// calibrated so a 30 mL lobar bleed shifts the septum ~4 mm on the real head.
    /// </summary>
    public const double ParenchymalPushGain = 2.5;

    /// <summary>How much more the brain on the clot's head-centre side moves than on its table side (1 + this × cos θ).</summary>
    public const double ParenchymalPushBias = 0.6;

    /// <summary>
    /// Fraction of the clot's own volume that pushes the brain next to it (the rest replaces torn tissue): pushing all of it smeared
    /// the tissue from the clot's centre into a uniform shell round it.
    /// </summary>
    public const double ClotDisplaces = 0.6;

    internal static bool IsUnderTable(BleedKind kind) => kind is BleedKind.AcuteSubdural or BleedKind.Epidural;

    internal static bool IsParenchymal(BleedKind kind) => kind is BleedKind.Intraparenchymal or BleedKind.Contusion;

    /// <summary>The diameter (mm) of a sphere of <paramref name="volumeMl"/> mL.</summary>
    public static double EquivalentDiameterMm(double volumeMl) => Math.Cbrt(6.0 * Math.Max(0, volumeMl) * 1000.0 / Math.PI);

    /// <summary>Azimuth, elevation (degrees, as <see cref="IntracranialBleed"/>) and depth below the table (mm) of a site's centre.</summary>
    internal static (double Az, double El, double Depth) SitePlacement(ParenchymalSite site) => site switch
    {
        ParenchymalSite.Lobar => (40.0, 20.0, 27.0),
        ParenchymalSite.Deep => (80.0, -6.0, 36.0),
        ParenchymalSite.InferiorFrontal => (22.0, -15.0, 8.0),
        ParenchymalSite.AnteriorTemporal => (62.0, -24.0, 8.0),
        _ => throw new ArgumentOutOfRangeException(nameof(site), site, null),
    };

    /// <summary>Fraction (0–1) of the oedema's full width reached by <paramref name="ageHours"/> (time constant 24 h).</summary>
    internal static double OedemaAge(double ageHours) => 1.0 - Math.Exp(-Math.Max(0, ageHours) / 24.0);

    /// <summary>How far below the parenchyma the oedema next to a clot is, HU: 6 at onset to ~12 by day 3.</summary>
    public static double OedemaDropHu(double ageHours) => 6.0 + 6.0 * OedemaAge(ageHours);

    /// <summary>Width of the oedema rim around a clot of radius <paramref name="radiusMm"/>, mm: 3 at onset, growing with age and clot size (~8 mm round a 30 mL clot at 12 h).</summary>
    public static double OedemaRimMm(double radiusMm, double ageHours) => 3.0 + (0.4 * radiusMm + 4.0) * OedemaAge(ageHours);

    /// <summary>One clot: centre (mm), radius, local axes and their stretches, lobulation, greatest blood fraction, noise seed.</summary>
    private sealed record Clot(double Cx, double Cy, double Cz, double R0, double[] E1, double[] E2, double[] E3, double A1, double A2, double A3,
        double Lobe, double MaxFraction, int Seed)
    {
        public double R { get; set; } = R0;
        public double Reach => R * Math.Max(A1, Math.Max(A2, A3)) * (1 + 3 * Lobe);
    }

    /// <summary>Lattice frequency of a clot's lobulation on its unit sphere (a handful of lobes).</summary>
    private const double LobeFrequency = 1.4;

    /// <summary>Scales value noise (SD ~0.6 between lattice points) to SD ~1.</summary>
    private const double NoiseNorm = 1.6;

    /// <summary>A uniform number in [0, 1) from a hash of (seed, a, b): deterministic on every platform.</summary>
    private static double Uniform(int seed, int a, int b)
    {
        uint h = (uint)seed * 0x9E3779B1u ^ (uint)a * 0x85EBCA77u ^ (uint)b * 0xC2B2AE3Du ^ 0x27D4EB2Fu;
        h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
        return h / 4294967296.0;
    }

    /// <summary>The point <paramref name="depthMm"/> below the inner table along <paramref name="dir"/> from the head's centre.</summary>
    private static (double X, double Y, double Z) UnderTable(float[] table, Vec3 centre, Vec3 dir, double depthMm)
    {
        double rIn = TableAt(table, Math.Atan2(dir.X, dir.Y), Math.Asin(Math.Clamp(dir.Z, -1, 1)) * 180.0 / Math.PI);
        if (double.IsNaN(rIn)) rIn = LensTableRadiusMm;
        double d = Math.Max(5.0, rIn - depthMm);
        return (centre.X + d * dir.X, centre.Y + d * dir.Y, centre.Z + d * dir.Z);
    }

    /// <summary>
    /// The clots of a parenchymal bleed, before sizing: one for an intraparenchymal haemorrhage (stretched front to back, as CQ500's
    /// are), several small ones in the cortex around the site for a contusion (placed where the unpainted head is brain).
    /// </summary>
    private static List<Clot> Clots(CtVoxelVolume head, IntracranialBleed bleed, Vec3 centre, float[] table)
    {
        Vec3 dir = Direction(bleed);
        double[] ex = [1, 0, 0], ey = [0, 1, 0], ez = [0, 0, 1];
        var clots = new List<Clot>();
        double radius = bleed.ThicknessMm / 2.0;
        if (bleed.Kind == BleedKind.Intraparenchymal)
        {
            (double x, double y, double z) = UnderTable(table, centre, dir, bleed.DepthMm);
            clots.Add(new Clot(x, y, z, radius, ex, ey, ez, 0.97, 1.08, 0.95, IphLobulation, 1.0, bleed.Seed));
            return clots;
        }
        double ml = bleed.VolumeMl, spread = Math.Clamp(12.0 * Math.Cbrt(ml / 8.0), 8.0, 20.0);
        int n = Math.Clamp((int)Math.Round(3 + ml), 5, 12);
        var weights = new double[n];
        for (int c = 0; c < n; c++) weights[c] = 0.3 + Uniform(bleed.Seed, c, 1);
        double total = weights.Sum();
        for (int c = 0; c < n; c++)
        {
            (double X, double Y, double Z) p = default;
            Vec3 d = dir;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                double phi = 2 * Math.PI * Uniform(bleed.Seed, c, 10 + attempt), rho = spread * Math.Sqrt(Uniform(bleed.Seed, c, 30 + attempt));
                double rIn = TableAt(table, Math.Atan2(dir.X, dir.Y), Math.Asin(Math.Clamp(dir.Z, -1, 1)) * 180.0 / Math.PI);
                if (double.IsNaN(rIn)) rIn = LensTableRadiusMm;
                d = Rotate(dir, rho * Math.Cos(phi) / rIn, rho * Math.Sin(phi) / rIn);
                double depth = 3.0 + (1.4 * bleed.DepthMm - 3.0) * Uniform(bleed.Seed, c, 50 + attempt);
                p = UnderTable(table, centre, d, depth);
                double v = head.Sample(new Vec3(p.X, p.Y, p.Z));
                if (v is >= 15 and <= 60) break; // brain, not CSF or bone
            }
            double ci = Math.Cbrt(3.0 * ml * 1000.0 * weights[c] / total / (4 * Math.PI));
            // local frame: radial, and two tangential axes; a contusion clot is flattened against the cortex
            double[] e1 = [d.X, d.Y, d.Z];
            double[] e2 = Math.Abs(d.Z) > 0.9 ? Normalise(Cross(e1, ex)) : Normalise(Cross(ez, e1));
            double[] e3 = Cross(e1, e2);
            clots.Add(new Clot(p.X, p.Y, p.Z, ci, e1, e2, e3, 0.75, 1.2, 1.1, ContusionLobulation, 0.7 + 0.3 * Uniform(bleed.Seed, c, 70), bleed.Seed * 31 + c));
        }
        return clots;
    }

    private static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];

    private static double[] Normalise(double[] a)
    {
        double n = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
        return [a[0] / n, a[1] / n, a[2] / n];
    }

    /// <summary>Signed distance (mm, radial, negative inside) from (x, y, z) to the lobulated surface of <paramref name="c"/>.</summary>
    private static double ClotDistance(Clot c, double x, double y, double z)
    {
        double vx = x - c.Cx, vy = y - c.Cy, vz = z - c.Cz;
        double u1 = (vx * c.E1[0] + vy * c.E1[1] + vz * c.E1[2]) / c.A1, u2 = (vx * c.E2[0] + vy * c.E2[1] + vz * c.E2[2]) / c.A2,
            u3 = (vx * c.E3[0] + vy * c.E3[1] + vz * c.E3[2]) / c.A3;
        double rho = Math.Sqrt(u1 * u1 + u2 * u2 + u3 * u3);
        if (rho < 1e-6) return -c.R;
        double f = LobeFrequency / rho, noise = ValueNoise(u1 * f + 11.3, u2 * f + 5.7, u3 * f + 3.1, c.Seed) * NoiseNorm;
        double surface = c.R * (1 + c.Lobe * Math.Clamp(noise, -2.5, 2.5));
        return (rho - surface) * Math.Cbrt(c.A1 * c.A2 * c.A3);
    }

    /// <summary>
    /// Rasterises <paramref name="clots"/> over their bounding box: returns the blood volume (mL, partial volume over
    /// <paramref name="edge"/> mm, only inside the inner table and never in bone or air of <paramref name="hu"/>); with
    /// <paramref name="paint"/> it stores each voxel's blood fraction, and with <paramref name="oedemaAgeHours"/> it lowers the parenchyma
    /// (12–60 HU) around the clots in <paramref name="hu"/> by the oedema (the deepest clot's, mottled).
    /// </summary>
    private static double Rasterise(CtVoxelVolume head, short[] hu, List<Clot> clots, Vec3 centre, float[] table, double edge,
        float[]? paint, double? oedemaAgeHours, int seed, BleedSide side, float[]? oedemaWeight = null)
    {
        double falx = side == BleedSide.Left ? 1.0 : -1.0;
        double rim = oedemaAgeHours is { } age ? clots.Max(c => OedemaRimMm(c.R, age)) : 0.0, drop = oedemaAgeHours is { } a2 ? OedemaDropHu(a2) : 0.0;
        double pad = rim + 2 * edge;
        int I(double x) => (int)Math.Floor((x - head.OriginMm.X) / head.DxMm);
        int J(double y) => (int)Math.Floor((y - head.OriginMm.Y) / head.DyMm);
        int K(double z) => (int)Math.Floor((z - head.OriginMm.Z) / head.DzMm);
        int i0 = Math.Max(0, I(clots.Min(c => c.Cx - c.Reach) - pad)), i1 = Math.Min(head.Nx - 1, I(clots.Max(c => c.Cx + c.Reach) + pad) + 1);
        int j0 = Math.Max(0, J(clots.Min(c => c.Cy - c.Reach) - pad)), j1 = Math.Min(head.Ny - 1, J(clots.Max(c => c.Cy + c.Reach) + pad) + 1);
        int k0 = Math.Max(0, K(clots.Min(c => c.Cz - c.Reach) - pad)), k1 = Math.Min(head.Nz - 1, K(clots.Max(c => c.Cz + c.Reach) + pad) + 1);
        double voxelMl = head.DxMm * head.DyMm * head.DzMm / 1000.0, total = 0;
        object gate = new();
        System.Threading.Tasks.Parallel.For(k0, k1 + 1, () => 0.0, (k, _, acc) =>
        {
            double z = head.OriginMm.Z + k * head.DzMm;
            for (int j = j0; j <= j1; j++)
            {
                double y = head.OriginMm.Y + j * head.DyMm;
                for (int i = i0; i <= i1; i++)
                {
                    long idx = ((long)k * head.Ny + j) * head.Nx + i;
                    short v = hu[idx];
                    if (v >= BoneHu || v < -200) continue;
                    double x = head.OriginMm.X + i * head.DxMm;
                    double dist = double.MaxValue, blood = 0;
                    foreach (Clot c in clots)
                    {
                        double d = ClotDistance(c, x, y, z);
                        dist = Math.Min(dist, d);
                        blood = Math.Max(blood, c.MaxFraction * Math.Clamp(-d / edge + 0.5, 0, 1));
                    }
                    if (dist > pad) continue;
                    double rx = x - centre.X, ry = y - centre.Y, rz = z - centre.Z, rr = Math.Sqrt(rx * rx + ry * ry + rz * rz);
                    double rIn = rr < 1 ? double.MaxValue : TableAt(table, Math.Atan2(rx, ry), Math.Asin(Math.Clamp(rz / rr, -1, 1)) * 180.0 / Math.PI);
                    if (double.IsNaN(rIn) || rr > rIn - 0.5) continue; // inside the brain only
                    if (falx * rx < 1.0) continue; // the falx: a bleed and its oedema stay on their side of the midline
                    if (blood > 0)
                    {
                        acc += blood * voxelMl;
                        if (paint is not null) paint[idx] = (float)blood;
                    }
                    if (oedemaAgeHours is not null && v is >= 12 and <= 60 && dist > -edge)
                    {
                        double mottle = Math.Clamp(1 + 0.3 * NoiseNorm * ValueNoise(x / 6.0, y / 6.0, z / 6.0, seed + 17), 0.4, 1.6);
                        hu[idx] = (short)Math.Round(v - drop * mottle * (1 - SmoothStep(0, rim, dist)));
                        if (oedemaWeight is not null) oedemaWeight[idx] = (float)(mottle * (1 - SmoothStep(0, rim, dist)));
                    }
                }
            }
            return acc;
        }, acc => { lock (gate) total += acc; });
        return total;
    }

    /// <summary>
    /// Paints a parenchymal bleed's oedema into <paramref name="hu"/> and returns its blood fraction per voxel, the clots sized (three
    /// passes) so the painted blood is the asked volume.
    /// </summary>
    /// <remarks>
    /// With <paramref name="oedema"/> it also stores each voxel's oedema weight (mottle × fade, the share of <see cref="OedemaDropHu"/>
    /// taken off its CT number): the MR head paints CT's contusions from here (D210).
    /// </remarks>
    internal static float[] PaintParenchymal(CtVoxelVolume head, short[] hu, IntracranialBleed bleed, Vec3 centre, float[] table, double edge, float[]? oedema = null)
    {
        List<Clot> clots = Clots(head, bleed, centre, table);
        double target = bleed.VolumeMl;
        for (int pass = 0; pass < 3; pass++)
        {
            double ml = Rasterise(head, hu, clots, centre, table, edge, null, null, bleed.Seed, bleed.Side);
            if (ml <= 0) break;
            double scale = Math.Clamp(Math.Cbrt(target / ml), 0.7, 1.5);
            if (Math.Abs(scale - 1) < 0.005) break;
            foreach (Clot c in clots) c.R *= scale;
        }
        var paint = new float[hu.Length];
        Rasterise(head, hu, clots, centre, table, edge, paint, bleed.AgeHours, bleed.Seed, bleed.Side, oedema);
        return paint;
    }

    /// <summary>
    /// Mass effect of a parenchymal bleed (D197): the brain in <paramref name="hu"/> is pushed radially out from the bleed's centre (the
    /// volume-weighted centre of its clots) to make room for its volume V. A voxel at distance r takes its content from radius
    /// ∛(r³ − Q), where Q rises from the clot's R³ at its surface to <see cref="ParenchymalPushGain"/> × R³ × (1 + <see cref="ParenchymalPushBias"/>
    /// cos θ) beyond 2R (the swelling oedema; θ from the direction to the head's centre, so the deep brain and the midline move more than the
    /// cortex against the table), fading to nothing within 12 mm of the inner table (the skull holds it) and 60–100 mm out. Smooth in 3-D,
    /// monotone along every ray; sampled trilinearly; bone and air never move, and CSF in the compressed brain next to the clot is pulled
    /// towards <see cref="ParenchymaHu"/> (effaced sulci, squeezed ventricle).
    /// </summary>
    private static void PushFromParenchymal(CtVoxelVolume head, short[] hu, IntracranialBleed bleed, Vec3 centre, float[] table)
    {
        var src = (short[])hu.Clone();
        int nx = head.Nx, ny = head.Ny;
        ParenchymalPush(head, src, bleed, centre, table, (idx, sx, sy, sz, efface) =>
        {
            int i0 = (int)Math.Floor(sx), j0 = (int)Math.Floor(sy), k0 = (int)Math.Floor(sz);
            double fx = sx - i0, fy = sy - j0, fz = sz - k0, v = 0;
            for (int c = 0; c < 8; c++)
            {
                int di = c & 1, dj = (c >> 1) & 1, dk = c >> 2;
                short s = src[((long)(k0 + dk) * ny + j0 + dj) * nx + i0 + di];
                if (s >= BoneHu || s < -200) return;
                v += (di == 0 ? 1 - fx : fx) * (dj == 0 ? 1 - fy : fy) * (dk == 0 ? 1 - fz : fz) * s;
            }
            if (v > -50 && v < 20) v += efface * (ParenchymaHu - v);
            hu[idx] = (short)Math.Round(v);
        });
    }

    /// <summary>One voxel the parenchymal push moves: its index, its source (fractional voxel indices, all eight neighbours inside the grid) and its sulcal-effacement weight (0–1).</summary>
    internal delegate void ParenchymalSource(long idx, double sx, double sy, double sz, double efface);

    /// <summary>
    /// The push of <see cref="PushFromParenchymal"/> as a field: for every voxel of <paramref name="src"/> it moves (not bone or air),
    /// where its content comes from and how strongly CSF there is effaced, handed to <paramref name="take"/> (from several threads, one
    /// voxel each). The MR head is pushed through the same field (D204).
    /// </summary>
    internal static void ParenchymalPush(CtVoxelVolume head, short[] src, IntracranialBleed bleed, Vec3 centre, float[] table, ParenchymalSource take)
    {
        List<Clot> clots = Clots(head, bleed, centre, table);
        double w = clots.Sum(c => c.R0 * c.R0 * c.R0);
        double cx = clots.Sum(c => c.Cx * c.R0 * c.R0 * c.R0) / w, cy = clots.Sum(c => c.Cy * c.R0 * c.R0 * c.R0) / w, cz = clots.Sum(c => c.Cz * c.R0 * c.R0 * c.R0) / w;
        double ml = bleed.VolumeMl, r0 = Math.Cbrt(3.0 * ml * 1000.0 / (4 * Math.PI)), r03 = r0 * r0 * r0;
        double mx = centre.X - cx, my = centre.Y - cy, mz = centre.Z - cz, mn = Math.Sqrt(mx * mx + my * my + mz * mz);
        if (mn < 5) { mx = bleed.Side == BleedSide.Left ? -1 : 1; my = 0; mz = 0; mn = 1; }
        mx /= mn; my /= mn; mz /= mn;
        double outer0 = r0 + 60.0, outer1 = r0 + 100.0, effaceMm = 8.0 + 12.0 * Math.Cbrt(ml / 30.0);
        int nx = head.Nx, ny = head.Ny, nz = head.Nz;
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            double z = head.OriginMm.Z + k * head.DzMm, vz = z - cz;
            if (Math.Abs(vz) > outer1) return;
            for (int j = 0; j < ny; j++)
            {
                double y = head.OriginMm.Y + j * head.DyMm, vy = y - cy;
                if (vy * vy + vz * vz > outer1 * outer1) continue;
                for (int i = 0; i < nx; i++)
                {
                    long idx = ((long)k * ny + j) * nx + i;
                    short own = src[idx];
                    if (own >= BoneHu || own < -200) continue;
                    double x = head.OriginMm.X + i * head.DxMm, vx = x - cx, r = Math.Sqrt(vx * vx + vy * vy + vz * vz);
                    if (r >= outer1 || r < 1e-6) continue;
                    double rx = x - centre.X, ry = y - centre.Y, rz = z - centre.Z, rr = Math.Sqrt(rx * rx + ry * ry + rz * rz);
                    double rIn = rr < 1 ? double.NaN : TableAt(table, Math.Atan2(rx, ry), Math.Asin(Math.Clamp(rz / rr, -1, 1)) * 180.0 / Math.PI);
                    if (double.IsNaN(rIn)) continue;
                    double hold = SmoothStep(0.0, 12.0, rIn - rr) * (1 - SmoothStep(outer0, outer1, r));
                    if (hold <= 0) continue;
                    double cos = (vx * mx + vy * my + vz * mz) / r, q = ParenchymalPushGain * (1 + ParenchymalPushBias * cos);
                    double qr = r03 * (ClotDisplaces + (q - ClotDisplaces) * SmoothStep(r0, 4 * r0, r)) * hold;
                    double rs = Math.Cbrt(Math.Max(0, r * r * r - qr)), f = rs / r;
                    double sx = (cx + vx * f - head.OriginMm.X) / head.DxMm, sy = (cy + vy * f - head.OriginMm.Y) / head.DyMm, sz = (cz + vz * f - head.OriginMm.Z) / head.DzMm;
                    int i0 = (int)Math.Floor(sx), j0 = (int)Math.Floor(sy), k0 = (int)Math.Floor(sz);
                    if (i0 < 0 || j0 < 0 || k0 < 0 || i0 + 1 >= nx || j0 + 1 >= ny || k0 + 1 >= nz) continue;
                    take(idx, sx, sy, sz, (1 - SmoothStep(r0 + 0.4 * effaceMm, r0 + effaceMm, r)) * hold);
                }
            }
        });
    }
}
