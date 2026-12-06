using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

public static partial class BodyLesions
{
    /// <summary>CT number of free (unclotted) intraperitoneal blood, HU: RATIC free fluid reads 29–41 HU at its medians (Morison's pouch, perihepatic).</summary>
    public const double FreeBloodHu = 38.0;

    /// <summary>CT number of the sentinel clot beside the bleeding organ, HU (RATIC perisplenic clot 54; clot is 45–70).</summary>
    public const double SentinelClotHu = 58.0;

    /// <summary>How far from the bleeding point (along the fluid's path, mm) the blood is still clot.</summary>
    public const double SentinelClotReachMm = 25.0;

    /// <summary>How far from the liver and spleen the potential space reaches into abutting unlabelled soft tissue (diaphragm, wall), mm: without mass effect the blood stands in for it.</summary>
    public const double RimMm = 5.0;

    /// <summary>The fill order's weight on the fluid's path length from the bleeding point (per mm of path).</summary>
    public const double PathWeight = 0.5;

    /// <summary>The fill order's weight on height above the most dependent space (mm of path per mm of height): blood runs downhill in the supine patient.</summary>
    public const double GravityWeight = 1.0;

    /// <summary>The fill order's extra cost per mm into the patient's left (the right gutter is the main channel from the liver to the pelvis).</summary>
    public const double LeftSideWeight = 0.5;

    /// <summary>
    /// The peritoneal cavity approximated on the label grid over <see cref="Box"/> (the liver's dome down to the bladder's floor):
    /// <see cref="Candidate"/> marks unlabelled fat (1; or, 2, within <see cref="RimMm"/> of the liver or spleen, any unlabelled soft tissue: the
    /// potential perihepatic and perisplenic spaces) within 40 mm of an intraperitoneal organ, at least 6 mm from the retroperitoneal
    /// organs, vessels, spine and muscles, 8 mm from the lungs and heart, 2 mm from bone and 12 mm inside the skin. <see cref="ToLiver"/>
    /// is each voxel's distance from the liver (mm).
    /// </summary>
    internal sealed record PeritonealSpace(LabelBox Box, byte[] Candidate, float[] ToLiver);

    /// <summary>The peritoneal cavity approximation of <paramref name="body"/> (exposed for tests).</summary>
    internal static PeritonealSpace? PeritonealCavity(CtVoxelVolume body, BodyLabels labels) => new BodyContext(body, labels).Peritoneum;

    internal sealed partial class BodyContext
    {
        private PeritonealSpace? BuildPeritoneum()
        {
            BodyLabels l = Labels;
            bool[] liverSet = Set("liver");
            if (BoxOf(liverSet, 0) is not { } liverBox) return null;
            bool[] viscera = Set("liver", "spleen", "gallbladder", "stomach", "small_bowel", "colon", "urinary_bladder", "duodenum");
            bool[] retro = Set("kidney_*", "adrenal_gland_*", "pancreas", "aorta", "inferior_vena_cava", "portal_vein_and_splenic_vein", "iliac_*",
                "esophagus", "iliopsoas_*", "autochthon_*", "vertebrae_*", "sacrum", "hip_*", "gluteus_*", "spinal_cord", "prostate");
            bool[] thorax = Set("lung_*", "heart", "pulmonary_vein", "atrial_appendage_left", "trachea", "superior_vena_cava");
            bool[] bone = Set("rib_*", "costal_cartilages", "sternum", "femur_*", "humerus_*", "scapula_*", "clavicula_*");
            bool[] liverSpleen = Set("liver", "spleen");
            int cTop = Math.Min(l.Nz - 1, liverBox.C0 + liverBox.Nc + 1);
            int cBottom = BoxOf(Set("urinary_bladder"), 0) is { } bl ? bl.C0 : BoxOf(viscera, 0)?.C0 ?? 0;
            cBottom = Math.Max(0, cBottom - 3);
            var box = new LabelBox(0, 0, cBottom, l.Nx, l.Ny, cTop - cBottom + 1);

            // the body's CT numbers per label voxel: mean and greatest
            var mean = new float[box.Count];
            var max = new short[box.Count];
            Parallel.For(box.C0, box.C0 + box.Nc, c =>
            {
                var sum = new double[box.Na * box.Nb];
                var cnt = new int[box.Na * box.Nb];
                var mx = new short[box.Na * box.Nb];
                Array.Fill(mx, short.MinValue);
                int kLo = Math.Max(0, (int)Math.Floor((c - 0.5) * l.DzMm / Body.DzMm)), kHi = Math.Min(Body.Nz - 1, (int)Math.Ceiling((c + 0.5) * l.DzMm / Body.DzMm));
                for (int k = kLo; k <= kHi; k++)
                {
                    if ((int)Math.Round(k * Body.DzMm / l.DzMm) != c) continue;
                    for (int j = 0; j < Body.Ny; j++)
                    {
                        int b = (int)Math.Round(j * Body.DyMm / l.DyMm);
                        if (b >= l.Ny) continue;
                        long row = ((long)k * Body.Ny + j) * Body.Nx;
                        for (int i = 0; i < Body.Nx; i++)
                        {
                            int a = (int)Math.Round(i * Body.DxMm / l.DxMm);
                            if (a >= l.Nx) continue;
                            int m = b * box.Na + a;
                            short v = Body.Hu[row + i];
                            sum[m] += v; cnt[m]++;
                            if (v > mx[m]) mx[m] = v;
                        }
                    }
                }
                long o = (long)(c - box.C0) * box.Na * box.Nb;
                for (int m = 0; m < sum.Length; m++)
                {
                    mean[o + m] = cnt[m] > 0 ? (float)(sum[m] / cnt[m]) : CtVoxelVolume.AirHu;
                    max[o + m] = cnt[m] > 0 ? mx[m] : CtVoxelVolume.AirHu;
                }
            });

            byte[] Mask(bool[] set)
            {
                var mask = new byte[box.Count];
                Parallel.For(box.C0, box.C0 + box.Nc, c =>
                {
                    for (int b = 0; b < box.Nb; b++)
                        for (int a = 0; a < box.Na; a++)
                            if (set[l.At(a, b, c)]) mask[box.Index(a, b, c)] = 1;
                });
                return mask;
            }
            float[] Dist(byte[] mask) => DistanceMm(box, mask, l.DxMm, l.DyMm, l.DzMm);

            var cand = new byte[box.Count];
            for (long n = 0; n < cand.Length; n++) cand[n] = 1;
            void Keep(float[] d, Func<float, bool> ok)
            {
                for (long n = 0; n < cand.Length; n++) if (cand[n] != 0 && !ok(d[n])) cand[n] = 0;
            }
            Parallel.For(box.C0, box.C0 + box.Nc, c =>
            {
                for (int b = 0; b < box.Nb; b++)
                    for (int a = 0; a < box.Na; a++)
                        if (l.At(a, b, c) != 0) cand[box.Index(a, b, c)] = 0;
            });
            Keep(Dist(Mask(retro)), d => d > 6);
            Keep(Dist(Mask(thorax)), d => d > 8);
            Keep(Dist(Mask(bone)), d => d > 2);
            Keep(Dist(Mask(viscera)), d => d <= 40);
            Keep(Dist(ExteriorAir(box, mean)), d => d > 12);
            float[] toLiver = Dist(Mask(liverSet));
            float[] toLs = Dist(Mask(liverSpleen));
            for (long n = 0; n < cand.Length; n++)
            {
                if (cand[n] == 0) continue;
                float m = mean[n];
                short x = max[n];
                bool fat = m >= -250 && m <= -20 && x <= 30;
                bool rim = toLs[n] <= RimMm && m > -250 && m < 90 && x < 160;
                cand[n] = fat ? (byte)1 : rim ? (byte)2 : (byte)0;
            }
            return new PeritonealSpace(box, cand, toLiver);
        }

        /// <summary>Air outside the body: per label slice, the air (mean below −400 HU) reachable from the slice's border.</summary>
        private static byte[] ExteriorAir(LabelBox box, float[] mean)
        {
            var outside = new byte[box.Count];
            Parallel.For(0, box.Nc, c =>
            {
                long o = (long)c * box.Na * box.Nb;
                var stack = new Stack<int>();
                void Push(int a, int b)
                {
                    int m = b * box.Na + a;
                    if (outside[o + m] != 0 || mean[o + m] >= -400) return;
                    outside[o + m] = 1;
                    stack.Push(m);
                }
                for (int a = 0; a < box.Na; a++) { Push(a, 0); Push(a, box.Nb - 1); }
                for (int b = 0; b < box.Nb; b++) { Push(0, b); Push(box.Na - 1, b); }
                while (stack.Count > 0)
                {
                    int m = stack.Pop(), a = m % box.Na, b = m / box.Na;
                    if (a > 0) Push(a - 1, b);
                    if (a < box.Na - 1) Push(a + 1, b);
                    if (b > 0) Push(a, b - 1);
                    if (b < box.Nb - 1) Push(a, b + 1);
                }
            });
            return outside;
        }
    }

    /// <summary>The bleeding point when no laceration gives one: the right lobe's lateral capsule.</summary>
    private static Vec3? LiverSource(BodyContext ctx)
    {
        if (ctx.Liver is not { } liver) return null;
        var (gb, normal, _, _) = CantliePlane(ctx, liver);
        Vec3 right = Centroid(ctx, liver, p => (p - gb).Dot(normal) > 0);
        return Surface(p => ctx.Sample(liver.Signed, liver.Box, p), right, new Vec3(-1, 0, 0)) ?? right;
    }

    /// <summary>
    /// Paints <paramref name="h"/>'s free blood into the peritoneal cavity approximation (<see cref="PeritonealSpace"/>): the fluid's path
    /// length from the bleeding point (<paramref name="source"/>, else the right lobe's lateral capsule) through the cavity plus
    /// <see cref="GravityWeight"/> × the height above the most dependent space (and <see cref="LeftSideWeight"/> × the distance into the
    /// left) orders the label voxels; the first ones up to the volume asked fill (perihepatic and Morison's pouch, the right gutter, the
    /// pelvis, then the rest), blended into the body voxels (partial volume) but never into a labelled organ, bone or air. Blood is
    /// <see cref="FreeBloodHu"/>, turning to <see cref="SentinelClotHu"/> clot within <see cref="SentinelClotReachMm"/> of the bleeding point.
    /// The painted volume is brought within 2 % of the volume asked where the cavity holds it.
    /// </summary>
    private static BodyInjuryMeasure PaintHaemoperitoneum(BodyContext ctx, Haemoperitoneum h, Vec3? source)
    {
        if (ctx.Peritoneum is not { } space || (source ?? LiverSource(ctx)) is not { } src) return new BodyInjuryMeasure(0);
        LabelBox box = space.Box;
        byte[] cand = space.Candidate;
        BodyLabels l = ctx.Labels;

        // seeds: cavity next to the liver near the bleeding point
        var seeds = new List<long>();
        var near = new List<(long N, double D)>();
        for (int c = box.C0; c < box.C0 + box.Nc; c++)
            for (int b = box.B0; b < box.B0 + box.Nb; b++)
                for (int a = box.A0; a < box.A0 + box.Na; a++)
                {
                    long n = box.Index(a, b, c);
                    if (cand[n] == 0) continue;
                    double d = (ctx.LabelPos(a, b, c) - src).Length;
                    if (space.ToLiver[n] <= 8 && d <= 50) seeds.Add(n);
                    else if (space.ToLiver[n] <= 15) near.Add((n, d));
                }
        if (seeds.Count == 0) seeds.AddRange(near.OrderBy(x => x.D).Take(32).Select(x => x.N));
        if (seeds.Count == 0) return new BodyInjuryMeasure(0);

        // path length through the cavity (Dijkstra, 26 neighbours)
        var geo = new float[box.Count];
        Array.Fill(geo, float.MaxValue);
        var queue = new PriorityQueue<long, float>();
        foreach (long n in seeds) { geo[n] = 0; queue.Enqueue(n, 0); }
        var steps = new List<(int Da, int Db, int Dc, float W)>();
        for (int dc = -1; dc <= 1; dc++)
            for (int db = -1; db <= 1; db++)
                for (int da = -1; da <= 1; da++)
                    if (da != 0 || db != 0 || dc != 0)
                        steps.Add((da, db, dc, (float)Math.Sqrt(da * da * l.DxMm * l.DxMm + db * db * l.DyMm * l.DyMm + dc * dc * l.DzMm * l.DzMm)));
        var reached = new List<long>();
        while (queue.TryDequeue(out long n, out float g))
        {
            if (g > geo[n]) continue;
            reached.Add(n);
            int a = (int)(n % box.Na), b = (int)(n / box.Na % box.Nb), c = (int)(n / ((long)box.Na * box.Nb));
            foreach (var (da, db, dc, w) in steps)
            {
                int aa = a + da, bb = b + db, cc = c + dc;
                if ((uint)aa >= (uint)box.Na || (uint)bb >= (uint)box.Nb || (uint)cc >= (uint)box.Nc) continue;
                long m = ((long)cc * box.Nb + bb) * box.Na + aa;
                if (cand[m] == 0) continue;
                float ng = g + w;
                if (ng < geo[m]) { geo[m] = ng; queue.Enqueue(m, ng); }
            }
        }

        // fill order: path + height above the most dependent space + distance into the left
        Vec3 Pos(long n) => ctx.LabelPos(box.A0 + (int)(n % box.Na), box.B0 + (int)(n / box.Na % box.Nb), box.C0 + (int)(n / ((long)box.Na * box.Nb)));
        double yMin = reached.Min(n => Pos(n).Y);
        double xMid = ctx.BoxOf(ctx.Set("vertebrae_*"), 0) is { } vb ? (vb.A0 + vb.Na / 2.0) * l.DxMm : ctx.Body.Nx * ctx.Body.DxMm / 2;
        var cost = reached.Select(n => { Vec3 p = Pos(n); return PathWeight * geo[n] + GravityWeight * (p.Y - yMin) + LeftSideWeight * Math.Max(0, p.X - xMid); }).ToArray();
        long[] order = reached.ToArray();
        Array.Sort(cost, order);

        double cellMl = l.DxMm * l.DyMm * l.DzMm / 1000.0;
        var occ = new float[box.Count];
        int count = 0;
        void SetCount(int target)
        {
            target = Math.Clamp(target, 1, order.Length);
            for (; count < target; count++) occ[order[count]] = 1;
            for (; count > target; count--) occ[order[count - 1]] = 0;
        }
        SetCount((int)Math.Round(h.VolumeMl / cellMl));
        double painted = Fill(ctx, space, occ, order, count, geo, src, h.Seed, dryRun: true).Ml;
        for (int it = 0; it < 6 && painted > 0 && Math.Abs(painted - h.VolumeMl) > 0.02 * h.VolumeMl && !(count == order.Length && painted < h.VolumeMl); it++)
        {
            SetCount((int)Math.Round(count * h.VolumeMl / painted));
            painted = Fill(ctx, space, occ, order, count, geo, src, h.Seed, dryRun: true).Ml;
        }
        var (ml, clot) = Fill(ctx, space, occ, order, count, geo, src, h.Seed, dryRun: false);
        return new BodyInjuryMeasure(ml, ClotMl: clot, SiteMm: src);
    }

    /// <summary>Blends the filled label voxels (<paramref name="occ"/>, the first <paramref name="count"/> of <paramref name="order"/>) into the body; with <paramref name="dryRun"/> only measures.</summary>
    private static (double Ml, double ClotMl) Fill(BodyContext ctx, PeritonealSpace space, float[] occ, long[] order, int count, float[] geo, Vec3 src, int seed, bool dryRun)
    {
        LabelBox box = space.Box;
        int a0 = int.MaxValue, b0 = int.MaxValue, c0 = int.MaxValue, a1 = -1, b1 = -1, c1 = -1;
        for (int t = 0; t < count; t++)
        {
            long n = order[t];
            int a = (int)(n % box.Na), b = (int)(n / box.Na % box.Nb), c = (int)(n / ((long)box.Na * box.Nb));
            a0 = Math.Min(a0, a); a1 = Math.Max(a1, a); b0 = Math.Min(b0, b); b1 = Math.Max(b1, b); c0 = Math.Min(c0, c); c1 = Math.Max(c1, c);
        }
        if (a1 < 0) return (0, 0);
        var sub = new LabelBox(box.A0 + Math.Max(0, a0 - 1), box.B0 + Math.Max(0, b0 - 1), box.C0 + Math.Max(0, c0 - 1),
            Math.Min(box.Na - 1, a1 + 1) - Math.Max(0, a0 - 1) + 1, Math.Min(box.Nb - 1, b1 + 1) - Math.Max(0, b0 - 1) + 1, Math.Min(box.Nc - 1, c1 + 1) - Math.Max(0, c0 - 1) + 1);
        var (i0, i1, j0, j1, k0, k1) = ctx.BodyRange(sub);
        CtVoxelVolume body = ctx.Body;
        BodyLabels l = ctx.Labels;
        short[] hu = ctx.Hu;
        double voxelMl = ctx.VoxelMl;
        double ml = 0, clot = 0;
        object gate = new();
        Parallel.For(k0, k1 + 1, () => (Ml: 0.0, Clot: 0.0), (k, _, acc) =>
        {
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    Vec3 p = ctx.BodyPos(i, j, k);
                    int a = (int)Math.Round(p.X / l.DxMm), b = (int)Math.Round(p.Y / l.DyMm), c = (int)Math.Round(p.Z / l.DzMm);
                    // only inside the cavity: the nearest label voxel is in it (the blend never spills into wall or organ)
                    byte kind = sub.Contains(a, b, c) ? space.Candidate[box.Index(a, b, c)] : (byte)0;
                    if (kind == 0) continue;
                    double f = ctx.Sample(occ, box, p);
                    if (f <= 0.001) continue;
                    long idx = ((long)k * body.Ny + j) * body.Nx + i;
                    short orig = body.Hu[idx];
                    // fat voxels take blood; soft tissue only in the potential spaces against the liver and spleen
                    if (orig >= (kind == 1 ? 30 : 150) || orig < -500 || ctx.LabelAt(i, j, k) != 0) continue;
                    float g = geo[box.Index(a, b, c)];
                    double w = g == float.MaxValue ? 0 : SmoothStep(SentinelClotReachMm, 0.4 * SentinelClotReachMm, g) * SmoothStep(80, 40, (p - src).Length);
                    acc.Ml += f * voxelMl;
                    acc.Clot += f * w * voxelMl;
                    if (dryRun) continue;
                    double blood = FreeBloodHu + w * (SentinelClotHu - FreeBloodHu) + 4 * Noise(p, 4, seed + 31);
                    hu[idx] = (short)Math.Round((1 - f) * hu[idx] + f * blood);
                    ctx.MarkBlood(idx, f); // D264
                }
            return acc;
        }, acc => { lock (gate) { ml += acc.Ml; clot += acc.Clot; } });
        return (ml, clot);
    }
}
