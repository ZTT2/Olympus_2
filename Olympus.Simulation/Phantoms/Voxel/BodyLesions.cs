using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>One injury for <see cref="BodyLesions.Paint"/> to paint into a voxel body; <see cref="Seed"/> makes its shapes and texture.</summary>
public abstract record BodyInjury(int Seed);

/// <summary>
/// A blunt liver injury of AAST grade <see cref="Grade"/> (1–5, the 2018 organ injury scale: I subcapsular haematoma &lt;10 % of the
/// surface, laceration &lt;1 cm deep; II haematoma 10–50 %, laceration 1–3 cm deep and &lt;10 cm long; III haematoma &gt;50 %,
/// laceration &gt;3 cm deep; IV parenchymal disruption of 25–75 % of a lobe with active bleeding confined to the liver; V disruption
/// &gt;75 % of a lobe or a juxtahepatic venous injury), painted into the right lobe (<c>BodyLesions.Liver.cs</c>).
/// <see cref="ActiveBleeding"/> shows a contrast blush (active extravasation) or not; null follows the grade (IV and V bleed).
/// </summary>
public sealed record LiverLaceration(int Grade, int Seed = 1, bool? ActiveBleeding = null) : BodyInjury(Seed);

/// <summary>
/// Free intraperitoneal blood, <see cref="VolumeMl"/> mL, filling the supine patient's dependent peritoneal spaces from the liver (from the
/// laceration painted with it, if any): perihepatic space and Morison's pouch first, then the right paracolic gutter and pelvis, then
/// elsewhere, with a sentinel clot beside the liver (<c>BodyLesions.Haemoperitoneum.cs</c>).
/// </summary>
public sealed record Haemoperitoneum(double VolumeMl, int Seed = 1) : BodyInjury(Seed);

/// <summary>
/// What <see cref="BodyLesions.Paint"/> painted for one injury: its volume (mL, partial volume counted), the deepest laceration below the
/// capsule (mm), the longest laceration along the capsule (mm), the share of the liver's surface under subcapsular haematoma (%), the
/// share of the right lobe disrupted (%), the active bleeding (contrast blush, mL), for free blood the sentinel clot (mL), and the bleeding point (mm from the centre of the body's first voxel; the main cleft's capsule point).
/// </summary>
public sealed record BodyInjuryMeasure(double VolumeMl, double DepthMm = 0, double LengthMm = 0, double SubcapsularSurfacePercent = 0,
    double DisruptedLobePercent = 0, double ActiveBleedingMl = 0, double ClotMl = 0, Vec3? SiteMm = null);

/// <summary>
/// The painted body and one <see cref="BodyInjuryMeasure"/> per injury, in the order given. <see cref="Blush"/> lists the voxels of any
/// contrast blush (active bleeding), so <see cref="ContrastPhases.At(PaintedBody, BodyLabels, ContrastPhase, double)"/> can give the blush
/// its own iodine at each phase instead of the organ's (D219).
/// </summary>
public sealed record PaintedBody(CtVoxelVolume Volume, IReadOnlyList<BodyInjuryMeasure> Measures)
{
    /// <summary>The contrast blush's voxels (sorted by index within each laceration, lacerations in painting order); empty without active bleeding.</summary>
    public IReadOnlyList<BlushVoxel> Blush { get; init; } = [];

    /// <summary>
    /// The share of each body voxel (0–255, the volume's layout) that is painted blood: clefts, haematoma, blush and free blood (D264, for MR);
    /// null unless <see cref="BodyLesions.Paint(CtVoxelVolume, BodyLabels, IReadOnlyList{BodyInjury}, bool)"/> was asked to record it.
    /// </summary>
    public byte[]? Blood { get; init; }

    /// <summary>
    /// The painted body's slices <paramref name="k0"/> to <paramref name="k0"/> + <paramref name="count"/> − 1 (<see cref="CtVoxelVolume.Slab"/>)
    /// with the blush voxels inside them, re-indexed to the slab (D231). The measures are the whole body's (their sites stay in its frame).
    /// </summary>
    public PaintedBody Slab(int k0, int count)
    {
        CtVoxelVolume slab = Volume.Slab(k0, count);
        if (ReferenceEquals(slab, Volume)) return this;
        long plane = (long)Volume.Nx * Volume.Ny, first = k0 * plane, end = first + count * plane;
        return new PaintedBody(slab, Measures)
        {
            Blush = [.. Blush.Where(b => b.Index >= first && b.Index < end).Select(b => b with { Index = b.Index - first })],
            Blood = Blood is null ? null : Blood[(int)first..(int)end],
        };
    }
}

/// <summary>
/// One voxel of a painted contrast blush (D219): its index in the body, the share of it that is the blush (<see cref="Core"/>) and the
/// share that extravasated contrast pools into by the delayed phase (<see cref="Pooled"/>: the blush grown by
/// <see cref="BodyLesions.BlushPoolGrowth"/>, only into painted blood; at least <see cref="Core"/>), its CT number before the blush was
/// painted (<see cref="UnderHu"/>), the blush's own CT number there (<see cref="BlushHu"/>, the portal-venous blush with its texture) and
/// the voxel's painted CT number (<see cref="PaintedHu"/>, to tell whether a later injury painted over it).
/// </summary>
public readonly record struct BlushVoxel(long Index, float Core, float Pooled, short UnderHu, short BlushHu, short PaintedHu);

/// <summary>
/// Paints abdominal injuries into a voxel body's CT numbers before it is simulated, as <see cref="CtLesions"/> does bleeds into the head:
/// pure functions of the body, its organ labels (<see cref="BodyLabels"/>) and the injuries; deterministic for their seeds; edges blended
/// over one body voxel (partial volume); value-noise texture. Liver lacerations (<see cref="LiverLaceration"/>) and haemoperitoneum
/// (<see cref="Haemoperitoneum"/>); CT numbers calibrated on four RATIC portal-venous liver injuries (architecture D207). No mass effect.
/// </summary>
public static partial class BodyLesions
{
    /// <summary>SD of <see cref="CtLesions.ValueNoise"/> (trilinear between SD-1 lattice values: √(2/3)³).</summary>
    internal const double NoiseSd = 0.544;

    /// <summary>
    /// Paints <paramref name="injuries"/> into a copy of <paramref name="body"/> (same key and version; its content hash changes): liver
    /// lacerations first (the first one is the source of any free blood), then haemoperitoneum. No injuries: the body itself comes back,
    /// so its cache keys are unchanged.
    /// </summary>
    public static PaintedBody Paint(CtVoxelVolume body, BodyLabels labels, IReadOnlyList<BodyInjury> injuries) => Paint(body, labels, injuries, recordBlood: false);

    /// <summary>
    /// <see cref="Paint(CtVoxelVolume, BodyLabels, IReadOnlyList{BodyInjury})"/>, and with <paramref name="recordBlood"/> the share of each voxel
    /// that is painted blood (<see cref="PaintedBody.Blood"/>, D264: MR gives blood its own tissue; CT needs only the CT numbers).
    /// </summary>
    public static PaintedBody Paint(CtVoxelVolume body, BodyLabels labels, IReadOnlyList<BodyInjury> injuries, bool recordBlood)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(injuries);
        if (injuries.Count == 0) return new PaintedBody(body, []);
        foreach (BodyInjury injury in injuries)
            switch (injury)
            {
                case LiverLaceration { Grade: < 1 or > 5 } l:
                    throw new ArgumentOutOfRangeException(nameof(injuries), l.Grade, "A liver injury's AAST grade is 1 to 5.");
                case Haemoperitoneum h when !(h.VolumeMl > 0) || double.IsInfinity(h.VolumeMl):
                    throw new ArgumentOutOfRangeException(nameof(injuries), h.VolumeMl, "Free blood needs a positive volume (mL).");
                case null:
                    throw new ArgumentException("An injury is missing.", nameof(injuries));
            }
        var ctx = new BodyContext(body, labels) { Blood = recordBlood ? new byte[body.Hu.LongLength] : null };
        var measures = new BodyInjuryMeasure[injuries.Count];
        Vec3? source = null;
        for (int n = 0; n < injuries.Count; n++)
            if (injuries[n] is LiverLaceration lac)
            {
                measures[n] = PaintLiver(ctx, lac, out Vec3 origin);
                source ??= origin;
            }
        for (int n = 0; n < injuries.Count; n++)
            if (injuries[n] is Haemoperitoneum h) measures[n] = PaintHaemoperitoneum(ctx, h, source);
        var painted = new CtVoxelVolume(body.Key, body.Version, body.Nx, body.Ny, body.Nz, body.DxMm, body.DyMm, body.DzMm, body.OriginMm, body.SourceKv, ctx.Hu);
        return new PaintedBody(painted, measures) { Blush = ctx.Blush, Blood = ctx.Blood };
    }

    /// <summary>
    /// The injuries for one liver injury as Sim Med states it: AAST <paramref name="grade"/> (1–5), the blood in the belly
    /// (<paramref name="bloodInBellyMl"/>, mL; free blood when at least 1 mL) and whether it is actively bleeding (the contrast blush).
    /// </summary>
    public static IReadOnlyList<BodyInjury> LiverInjury(int grade, double bloodInBellyMl, bool activelyBleeding, int seed = 1)
    {
        var list = new List<BodyInjury> { new LiverLaceration(grade, seed, activelyBleeding) };
        if (bloodInBellyMl >= 1) list.Add(new Haemoperitoneum(bloodInBellyMl, seed));
        return list;
    }

    private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

    private static double SmoothStep(double a, double b, double x)
    {
        double t = Clamp01((x - a) / (b - a));
        return t * t * (3 - 2 * t);
    }

    /// <summary>Value noise scaled to SD 1 at <paramref name="p"/> (mm) on a lattice of <paramref name="latticeMm"/>.</summary>
    private static double Noise(Vec3 p, double latticeMm, int seed) =>
        CtLesions.ValueNoise(p.X / latticeMm, p.Y / latticeMm, p.Z / latticeMm, seed) / NoiseSd;

    /// <summary>A deterministic uniform number in [0, 1) for (seed, a, b).</summary>
    private static double Uniform(int seed, int a, int b)
    {
        uint h = (uint)seed * 0x9E3779B1u ^ (uint)a * 0x85EBCA77u ^ (uint)b * 0xC2B2AE3Du;
        h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
        return h / 4294967296.0;
    }

    /// <summary>A box of label voxels: first corner (A0, B0, C0) and size.</summary>
    internal readonly record struct LabelBox(int A0, int B0, int C0, int Na, int Nb, int Nc)
    {
        public long Count => (long)Na * Nb * Nc;
        public long Index(int a, int b, int c) => ((long)(c - C0) * Nb + (b - B0)) * Na + (a - A0);
        public bool Contains(int a, int b, int c) => a >= A0 && b >= B0 && c >= C0 && a < A0 + Na && b < B0 + Nb && c < C0 + Nc;
    }

    /// <summary>
    /// Euclidean distance (mm) from every voxel of <paramref name="box"/> to the nearest voxel where <paramref name="feature"/> is set
    /// (0 there; <see cref="float.MaxValue"/> when there is none): Felzenszwalb–Huttenlocher's separable exact transform, anisotropic.
    /// </summary>
    internal static float[] DistanceMm(LabelBox box, byte[] feature, double sa, double sb, double sc)
    {
        const double inf = 1e20;
        int na = box.Na, nb = box.Nb, nc = box.Nc;
        var f = new double[box.Count];
        for (long n = 0; n < f.Length; n++) f[n] = feature[n] != 0 ? 0 : inf;
        // along a
        Parallel.For(0, nb * nc, () => new Lines(Math.Max(na, Math.Max(nb, nc))), (line, _, w) =>
        {
            long o = (long)line * na;
            for (int q = 0; q < na; q++) w.F[q] = f[o + q];
            Transform1D(w, na, sa);
            for (int q = 0; q < na; q++) f[o + q] = w.D[q];
            return w;
        }, _ => { });
        // along b
        Parallel.For(0, na * nc, () => new Lines(Math.Max(na, Math.Max(nb, nc))), (line, _, w) =>
        {
            int a = line % na, c = line / na;
            for (int q = 0; q < nb; q++) w.F[q] = f[((long)c * nb + q) * na + a];
            Transform1D(w, nb, sb);
            for (int q = 0; q < nb; q++) f[((long)c * nb + q) * na + a] = w.D[q];
            return w;
        }, _ => { });
        // along c
        Parallel.For(0, na * nb, () => new Lines(Math.Max(na, Math.Max(nb, nc))), (line, _, w) =>
        {
            for (int q = 0; q < nc; q++) w.F[q] = f[(long)q * na * nb + line];
            Transform1D(w, nc, sc);
            for (int q = 0; q < nc; q++) f[(long)q * na * nb + line] = w.D[q];
            return w;
        }, _ => { });
        var d = new float[f.Length];
        for (long n = 0; n < f.Length; n++) d[n] = f[n] >= inf / 2 ? float.MaxValue : (float)Math.Sqrt(f[n]);
        return d;
    }

    private sealed class Lines(int n)
    {
        public readonly double[] F = new double[n], D = new double[n], Z = new double[n + 1];
        public readonly int[] V = new int[n];
    }

    /// <summary>1-D squared distance transform of w.F (spacing s) into w.D: the lower envelope of parabolas.</summary>
    private static void Transform1D(Lines w, int n, double s)
    {
        const double inf = 1e20;
        double[] f = w.F, z = w.Z;
        int[] v = w.V;
        int k = -1;
        for (int q = 0; q < n; q++)
        {
            if (f[q] >= inf / 2) continue;
            double x = double.NegativeInfinity, fq = f[q] + q * s * q * s;
            while (k >= 0)
            {
                int p = v[k];
                x = (fq - (f[p] + p * s * p * s)) / (2 * s * (q - p));
                if (x <= z[k]) k--;
                else break;
            }
            if (k < 0) x = double.NegativeInfinity;
            k++;
            v[k] = q;
            z[k] = x;
            z[k + 1] = double.PositiveInfinity;
        }
        if (k < 0)
        {
            for (int q = 0; q < n; q++) w.D[q] = inf;
            return;
        }
        int j = 0;
        for (int q = 0; q < n; q++)
        {
            double x = q * s;
            while (z[j + 1] < x) j++;
            double dx = x - v[j] * s;
            w.D[q] = dx * dx + f[v[j]];
        }
    }

    /// <summary>
    /// What every injury needs from the body and its labels, computed once per <see cref="Paint"/>: the CT numbers being painted, the
    /// label-grid mapping (positions in mm from the centre of the body's first voxel, +x patient left, +y anterior, +z cranial), class
    /// sets and the liver's signed distance field.
    /// </summary>
    internal sealed partial class BodyContext
    {
        public BodyContext(CtVoxelVolume body, BodyLabels labels) : this(body, labels, paints: true)
        {
        }

        /// <summary>
        /// A context that paints (<paramref name="paints"/>: its own copy of the CT numbers, the shared fields of
        /// <see cref="SharedFor"/>) or only builds those fields (no copy; never painted).
        /// </summary>
        private BodyContext(CtVoxelVolume body, BodyLabels labels, bool paints)
        {
            Body = body;
            Labels = labels;
            Hu = paints ? (short[])body.Hu.Clone() : body.Hu;
            LiverId = labels.IdOf("liver");
            if (paints)
            {
                Shared shared = SharedFor(body, labels);
                _liver = shared.Liver;
                _peritoneum = shared.Peritoneum;
            }
            else
            {
                _liver = new Lazy<LiverField?>(BuildLiver);
                _peritoneum = new Lazy<PeritonealSpace?>(BuildPeritoneum);
            }
        }

        /// <summary>
        /// The liver's distance fields and the peritoneal cavity are pure functions of the unpainted body and its labels (they read
        /// <see cref="Body"/>, never the painted <see cref="Hu"/>), so they are built once per (body, labels) and reused by every later
        /// <see cref="Paint"/> while both are alive (D215: about a second a paint on RATIC 12358).
        /// </summary>
        private sealed class Shared(BodyContext builder)
        {
            public Lazy<LiverField?> Liver { get; } = new(builder.BuildLiver);
            public Lazy<PeritonealSpace?> Peritoneum { get; } = new(builder.BuildPeritoneum);
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CtVoxelVolume,
            System.Runtime.CompilerServices.ConditionalWeakTable<BodyLabels, Shared>> SharedFields = new();

        private static Shared SharedFor(CtVoxelVolume body, BodyLabels labels) =>
            SharedFields.GetValue(body, _ => new()).GetValue(labels, l => new Shared(new BodyContext(body, l, paints: false)));

        public CtVoxelVolume Body { get; }
        public BodyLabels Labels { get; }
        public short[] Hu { get; }
        public int LiverId { get; }

        /// <summary>The contrast blush's voxels painted so far, in painting order (<see cref="PaintedBody.Blush"/>, D219).</summary>
        public List<BlushVoxel> Blush { get; } = [];

        /// <summary>The painted blood share of each voxel (0–255), when recorded (D264); null otherwise.</summary>
        public byte[]? Blood { get; init; }

        /// <summary>Records that <paramref name="fraction"/> of voxel <paramref name="index"/> is painted blood (the larger share wins).</summary>
        public void MarkBlood(long index, double fraction)
        {
            if (Blood is null || !(fraction > 0)) return;
            byte b = (byte)Math.Clamp(Math.Round(fraction * 255), 0, 255);
            if (b > Blood[index]) Blood[index] = b;
        }

        public double VoxelMl => Body.DxMm * Body.DyMm * Body.DzMm / 1000.0;
        public double Edge => Math.Max(Body.DxMm, Math.Max(Body.DyMm, Body.DzMm));

        /// <summary>Centre of label voxel (a, b, c), mm.</summary>
        public Vec3 LabelPos(int a, int b, int c) => new(a * Labels.DxMm, b * Labels.DyMm, c * Labels.DzMm);

        /// <summary>Centre of body voxel (i, j, k), mm.</summary>
        public Vec3 BodyPos(int i, int j, int k) => new(i * Body.DxMm, j * Body.DyMm, k * Body.DzMm);

        /// <summary>The ids of the named classes and of every class starting with a name ending in '_' or '*'.</summary>
        public bool[] Set(params string[] names)
        {
            var set = new bool[256];
            foreach (string name in names)
            {
                if (name.EndsWith('*'))
                    foreach (int id in Labels.IdsStartingWith(name[..^1])) set[id] = true;
                else if (Labels.IdOf(name) is >= 0 and < 256 and int id) set[id] = true;
            }
            return set;
        }

        /// <summary>Trilinear sample of <paramref name="field"/> (over <paramref name="box"/>) at <paramref name="p"/> (mm), clamped to the box.</summary>
        public double Sample(float[] field, LabelBox box, Vec3 p)
        {
            double x = Math.Clamp(p.X / Labels.DxMm - box.A0, 0, box.Na - 1.000001), y = Math.Clamp(p.Y / Labels.DyMm - box.B0, 0, box.Nb - 1.000001),
                z = Math.Clamp(p.Z / Labels.DzMm - box.C0, 0, box.Nc - 1.000001);
            int a = (int)x, b = (int)y, c = (int)z;
            double fx = x - a, fy = y - b, fz = z - c;
            int na = box.Na, nb = box.Nb;
            int a1 = Math.Min(a + 1, na - 1), b1 = Math.Min(b + 1, nb - 1), c1 = Math.Min(c + 1, box.Nc - 1);
            double V(int aa, int bb, int cc) => field[((long)cc * nb + bb) * na + aa];
            double v0 = (1 - fy) * ((1 - fx) * V(a, b, c) + fx * V(a1, b, c)) + fy * ((1 - fx) * V(a, b1, c) + fx * V(a1, b1, c));
            double v1 = (1 - fy) * ((1 - fx) * V(a, b, c1) + fx * V(a1, b, c1)) + fy * ((1 - fx) * V(a, b1, c1) + fx * V(a1, b1, c1));
            return (1 - fz) * v0 + fz * v1;
        }

        /// <summary>The label box of every voxel whose class is in <paramref name="set"/>, grown by <paramref name="margin"/> voxels; null when there is none.</summary>
        public LabelBox? BoxOf(bool[] set, int margin)
        {
            BodyLabels l = Labels;
            int a0 = int.MaxValue, b0 = int.MaxValue, c0 = int.MaxValue, a1 = -1, b1 = -1, c1 = -1;
            for (int c = 0; c < l.Nz; c++)
                for (int b = 0; b < l.Ny; b++)
                {
                    long row = ((long)c * l.Ny + b) * l.Nx;
                    for (int a = 0; a < l.Nx; a++)
                    {
                        if (!set[l.Ids[row + a]]) continue;
                        if (a < a0) a0 = a; if (a > a1) a1 = a;
                        if (b < b0) b0 = b; if (b > b1) b1 = b;
                        if (c < c0) c0 = c; if (c > c1) c1 = c;
                    }
                }
            if (a1 < 0) return null;
            a0 = Math.Max(0, a0 - margin); b0 = Math.Max(0, b0 - margin); c0 = Math.Max(0, c0 - margin);
            a1 = Math.Min(l.Nx - 1, a1 + margin); b1 = Math.Min(l.Ny - 1, b1 + margin); c1 = Math.Min(l.Nz - 1, c1 + margin);
            return new LabelBox(a0, b0, c0, a1 - a0 + 1, b1 - b0 + 1, c1 - c0 + 1);
        }

        /// <summary>The body-voxel index range covering label box <paramref name="box"/> (inclusive), clipped to the body.</summary>
        public (int I0, int I1, int J0, int J1, int K0, int K1) BodyRange(LabelBox box)
        {
            static int Lo(double v) => (int)Math.Floor(v);
            static int Hi(double v) => (int)Math.Ceiling(v);
            return (Math.Max(0, Lo((box.A0 - 0.5) * Labels.DxMm / Body.DxMm)), Math.Min(Body.Nx - 1, Hi((box.A0 + box.Na - 0.5) * Labels.DxMm / Body.DxMm)),
                Math.Max(0, Lo((box.B0 - 0.5) * Labels.DyMm / Body.DyMm)), Math.Min(Body.Ny - 1, Hi((box.B0 + box.Nb - 0.5) * Labels.DyMm / Body.DyMm)),
                Math.Max(0, Lo((box.C0 - 0.5) * Labels.DzMm / Body.DzMm)), Math.Min(Body.Nz - 1, Hi((box.C0 + box.Nc - 0.5) * Labels.DzMm / Body.DzMm)));
        }

        /// <summary>The class at body voxel (i, j, k).</summary>
        public byte LabelAt(int i, int j, int k) => Labels.AtBodyVoxel(Body, i, j, k);

        private readonly Lazy<LiverField?> _liver;
        private readonly Lazy<PeritonealSpace?> _peritoneum;

        /// <summary>The liver's signed distance field (null when the labels have no liver).</summary>
        public LiverField? Liver => _liver.Value;

        /// <summary>The peritoneal cavity's approximation (null when the labels have no liver).</summary>
        public PeritonealSpace? Peritoneum => _peritoneum.Value;

        private LiverField? BuildLiver()
        {
            if (LiverId < 0) return null;
            var set = new bool[256];
            set[LiverId] = true;
            if (BoxOf(set, 24) is not { } box) return null;
            // the outer surface counts the vessels running in the liver (portal vein, retrohepatic IVC) as liver: depth is below the capsule
            bool[] vessels = Set("portal_vein_and_splenic_vein", "inferior_vena_cava");
            var inside = new byte[box.Count];
            var outer = new byte[box.Count];
            for (int c = box.C0; c < box.C0 + box.Nc; c++)
                for (int b = box.B0; b < box.B0 + box.Nb; b++)
                    for (int a = box.A0; a < box.A0 + box.Na; a++)
                    {
                        long n = box.Index(a, b, c);
                        byte id = Labels.At(a, b, c);
                        inside[n] = id == LiverId ? (byte)1 : (byte)0;
                        outer[n] = id == LiverId || vessels[id] ? (byte)1 : (byte)0;
                    }
            return new LiverField(box, SignedField(box, inside), SignedField(box, outer), inside);
        }

        /// <summary>Signed distance (mm) to the surface of <paramref name="mask"/>: negative inside, the surface halfway between label voxels.</summary>
        private float[] SignedField(LabelBox box, byte[] mask)
        {
            var complement = new byte[mask.Length];
            for (long n = 0; n < mask.Length; n++) complement[n] = mask[n] != 0 ? (byte)0 : (byte)1;
            float[] toMask = DistanceMm(box, mask, Labels.DxMm, Labels.DyMm, Labels.DzMm);
            float[] toOutside = DistanceMm(box, complement, Labels.DxMm, Labels.DyMm, Labels.DzMm);
            double half = 0.5 * Math.Min(Labels.DxMm, Math.Min(Labels.DyMm, Labels.DzMm));
            var signed = new float[box.Count];
            for (long n = 0; n < signed.Length; n++)
                signed[n] = mask[n] != 0 ? (float)-(Math.Min(toOutside[n], 1e6f) - half) : (float)(Math.Min(toMask[n], 1e6f) - half);
            return signed;
        }
    }

    /// <summary>
    /// The liver over <see cref="Box"/>: signed distance (mm; negative inside) to its labelled tissue (<see cref="Signed"/>: where paint
    /// may go) and to its outer surface with the vessels in it counted as liver (<see cref="Outer"/>: depth below the capsule), and its mask.
    /// </summary>
    internal sealed record LiverField(LabelBox Box, float[] Signed, float[] Outer, byte[] Mask);
}
