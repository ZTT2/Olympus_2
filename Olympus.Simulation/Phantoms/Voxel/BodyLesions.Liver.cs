using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

public static partial class BodyLesions
{
    /// <summary>
    /// How far below the liver's median CT number a laceration's contents read, HU: RATIC portal-venous lacerations read 56–75 HU in
    /// livers of 96–103 HU (cleft blood and devascularised parenchyma; thin clefts lose some to partial volume).
    /// </summary>
    public const double LacerationDropHu = 38.0;

    /// <summary>Lowest CT number of a laceration's contents, HU (a fatty liver's clefts still hold blood and bile, not water).</summary>
    public const double LacerationFloorHu = 15.0;

    /// <summary>CT number of clotted haematoma (subcapsular, intraparenchymal), HU: RATIC perisplenic clot reads 54, CQ500 acute clot 57–73.</summary>
    public const double HaematomaHu = 55.0;

    /// <summary>A haematoma reads at least this far below the enhanced liver, HU (it does not enhance; on a fatty liver it would otherwise vanish).</summary>
    public const double HaematomaBelowLiverHu = 18.0;

    /// <summary>CT number of active extravasation (a contrast blush pooling in the haematoma), HU: portal-venous blushes are 150–300.</summary>
    public const double ActiveBleedingHu = 220.0;

    /// <summary>
    /// How much wider (radius) than the blush extravasated contrast has pooled into the surrounding blood by the delayed phase (D219; an
    /// assumption: active extravasation grows between phases, Hamilton et al., RadioGraphics 2008;28:1603).
    /// </summary>
    public const double BlushPoolGrowth = 1.6;

    /// <summary>
    /// The shapes of one AAST grade: subcapsular haematoma (share of the surface, greatest thickness mm), the deepest laceration below the
    /// capsule (mm), half its length along the capsule (mm), half its width at the capsule (mm), the number of clefts from the capsule, an
    /// intraparenchymal haematoma's diameter (mm, 0 none), the share of the right lobe disrupted, active bleeding, and a juxtahepatic venous
    /// injury (a cleft to the retrohepatic IVC with haematoma round it).
    /// </summary>
    internal sealed record GradePlan(double SubcapsularCover, double SubcapsularMm, double DepthMm, double HalfLengthMm, double HalfWidthMm,
        int Clefts, double HaematomaDiameterMm, double DisruptedFraction, bool ActiveBleeding, bool Juxtahepatic);

    /// <summary>AAST 2018 liver grade <paramref name="grade"/> as shapes (I &lt;10 % / &lt;1 cm; II 10–50 % / 1–3 cm, &lt;10 cm long; III &gt;50 % / &gt;3 cm; IV 25–75 % of the lobe + active bleeding; V &gt;75 % + juxtahepatic venous injury).</summary>
    internal static GradePlan PlanFor(int grade) => grade switch
    {
        1 => new GradePlan(0.06, 5, 7, 12, 1.5, 1, 0, 0, false, false),
        2 => new GradePlan(0.25, 9, 20, 26, 2.5, 1, 30, 0, false, false),
        3 => new GradePlan(0.55, 11, 45, 40, 3.5, 2, 50, 0, false, false),
        4 => new GradePlan(0.30, 11, 70, 45, 4.0, 5, 70, 0.45, true, false),
        _ => new GradePlan(0.30, 11, 90, 55, 4.5, 8, 80, 0.85, true, true),
    };

    /// <summary>
    /// One laceration cleft: a thin sheet from capsule point <see cref="P0"/> inwards along <see cref="D"/> for <see cref="L"/> mm, spread
    /// <see cref="HalfH"/> mm either side along <see cref="E"/> (towards the head: it reads as a line on axial slices), <see cref="HalfW"/> mm
    /// half-wide at the capsule and tapering to the tip; <see cref="N"/> its normal.
    /// </summary>
    private readonly record struct Sheet(Vec3 P0, Vec3 D, Vec3 E, Vec3 N, double L, double HalfH, double HalfW, int Seed, bool Top)
    {
        public Vec3 Mid => P0 + D * (L / 2);
        public double Reach => L / 2 + HalfH * 1.3 + 8;
    }

    /// <summary>The cleft's fraction at <paramref name="q"/>: inside its tapering, wandering sheet, edges blended over <paramref name="edge"/> mm.</summary>
    private static double SheetFraction(in Sheet s, Vec3 q, double edge)
    {
        Vec3 r = q - s.P0;
        double t = r.Dot(s.D);
        if (t < -edge || t > s.L + edge) return 0;
        double u = Clamp01(t / s.L), v = r.Dot(s.E);
        double halfH = s.HalfH * Math.Sqrt(Math.Max(0, 1 - u * u * u));
        if (Math.Abs(v) > halfH * 1.3 + edge) return 0;
        double nz = CtLesions.ValueNoise(t / 9.0, v / 9.0, 0.5, s.Seed) / NoiseSd;
        halfH *= 1 + 0.12 * nz;
        double w = r.Dot(s.N) - 2.5 * CtLesions.ValueNoise(t / 14.0, v / 14.0, 3.5, s.Seed + 7) / NoiseSd; // the cleft wanders
        double hw = s.HalfW * Math.Pow(1 - u, 0.7) * (1 + 0.25 * nz) + 0.35;
        return Clamp01((hw - Math.Abs(w)) / edge + 0.5) * Clamp01((halfH - Math.Abs(v)) / edge + 0.5) * Clamp01((s.L - t) / edge + 0.5);
    }

    /// <summary>
    /// Paints a liver injury of <paramref name="lac"/>'s grade into the right lobe (the side of Cantlie's plane, gallbladder to IVC, away
    /// from the patient's left): clefts from the posterolateral capsule towards the hilum (the portal vein: the vascular planes), branching
    /// from grade II; a subcapsular lens of clotted blood over the anterolateral convexity; an intraparenchymal haematoma; from grade IV a
    /// disrupted zone (mottled hypodense parenchyma with clot, the share of the lobe the grade asks) with a contrast blush; grade V's main
    /// cleft runs to the retrohepatic IVC, haematoma round it. Contents: clefts <see cref="LacerationDropHu"/> below the liver's median,
    /// haematoma <see cref="HaematomaHu"/> (at least <see cref="HaematomaBelowLiverHu"/> below the liver), blush
    /// <see cref="ActiveBleedingHu"/>. <paramref name="origin"/> is the main cleft's capsule point (the source of free blood).
    /// </summary>
    private static BodyInjuryMeasure PaintLiver(BodyContext ctx, LiverLaceration lac, out Vec3 origin)
    {
        origin = new Vec3(ctx.Body.Nx * ctx.Body.DxMm / 2, ctx.Body.Ny * ctx.Body.DyMm / 2, ctx.Body.Nz * ctx.Body.DzMm / 2);
        if (ctx.Liver is not { } liver) return new BodyInjuryMeasure(0);
        GradePlan plan = PlanFor(lac.Grade);
        int seed = lac.Seed;
        double edge = ctx.Edge;
        double Signed(Vec3 p) => ctx.Sample(liver.Signed, liver.Box, p);
        double Outer(Vec3 p) => ctx.Sample(liver.Outer, liver.Box, p);
        double liverHu = LiverMedianHu(ctx, liver);
        double lacHu = Math.Max(LacerationFloorHu, liverHu - LacerationDropHu), haemHu = Math.Min(HaematomaHu, liverHu - HaematomaBelowLiverHu);

        var (gb, lobeNormal, ivc, ivcRadius) = CantliePlane(ctx, liver);
        bool InRight(Vec3 p) => (p - gb).Dot(lobeNormal) > 0;
        Vec3 right = Centroid(ctx, liver, InRight);
        Vec3 hilum = PortalHilum(ctx, liver) ?? Centroid(ctx, liver, _ => true);

        // the clefts: from the posterolateral capsule towards the hilum
        double theta0 = (-25 + 30 * (Uniform(seed, 1, 0) - 0.5)) * Math.PI / 180;
        var sheets = new List<Sheet>();
        double spread = plan.Clefts > 1 ? Math.Min(150.0, 35.0 * (plan.Clefts - 1)) * Math.PI / 180 : 0;
        for (int n = 0; n < plan.Clefts; n++)
        {
            double th = theta0 + (plan.Clefts > 1 ? spread * ((double)n / (plan.Clefts - 1) - 0.5) : 0) + 0.15 * (Uniform(seed, 2, n) - 0.5);
            double ph = (n == 0 ? 0.0 : 0.6) * (Uniform(seed, 3, n) - 0.5);
            var dir = new Vec3(-Math.Cos(th) * Math.Cos(ph), Math.Sin(th) * Math.Cos(ph), Math.Sin(ph));
            if (Surface(Outer, right, dir) is not { } p0) continue;
            bool juxta = n == 0 && plan.Juxtahepatic && ivc is not null;
            Vec3 target = juxta ? ivc!.Value : hilum;
            Vec3 d = Rotate(target - p0, 0.35 * (Uniform(seed, 4, n) - 0.5)).Normalized();
            double depth = n == 0 ? plan.DepthMm : plan.DepthMm * (0.55 + 0.35 * Uniform(seed, 5, n));
            double l = juxta ? Math.Max(10, (ivc!.Value - p0).Length - ivcRadius) : LengthForDepth(Outer, p0, d, depth);
            Vec3 e = VerticalIn(d);
            double halfH = plan.HalfLengthMm * (0.85 + 0.3 * Uniform(seed, 6, n)) * (n == 0 ? 1.0 : 0.8);
            var top = new Sheet(p0, d, e, d.Cross(e).Normalized(), l, halfH, plan.HalfWidthMm, seed * 31 + n, true);
            sheets.Add(top);
            if (lac.Grade < 2) continue;
            int branches = lac.Grade == 2 ? 1 : 2;
            for (int b = 0; b < branches; b++)
            {
                double u = 0.3 + 0.35 * Uniform(seed, 7, n * 4 + b), angle = (b % 2 == 0 ? 1 : -1) * (25 + 20 * Uniform(seed, 8, n * 4 + b)) * Math.PI / 180;
                Vec3 db = (d * Math.Cos(angle) + e.Cross(d) * Math.Sin(angle)).Normalized();
                sheets.Add(new Sheet(p0 + d * (u * l), db, e, db.Cross(e).Normalized(), (l - u * l) * (0.55 + 0.25 * Uniform(seed, 9, n * 4 + b)),
                    halfH * Math.Sqrt(Math.Max(0, 1 - u * u * u)) * 0.7, plan.HalfWidthMm * Math.Pow(1 - u, 0.7), seed * 31 + 100 + n * 4 + b, false));
            }
        }
        if (sheets.Count == 0) return new BodyInjuryMeasure(0);
        Sheet main = sheets[0];
        origin = main.P0;

        // subcapsular lens over the anterolateral convexity, sized to cover the grade's share of the surface
        double ths = theta0 + 35 * Math.PI / 180, phs = (15 + 20 * (Uniform(seed, 10, 0) - 0.5)) * Math.PI / 180;
        Vec3? lensCentre = Surface(Outer, right, new Vec3(-Math.Cos(ths) * Math.Cos(phs), Math.Sin(ths) * Math.Cos(phs), Math.Sin(phs)));
        double lensRadius = 0, lensT = plan.SubcapsularMm;
        List<Vec3> surface = SurfaceVoxels(ctx, liver);
        if (lensCentre is { } lc) lensRadius = RadiusForCover(surface, lc, plan.SubcapsularCover, lensT);

        // intraparenchymal haematoma: a lobulated clot deep along the main cleft
        var lobes = new List<(Vec3 C, double Ra, double Rb, double Rc)>();
        if (plan.HaematomaDiameterMm > 0)
        {
            double r = plan.HaematomaDiameterMm / 2;
            Vec3 c0 = AlongToDepth(Outer, main.P0, main.D, 0.8 * r + 5, main.L * 1.5);
            for (int l = 0; l < 3; l++)
            {
                var off = new Vec3(Uniform(seed, 11, l) - 0.5, Uniform(seed, 12, l) - 0.5, Uniform(seed, 13, l) - 0.5) * (0.7 * r);
                double s = l == 0 ? 1.0 : 0.6 + 0.25 * Uniform(seed, 14, l);
                lobes.Add((c0 + (l == 0 ? Vec3.Zero : off), r * s, 0.85 * r * s, 0.7 * r * s));
            }
        }

        // disrupted zone: the lateral share of the right lobe the grade asks
        Vec3 uDis = new Vec3(-Math.Cos(theta0), Math.Sin(theta0), 0).Normalized();
        double zoneThreshold = double.PositiveInfinity;
        if (plan.DisruptedFraction > 0)
        {
            var proj = new List<double>();
            ForLiverVoxels(ctx, liver, p => { if (InRight(p)) proj.Add((p - right).Dot(uDis)); });
            proj.Sort();
            if (proj.Count > 0) zoneThreshold = proj[(int)Math.Clamp((1 - plan.DisruptedFraction) * proj.Count, 0, proj.Count - 1)];
        }

        // active bleeding: a few irregular contrast pools deep in the main cleft
        var blush = new List<(Vec3 C, double R)>();
        if (lac.ActiveBleeding ?? plan.ActiveBleeding)
        {
            Vec3 cb = main.P0 + main.D * (0.6 * main.L);
            for (int l = 0; l < 3; l++)
                blush.Add((cb + new Vec3(Uniform(seed, 15, l) - 0.5, Uniform(seed, 16, l) - 0.5, Uniform(seed, 17, l) - 0.5) * 10.0, 4.5 + 3.5 * Uniform(seed, 18, l)));
        }
        bool retro = plan.Juxtahepatic && ivc is not null;
        Vec3 ivcAxis = ivc ?? Vec3.Zero;

        var (i0, i1, j0, j1, k0, k1) = ctx.BodyRange(liver.Box);
        CtVoxelVolume body = ctx.Body;
        short[] hu = ctx.Hu;
        double voxelMl = ctx.VoxelMl;
        object gate = new();
        var blushVoxels = new System.Collections.Concurrent.ConcurrentQueue<BlushVoxel>();
        double volume = 0, maxDepth = 0, blushMl = 0, zoneSum = 0, lobeSum = 0;
        Parallel.For(k0, k1 + 1, () => new double[5], (k, _, acc) =>
        {
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    Vec3 p = ctx.BodyPos(i, j, k);
                    double s = Signed(p);
                    bool nearIvc = retro && Math.Abs(p.Z - ivcAxis.Z) < 45;
                    if (s > 2 * edge && !nearIvc) continue;
                    double depth = -Outer(p), fl = Clamp01(-s / edge + 0.5), fL = 0, fH = 0, fB = 0, fP = 0;
                    if (fl > 0)
                    {
                        foreach (Sheet sh in sheets)
                            if ((p - sh.Mid).Length < sh.Reach) fL = Math.Max(fL, SheetFraction(sh, p, edge));
                        if (lensRadius > 0)
                        {
                            double r = (p - lensCentre!.Value).Length;
                            if (r < lensRadius)
                            {
                                double t = lensT * Math.Sqrt(1 - r * r / (lensRadius * lensRadius)) * (1 + 0.1 * Noise(p, 12, seed + 19));
                                fH = Math.Max(fH, Clamp01((t - depth) / edge + 0.5));
                            }
                        }
                        foreach (var (c, ra, rb, rc) in lobes)
                        {
                            Vec3 q = p - c;
                            double a = q.Dot(main.D) / ra, b = q.Dot(main.E) / rb, cc = q.Dot(main.N) / rc;
                            double g = Math.Sqrt(a * a + b * b + cc * cc);
                            if (g > 1.4) continue;
                            g *= 1 + 0.08 * Noise(p, 8, seed + 20);
                            fH = Math.Max(fH, Clamp01((1 - g) * rc / edge + 0.5));
                        }
                        if (plan.DisruptedFraction > 0)
                        {
                            double rl = Clamp01((p - gb).Dot(lobeNormal) / edge + 0.5);
                            double fz = rl * Clamp01(((p - right).Dot(uDis) - zoneThreshold + 16 * Noise(p, 18, seed + 21) + 6 * Noise(p, 6, seed + 22)) / 4 + 0.5);
                            acc[3] += fz * fl;
                            acc[4] += rl * fl;
                            if (fz > 0)
                            {
                                double m = Noise(p, 7, seed + 23);
                                fL = Math.Max(fL, fz * SmoothStep(-0.8, -0.2, m));
                                fH = Math.Max(fH, fz * SmoothStep(0.8, 1.4, m));
                            }
                        }
                        foreach (var (c, r) in blush)
                        {
                            double dist = (p - c).Length;
                            if (dist > r * BlushPoolGrowth * 1.5 + edge) continue;
                            double wobble = 1 + 0.2 * Noise(p, 3, seed + 24);
                            // where extravasated contrast has pooled by the delayed phase (D219): the same pool, grown
                            fP = Math.Max(fP, Clamp01((r * BlushPoolGrowth * wobble - dist) / edge + 0.5));
                            if (dist > r * 1.5 + edge) continue;
                            fB = Math.Max(fB, Clamp01((r * wobble - dist) / edge + 0.5));
                        }
                        fL *= fl; fH *= fl; fB *= fl; fP *= fl;
                    }
                    if (nearIvc && fl < 1)
                    {
                        // retrohepatic haematoma round the injured IVC (outside the liver, in unlabelled tissue only)
                        double dx = p.X - ivcAxis.X, dy = p.Y - ivcAxis.Y, rr = Math.Sqrt(dx * dx + dy * dy);
                        double ring = Clamp01((ivcRadius + 12 - rr) / edge + 0.5) * Clamp01((rr - ivcRadius - 1) / edge + 0.5) * Clamp01((40 - Math.Abs(p.Z - ivcAxis.Z)) / 6);
                        if (ring > 0 && ctx.LabelAt(i, j, k) == 0) fH = Math.Max(fH, ring * (1 - fl));
                    }
                    if (fL <= 0 && fH <= 0 && fB <= 0) continue;
                    long idx = ((long)k * body.Ny + j) * body.Nx + i;
                    double v = hu[idx];
                    if (v >= 300) continue;
                    if (fL > 0) v = (1 - fL) * v + fL * (lacHu + 6 * Noise(p, 4, seed + 11));
                    if (fH > 0) v = (1 - fH) * v + fH * (haemHu + 4 * Noise(p, 4, seed + 13));
                    double under = v, blushHu = ActiveBleedingHu;
                    if (fB > 0)
                    {
                        blushHu = ActiveBleedingHu + 25 * Noise(p, 3, seed + 17);
                        v = (1 - fB) * v + fB * blushHu;
                    }
                    hu[idx] = (short)Math.Round(v);
                    ctx.MarkBlood(idx, 1 - (1 - fL) * (1 - fH) * (1 - fB)); // D264
                    // the pool reaches only what is painted blood here (clefts and clot), never untouched liver
                    double pooled = Math.Max(fB, fP * (1 - (1 - fL) * (1 - fH)));
                    if (pooled > 0)
                        blushVoxels.Enqueue(new BlushVoxel(idx, (float)fB, (float)pooled, (short)Math.Round(under),
                            (short)Math.Clamp(Math.Round(blushHu), short.MinValue, short.MaxValue), hu[idx]));
                    acc[0] += Math.Max(fL, Math.Max(fH, fB)) * voxelMl;
                    if (fL >= 0.5) acc[1] = Math.Max(acc[1], depth);
                    acc[2] += fB * voxelMl;
                }
            return acc;
        }, acc =>
        {
            lock (gate) { volume += acc[0]; maxDepth = Math.Max(maxDepth, acc[1]); blushMl += acc[2]; zoneSum += acc[3]; lobeSum += acc[4]; }
        });
        ctx.Blush.AddRange(blushVoxels.OrderBy(b => b.Index));
        double cover = lensRadius > 0 ? Cover(surface, lensCentre!.Value, lensRadius, lensT) : 0;
        double length = sheets.Where(s => s.Top).Max(s => 2 * s.HalfH);
        return new BodyInjuryMeasure(volume, maxDepth, length, 100 * cover, lobeSum > 0 ? 100 * zoneSum / lobeSum : 0, blushMl, SiteMm: origin);
    }

    /// <summary>The median CT number of the liver's body voxels at least 3 mm inside its surface.</summary>
    private static double LiverMedianHu(BodyContext ctx, LiverField liver)
    {
        var hist = new long[4096];
        long n = 0;
        LabelBox box = liver.Box;
        for (int c = box.C0; c < box.C0 + box.Nc; c++)
            for (int b = box.B0; b < box.B0 + box.Nb; b++)
                for (int a = box.A0; a < box.A0 + box.Na; a++)
                {
                    long m = box.Index(a, b, c);
                    if (liver.Mask[m] == 0 || liver.Signed[m] > -3) continue;
                    Vec3 p = ctx.LabelPos(a, b, c);
                    int v = ctx.Body.At((int)Math.Round(p.X / ctx.Body.DxMm), (int)Math.Round(p.Y / ctx.Body.DyMm), (int)Math.Round(p.Z / ctx.Body.DzMm));
                    hist[Math.Clamp(v + 1024, 0, 4095)]++;
                    n++;
                }
        if (n == 0) return 60;
        long half = n / 2, sum = 0;
        for (int h = 0; h < hist.Length; h++) { sum += hist[h]; if (sum > half) return h - 1024; }
        return 60;
    }

    /// <summary>Calls <paramref name="visit"/> with the centre of every liver label voxel.</summary>
    private static void ForLiverVoxels(BodyContext ctx, LiverField liver, Action<Vec3> visit)
    {
        LabelBox box = liver.Box;
        for (int c = box.C0; c < box.C0 + box.Nc; c++)
            for (int b = box.B0; b < box.B0 + box.Nb; b++)
                for (int a = box.A0; a < box.A0 + box.Na; a++)
                    if (liver.Mask[box.Index(a, b, c)] != 0) visit(ctx.LabelPos(a, b, c));
    }

    private static Vec3 Centroid(BodyContext ctx, LiverField liver, Func<Vec3, bool> where)
    {
        double x = 0, y = 0, z = 0;
        long n = 0;
        ForLiverVoxels(ctx, liver, p => { if (where(p)) { x += p.X; y += p.Y; z += p.Z; n++; } });
        if (n == 0) ForLiverVoxels(ctx, liver, p => { x += p.X; y += p.Y; z += p.Z; n++; });
        return n == 0 ? Vec3.Zero : new Vec3(x / n, y / n, z / n);
    }

    /// <summary>The centroid of the labelled class <paramref name="name"/> within <paramref name="range"/> mm of the liver (inside its box), or null.</summary>
    private static Vec3? ClassNearLiver(BodyContext ctx, LiverField liver, string name, double range, Func<Vec3, bool>? where = null)
    {
        int id = ctx.Labels.IdOf(name);
        if (id < 0) return null;
        LabelBox box = liver.Box;
        double x = 0, y = 0, z = 0;
        long n = 0;
        for (int c = box.C0; c < box.C0 + box.Nc; c++)
            for (int b = box.B0; b < box.B0 + box.Nb; b++)
                for (int a = box.A0; a < box.A0 + box.Na; a++)
                {
                    if (ctx.Labels.At(a, b, c) != id || liver.Signed[box.Index(a, b, c)] > range) continue;
                    Vec3 p = ctx.LabelPos(a, b, c);
                    if (where is not null && !where(p)) continue;
                    x += p.X; y += p.Y; z += p.Z; n++;
                }
        return n == 0 ? null : new Vec3(x / n, y / n, z / n);
    }

    /// <summary>The hilum: the centroid of the portal vein within 5 mm of the liver, or null.</summary>
    private static Vec3? PortalHilum(BodyContext ctx, LiverField liver) => ClassNearLiver(ctx, liver, "portal_vein_and_splenic_vein", 5);

    /// <summary>
    /// Cantlie's plane between the lobes: vertical, through the gallbladder's centroid and the retrohepatic IVC's (the liver's centroid
    /// stands in for a missing one); its normal points to the patient's right (−x). Also the IVC's centroid level with the liver's middle
    /// third and its radius (mm), for grade V.
    /// </summary>
    private static (Vec3 Point, Vec3 Normal, Vec3? Ivc, double IvcRadius) CantliePlane(BodyContext ctx, LiverField liver)
    {
        Vec3 centre = Centroid(ctx, liver, _ => true);
        double zLo = double.MaxValue, zHi = double.MinValue;
        ForLiverVoxels(ctx, liver, p => { zLo = Math.Min(zLo, p.Z); zHi = Math.Max(zHi, p.Z); });
        double third = (zHi - zLo) / 3;
        Vec3? ivc = ClassNearLiver(ctx, liver, "inferior_vena_cava", 12, p => p.Z > zLo + third && p.Z < zHi - third / 2);
        Vec3 gb = ClassNearLiver(ctx, liver, "gallbladder", 12) ?? centre + new Vec3(0, 25, 0);
        Vec3 v = ivc ?? centre;
        var h = new Vec3(v.X - gb.X, v.Y - gb.Y, 0);
        Vec3 normal = h.Length < 5 ? new Vec3(-1, 0, 0) : new Vec3(h.Y, -h.X, 0).Normalized();
        if (normal.X > 0) normal = -normal;
        double radius = 10;
        if (ivc is { } iv)
        {
            int id = ctx.Labels.IdOf("inferior_vena_cava"), c = (int)Math.Round(iv.Z / ctx.Labels.DzMm), count = 0;
            for (int b = 0; b < ctx.Labels.Ny; b++)
                for (int a = 0; a < ctx.Labels.Nx; a++)
                    if (ctx.Labels.At(a, b, c) == id && Math.Abs(a * ctx.Labels.DxMm - iv.X) < 30 && Math.Abs(b * ctx.Labels.DyMm - iv.Y) < 30) count++;
            if (count > 0) radius = Math.Sqrt(count * ctx.Labels.DxMm * ctx.Labels.DyMm / Math.PI);
        }
        return (gb, normal, ivc, radius);
    }

    /// <summary>The point where a ray from <paramref name="from"/> (inside the liver) along <paramref name="dir"/> leaves it, or null.</summary>
    private static Vec3? Surface(Func<Vec3, double> signed, Vec3 from, Vec3 dir)
    {
        dir = dir.Normalized();
        bool inside = false;
        for (double t = 0; t < 400; t += 0.5)
        {
            double s = signed(from + dir * t);
            if (s < 0) inside = true;
            else if (inside) return from + dir * (t - 0.25);
        }
        return null;
    }

    /// <summary>How far along <paramref name="d"/> from capsule point <paramref name="p0"/> the depth below the capsule first reaches <paramref name="depth"/> (or the deepest point before the cleft would leave the liver).</summary>
    private static double LengthForDepth(Func<Vec3, double> signed, Vec3 p0, Vec3 d, double depth)
    {
        double best = 0, bestT = 2;
        for (double t = 0.5; t < 400; t += 0.5)
        {
            double s = signed(p0 + d * t);
            if (-s >= depth) return t;
            if (-s > best) { best = -s; bestT = t; }
            if (s > 1 && t > 10) break;
        }
        return bestT;
    }

    /// <summary>The first point along <paramref name="d"/> from <paramref name="p0"/> at least <paramref name="depth"/> below the capsule (the deepest within <paramref name="maxT"/> otherwise).</summary>
    private static Vec3 AlongToDepth(Func<Vec3, double> signed, Vec3 p0, Vec3 d, double depth, double maxT)
    {
        double best = double.MaxValue, bestT = 0;
        for (double t = 0; t < Math.Max(maxT, 20); t += 0.5)
        {
            double s = signed(p0 + d * t);
            if (-s >= depth) return p0 + d * t;
            if (s < best) { best = s; bestT = t; }
        }
        return p0 + d * bestT;
    }

    /// <summary><paramref name="v"/> turned by <paramref name="angle"/> radians about the z axis.</summary>
    private static Vec3 Rotate(Vec3 v, double angle) =>
        new(v.X * Math.Cos(angle) - v.Y * Math.Sin(angle), v.X * Math.Sin(angle) + v.Y * Math.Cos(angle), v.Z);

    /// <summary>The unit vector closest to +z perpendicular to <paramref name="d"/> (the sheet's spread: clefts run cranio-caudally).</summary>
    private static Vec3 VerticalIn(Vec3 d)
    {
        var z = new Vec3(0, 0, 1);
        Vec3 e = z - d * z.Dot(d);
        return e.Length < 1e-3 ? new Vec3(0, 1, 0) : e.Normalized();
    }

    /// <summary>Centres of the liver's surface label voxels (a 6-neighbour outside the liver).</summary>
    private static List<Vec3> SurfaceVoxels(BodyContext ctx, LiverField liver)
    {
        var list = new List<Vec3>();
        LabelBox box = liver.Box;
        int id = ctx.LiverId;
        for (int c = box.C0; c < box.C0 + box.Nc; c++)
            for (int b = box.B0; b < box.B0 + box.Nb; b++)
                for (int a = box.A0; a < box.A0 + box.Na; a++)
                {
                    if (liver.Mask[box.Index(a, b, c)] == 0) continue;
                    BodyLabels l = ctx.Labels;
                    if (l.At(a - 1, b, c) != id || l.At(a + 1, b, c) != id || l.At(a, b - 1, c) != id || l.At(a, b + 1, c) != id || l.At(a, b, c - 1) != id || l.At(a, b, c + 1) != id)
                        list.Add(ctx.LabelPos(a, b, c));
                }
        return list;
    }

    /// <summary>The share of <paramref name="surface"/> under a lens of radius <paramref name="radius"/> at least 1 mm thick.</summary>
    private static double Cover(List<Vec3> surface, Vec3 centre, double radius, double thickness)
    {
        if (surface.Count == 0 || thickness <= 1) return 0;
        double r = radius * Math.Sqrt(1 - 1 / (thickness * thickness));
        return surface.Count(p => (p - centre).Length < r) / (double)surface.Count;
    }

    /// <summary>The lens radius (mm) whose ≥1 mm part covers <paramref name="cover"/> of <paramref name="surface"/>.</summary>
    private static double RadiusForCover(List<Vec3> surface, Vec3 centre, double cover, double thickness)
    {
        if (cover <= 0 || surface.Count == 0) return 0;
        double lo = 2, hi = 600;
        for (int it = 0; it < 40; it++)
        {
            double mid = 0.5 * (lo + hi);
            if (Cover(surface, centre, mid, thickness) < cover) lo = mid;
            else hi = mid;
        }
        return 0.5 * (lo + hi);
    }
}
