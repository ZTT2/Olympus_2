using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>
/// A linear skull fracture for <see cref="CtLesions.Paint(CtVoxelVolume, IReadOnlyList{IntracranialBleed}, IReadOnlyList{SkullFracture}, bool)"/>:
/// a thin lucent line through the calvarium centred on the vault like a bleed (side, azimuth from anterior, elevation; degrees), its
/// length over the vault and width (mm), its orientation on the vault (0: runs up and down, 90: runs front to back) and, optionally, a
/// depressed fragment beside it pushed in by up to <paramref name="DepressionMm"/> at the line. The line meanders slightly (seeded).
/// </summary>
public sealed record SkullFracture(BleedSide Side, double AzimuthDeg = 90.0, double ElevationDeg = 25.0, double LengthMm = CtLesions.FractureLengthMm,
    double WidthMm = CtLesions.FractureWidthMm, double OrientationDeg = 0.0, double DepressionMm = 0.0, int Seed = 1)
{
    /// <summary>The fracture over <paramref name="bleed"/> (an epidural is usually under one): same side, place and seed.</summary>
    public static SkullFracture Over(IntracranialBleed bleed, double depressionMm = 0.0)
    {
        ArgumentNullException.ThrowIfNull(bleed);
        return new SkullFracture(bleed.Side, bleed.AzimuthDeg, bleed.ElevationDeg, DepressionMm: depressionMm, Seed: bleed.Seed);
    }
}

/// <summary>
/// The CSF spaces of a head found by <see cref="CtLesions.FindCsfSpaces"/>: per voxel (slice-major like the volume)
/// <see cref="None"/>, <see cref="Subarachnoid"/> (sulci, fissures, cisterns) or <see cref="Ventricle"/>, with their volumes (mL, the
/// CSF part of each voxel).
/// </summary>
public sealed record CsfSpaces(byte[] Labels, double SubarachnoidMl, double VentricleMl)
{
    public const byte None = 0, Subarachnoid = 1, Ventricle = 2;
}

public static partial class CtLesions
{
    /// <summary>How far below the local brain a voxel must read to be mostly CSF, HU (the head's own contrast, so beam hardening or a scanner offset that lifts brain and CSF together does not matter).</summary>
    public const double CsfContrastHu = 20.0;

    /// <summary>How far below the local brain pure CSF reads, HU (brain ≈ 30–45, CSF ≈ 0–15); clamped to <see cref="CsfReferenceHu"/>–18.</summary>
    public const double CsfBelowBrainHu = 30.0;

    /// <summary>Lowest CT number counted as CSF, HU (below: fat or air).</summary>
    public const double CsfFloorHu = -15.0;

    /// <summary>Lowest CT number of pure CSF, HU.</summary>
    public const double CsfReferenceHu = 5.0;

    /// <summary>The brain CT number the blood numbers belong to, HU: where the head's brain reads higher (beam hardening near the vertex), the blood in its CSF spaces reads higher by as much (up to 15 HU), so it keeps its contrast.</summary>
    public const double NominalBrainHu = 38.0;

    /// <summary>Cell of the local brain level (the mean of brain-range voxels around a voxel), mm.</summary>
    public const double BrainLevelCellMm = 8.0;

    /// <summary>Half-width of a traumatic subarachnoid haemorrhage's spread over the convexity (angle from its centre), degrees.</summary>
    public const double SubarachnoidExtentDeg = 55.0;

    /// <summary>Depth below the inner table that a convexity subarachnoid haemorrhage fills (the sulci), mm.</summary>
    public const double ConvexityDepthMm = 25.0;

    /// <summary>A subarachnoid clot this thick (mm) fills the sulcus with whole blood; thinner layers mix with CSF (Fisher: thin &lt; 1 mm).</summary>
    public const double SubarachnoidFullLayerMm = 2.0;

    /// <summary>The least blood fraction of the CSF a subarachnoid haemorrhage leaves (thin, diluted blood).</summary>
    public const double SubarachnoidMinBloodFraction = 0.35;

    /// <summary>Least depth below the inner table of a ventricle voxel, mm; ventricles are seeded deeper than <see cref="VentricleSeedDepthMm"/>.</summary>
    public const double VentricleDepthMm = 12.0, VentricleSeedDepthMm = 25.0;

    /// <summary>Default length (mm) and width (mm) of a skull fracture line.</summary>
    public const double FractureLengthMm = 60.0, FractureWidthMm = 1.0;

    /// <summary>CT number filling a fracture line (clot and soft tissue in the gap), HU.</summary>
    public const double FractureHu = 45.0;

    /// <summary>How far a fracture line meanders either side of its great circle, mm.</summary>
    public const double FractureWobbleMm = 1.2;

    /// <summary>Whether <paramref name="kind"/> fills the CSF spaces (painted by <see cref="PaintCsf"/>, no mass effect) rather than lying under the table.</summary>
    public static bool IsCsfKind(BleedKind kind) => kind is BleedKind.Subarachnoid or BleedKind.SubarachnoidBasal or BleedKind.Intraventricular;

    /// <summary>
    /// Paints <paramref name="bleeds"/> as <see cref="Paint(CtVoxelVolume, IReadOnlyList{IntracranialBleed}, bool)"/> does, then cuts
    /// <paramref name="fractures"/> through the calvarium (<see cref="Fracture"/>). No fractures: exactly the bleeds-only result.
    /// </summary>
    public static PaintedHead Paint(CtVoxelVolume head, IReadOnlyList<IntracranialBleed> bleeds, IReadOnlyList<SkullFracture> fractures, bool massEffect = true)
    {
        ArgumentNullException.ThrowIfNull(fractures);
        PaintedHead painted = Paint(head, bleeds, massEffect);
        if (fractures.Count == 0) return painted;
        foreach (SkullFracture f in fractures)
            if (!(f.LengthMm > 0) || !(f.WidthMm > 0) || !(f.DepressionMm >= 0))
                throw new ArgumentOutOfRangeException(nameof(fractures), f, "A fracture needs a positive length and width and a depression of zero or more (mm).");
        Vec3 centre = HeadCentre(head);
        float[] table = InnerTable(head, centre);
        var hu = ReferenceEquals(painted.Volume, head) ? (short[])head.Hu.Clone() : painted.Volume.Hu;
        foreach (SkullFracture f in fractures) Fracture(head, hu, f, centre, table);
        var volume = new CtVoxelVolume(head.Key, head.Version, head.Nx, head.Ny, head.Nz, head.DxMm, head.DyMm, head.DzMm, head.OriginMm, head.SourceKv, hu);
        return new PaintedHead(volume, painted.VolumesMl, painted.MaxThicknessMm);
    }

    /// <summary>The CSF spaces of <paramref name="head"/> (<see cref="CsfLabels"/>).</summary>
    public static CsfSpaces FindCsfSpaces(CtVoxelVolume head)
    {
        ArgumentNullException.ThrowIfNull(head);
        Vec3 centre = HeadCentre(head);
        CsfMap map = CsfLabels(head, head.Hu, centre, InnerTable(head, centre));
        double voxelMl = head.DxMm * head.DyMm * head.DzMm / 1000.0, sub = 0, vent = 0;
        int nx = head.Nx, ny = head.Ny;
        for (long idx = 0; idx < map.Labels.Length; idx++)
        {
            if (map.Labels[idx] == CsfSpaces.None) continue;
            double ml = map.Fraction(head.Hu[idx], (int)(idx % nx), (int)(idx / nx % ny), (int)(idx / ((long)nx * ny))) * voxelMl;
            if (map.Labels[idx] == CsfSpaces.Ventricle) vent += ml; else sub += ml;
        }
        return new CsfSpaces(map.Labels, sub, vent);
    }

    /// <summary>The depth (mm) of a dependent intraventricular layer holding <paramref name="ml"/> mL of blood in <paramref name="head"/>'s ventricles.</summary>
    public static double IntraventricularDepthForVolume(CtVoxelVolume head, double ml)
    {
        ArgumentNullException.ThrowIfNull(head);
        if (!(ml > 0)) throw new ArgumentOutOfRangeException(nameof(ml), ml, "The volume must be positive (mL).");
        Vec3 centre = HeadCentre(head);
        CsfMap map = CsfLabels(head, head.Hu, centre, InnerTable(head, centre));
        int nx = head.Nx, ny = head.Ny;
        var perRow = new double[ny]; // CSF mL per y row (the layer fills rows from the most posterior up)
        double voxelMl = head.DxMm * head.DyMm * head.DzMm / 1000.0;
        for (long idx = 0; idx < map.Labels.Length; idx++)
            if (map.Labels[idx] == CsfSpaces.Ventricle)
            {
                int j = (int)(idx / nx % ny);
                perRow[j] += map.Fraction(head.Hu[idx], (int)(idx % nx), j, (int)(idx / ((long)nx * ny))) * voxelMl;
            }
        int first = Array.FindIndex(perRow, v => v > 0);
        if (first < 0) throw new InvalidOperationException("The head has no ventricles.");
        double sum = 0;
        for (int j = first; j < ny; j++)
        {
            if (sum + perRow[j] >= ml) return (j - first + (ml - sum) / perRow[j]) * head.DyMm;
            sum += perRow[j];
        }
        return (ny - first) * head.DyMm;
    }

    /// <summary>
    /// The CSF labels of a head and its local brain level (the mean of brain-range voxels, 20–70 HU, inside the skull per
    /// <see cref="BrainLevelCellMm"/> cell, smoothed over the neighbouring cells, trilinear between cell centres): a voxel's CSF
    /// fraction is its place on the line from the brain level B down to pure CSF at B − <see cref="CsfBelowBrainHu"/>.
    /// </summary>
    internal sealed class CsfMap(byte[] labels, float[] level, int cx, int cy, int cz, int ci, int cj, int ck)
    {
        public byte[] Labels { get; } = labels;

        /// <summary>The local brain level at voxel (i, j, k), HU.</summary>
        public double Brain(int i, int j, int k)
        {
            double x = Math.Clamp((i + 0.5) / ci - 0.5, 0, cx - 1), y = Math.Clamp((j + 0.5) / cj - 0.5, 0, cy - 1), z = Math.Clamp((k + 0.5) / ck - 0.5, 0, cz - 1);
            int x0 = Math.Min((int)x, Math.Max(0, cx - 2)), y0 = Math.Min((int)y, Math.Max(0, cy - 2)), z0 = Math.Min((int)z, Math.Max(0, cz - 2));
            int x1 = Math.Min(x0 + 1, cx - 1), y1 = Math.Min(y0 + 1, cy - 1), z1 = Math.Min(z0 + 1, cz - 1);
            double fx = x - x0, fy = y - y0, fz = z - z0;
            double L(int a, int b, int c) => level[(c * cy + b) * cx + a];
            return (1 - fz) * ((1 - fy) * ((1 - fx) * L(x0, y0, z0) + fx * L(x1, y0, z0)) + fy * ((1 - fx) * L(x0, y1, z0) + fx * L(x1, y1, z0)))
                   + fz * ((1 - fy) * ((1 - fx) * L(x0, y0, z1) + fx * L(x1, y0, z1)) + fy * ((1 - fx) * L(x0, y1, z1) + fx * L(x1, y1, z1)));
        }

        /// <summary>The CT number of pure CSF where the brain reads <paramref name="brain"/>, HU.</summary>
        public static double Reference(double brain) => Math.Clamp(brain - CsfBelowBrainHu, CsfReferenceHu, 18.0);

        /// <summary>The CSF fraction of voxel (i, j, k) reading <paramref name="hu"/>.</summary>
        public double Fraction(double hu, int i, int j, int k)
        {
            double b = Brain(i, j, k), c = Reference(b);
            return Math.Clamp((b - hu) / (b - c), 0, 1);
        }
    }

    /// <summary>
    /// The CSF spaces of the head whose CT numbers are <paramref name="hu"/>: voxels inside the inner table at least
    /// <see cref="CsfContrastHu"/> below the local brain level (and above <see cref="CsfFloorHu"/>); below the table grid (the skull
    /// base) within 70 mm of the centre, 60 mm below it, behind the orbits and clear of bone and air (whose partial-volume edge reads
    /// like CSF). The ventricles are grown from CSF deep in the centre of the head (at least <see cref="VentricleSeedDepthMm"/> under the
    /// table, off the midline, where only the lateral ventricles lie) through CSF at least <see cref="VentricleDepthMm"/> deep and above
    /// the tentorial notch, keeping the large pieces (both lateral ventricles, not a deep sulcus); the rest, without specks, is the
    /// subarachnoid space. Each space then takes in its partial-volume rim (one voxel still a little below the brain level).
    /// </summary>
    internal static CsfMap CsfLabels(CtVoxelVolume head, short[] hu, Vec3 centre, float[] table)
    {
        int nx = head.Nx, ny = head.Ny, nz = head.Nz;
        long n = hu.LongLength;
        if (n > int.MaxValue) throw new InvalidOperationException("The volume is too large for the CSF search.");
        const byte Core = 1, Deep = 2, Seed = 4, Inside = 8, Rejoin = 16, Central = 32;
        var flags = new byte[n];
        var depthOf = new float[n];
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            double z = head.OriginMm.Z + k * head.DzMm - centre.Z;
            for (int j = 0; j < ny; j++)
            {
                double y = head.OriginMm.Y + j * head.DyMm - centre.Y;
                for (int i = 0; i < nx; i++)
                {
                    long idx = ((long)k * ny + j) * nx + i;
                    if (hu[idx] >= BoneHu) continue;
                    double x = head.OriginMm.X + i * head.DxMm - centre.X, r = Math.Sqrt(x * x + y * y + z * z);
                    double el = r < 1e-6 ? 90.0 : Math.Asin(Math.Clamp(z / r, -1.0, 1.0)) * 180.0 / Math.PI;
                    double rIn = el >= ElevationMinDeg ? TableAt(table, Math.Atan2(x, y), el) : double.NaN;
                    bool inside;
                    double depth;
                    if (!double.IsNaN(rIn)) { inside = r < rIn - 0.5 && (el > -15.0 || (y < 40.0 && ClearOfBoneAndAir(head, hu, i, j, k))); depth = rIn - r; }
                    else
                    {
                        inside = el < ElevationMinDeg + 1 && z > -60.0 && r < 70.0 && y < 40.0 && ClearOfBoneAndAir(head, hu, i, j, k);
                        depth = r < 35.0 ? VentricleDepthMm : 0.0;
                    }
                    if (!inside) continue;
                    flags[idx] = Inside;
                    depthOf[idx] = (float)depth;
                }
            }
        });
        // the local brain level per cell
        int ci = Math.Max(1, (int)Math.Round(BrainLevelCellMm / head.DxMm)), cj = Math.Max(1, (int)Math.Round(BrainLevelCellMm / head.DyMm)),
            ck = Math.Max(1, (int)Math.Round(BrainLevelCellMm / head.DzMm));
        int cx = (nx + ci - 1) / ci, cy = (ny + cj - 1) / cj, cz = (nz + ck - 1) / ck;
        var sum = new double[cx * cy * cz];
        var count = new int[cx * cy * cz];
        System.Threading.Tasks.Parallel.For(0, cz, c =>
        {
            for (int k = c * ck; k < Math.Min(nz, (c + 1) * ck); k++)
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        long idx = ((long)k * ny + j) * nx + i;
                        if (flags[idx] == 0 || hu[idx] < 20 || hu[idx] > 70) continue;
                        int cell = (c * cy + j / cj) * cx + i / ci;
                        sum[cell] += hu[idx];
                        count[cell]++;
                    }
        });
        var level = new float[cx * cy * cz];
        double gs = 0;
        long gn = 0;
        for (int c = 0; c < level.Length; c++) { gs += sum[c]; gn += count[c]; }
        double global = gn > 0 ? gs / gn : 35.0;
        int need = Math.Max(1, ci * cj * ck / 10);
        for (int c = 0; c < cz; c++)
            for (int b = 0; b < cy; b++)
                for (int a = 0; a < cx; a++)
                {
                    double s = 0;
                    int m = 0;
                    for (int dc = -1; dc <= 1; dc++)
                        for (int db = -1; db <= 1; db++)
                            for (int da = -1; da <= 1; da++)
                            {
                                int aa = a + da, bb = b + db, cc = c + dc;
                                if ((uint)aa >= (uint)cx || (uint)bb >= (uint)cy || (uint)cc >= (uint)cz) continue;
                                int cell = (cc * cy + bb) * cx + aa;
                                if (count[cell] < need) continue;
                                s += sum[cell];
                                m += count[cell];
                            }
                    level[(c * cy + b) * cx + a] = (float)(m > 0 ? s / m : global);
                }
        var map = new CsfMap(new byte[n], level, cx, cy, cz, ci, cj, ck);
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            double z = head.OriginMm.Z + k * head.DzMm - centre.Z;
            for (int j = 0; j < ny; j++)
            {
                double y = head.OriginMm.Y + j * head.DyMm - centre.Y;
                for (int i = 0; i < nx; i++)
                {
                    long idx = ((long)k * ny + j) * nx + i;
                    if (flags[idx] == 0 || hu[idx] <= CsfFloorHu || hu[idx] > map.Brain(i, j, k) - CsfContrastHu) continue;
                    double x = head.OriginMm.X + i * head.DxMm - centre.X, depth = depthOf[idx];
                    byte f = Inside | Core;
                    if (depth >= VentricleDepthMm && z >= -14.0)
                    {
                        if (Math.Abs(x) >= 4.0 || (y >= -20.0 && y <= 15.0 && z <= 8.0)) // off the interhemispheric fissure, but the third ventricle
                        {
                            f |= Deep;
                            if (y >= -75.0 && y <= 35.0 && z <= 30.0 && Math.Abs(x) <= (y > -25.0 ? 30.0 : 40.0)) f |= Central; // where the lateral ventricles lie, inside the Sylvian fissures
                        }
                        else if (y >= -25.0 && y <= 40.0 && z <= 25.0) f |= Rejoin; // the septal walls of the frontal horns and bodies
                    }
                    if (depth >= VentricleSeedDepthMm && Math.Abs(x) >= 5.0 && Math.Abs(x) <= 30.0 && Math.Abs(y) <= 45.0 && z >= -10.0 && z <= 30.0) f |= Seed;
                    flags[idx] = f;
                }
            }
        });
        byte[] labels = map.Labels;
        // ventricles: deep CSF pieces grown from the seeds through voxels whose six neighbours are CSF too (thin bridges to a fissure or
        // cistern break); keep those at least a quarter of the largest, then give back the eroded rim, the rest of the deep CSF in the centre of the head and the septal walls
        int plane = nx * ny;
        bool Interior(int idx)
        {
            if ((flags[idx] & (Core | Deep)) != (Core | Deep)) return false;
            int i = idx % nx, j = idx / nx % ny, k = idx / plane;
            if (i == 0 || j == 0 || k == 0 || i == nx - 1 || j == ny - 1 || k == nz - 1) return false;
            return (flags[idx - 1] & flags[idx + 1] & flags[idx - nx] & flags[idx + nx] & flags[idx - plane] & flags[idx + plane] & Core) != 0;
        }
        var comps = Components(flags, nx, ny, nz, Interior, idx => (flags[idx] & Seed) != 0);
        int largest = comps.Count == 0 ? 0 : comps.Max(c => c.Count);
        var frontier = new List<int>();
        foreach (List<int> c in comps)
            if (c.Count >= largest / 4) foreach (int idx in c) { labels[idx] = CsfSpaces.Ventricle; frontier.Add(idx); }
        for (int pass = 0; pass < 1000 && frontier.Count > 0; pass++)
        {
            byte allowed = pass < 2 ? (byte)(Deep | Rejoin) : (byte)(Central | Rejoin);
            var next = new List<int>();
            foreach (int idx in frontier)
            {
                int i = idx % nx, j = idx / nx % ny, k = idx / plane;
                void Grow(int m)
                {
                    if (labels[m] != CsfSpaces.None || (flags[m] & Core) == 0 || (flags[m] & allowed) == 0) return;
                    labels[m] = CsfSpaces.Ventricle;
                    next.Add(m);
                }
                if (i > 0) Grow(idx - 1);
                if (i < nx - 1) Grow(idx + 1);
                if (j > 0) Grow(idx - nx);
                if (j < ny - 1) Grow(idx + nx);
                if (k > 0) Grow(idx - plane);
                if (k < nz - 1) Grow(idx + plane);
            }
            frontier = next;
        }
        // subarachnoid: the rest of the CSF, without specks (pieces under ~0.03 mL)
        int speck = Math.Max(8, (int)Math.Ceiling(30.0 / (head.DxMm * head.DyMm * head.DzMm)));
        var rest = Components(flags, nx, ny, nz, idx => (flags[idx] & Core) != 0 && labels[idx] == CsfSpaces.None, idx => (flags[idx] & Core) != 0 && labels[idx] == CsfSpaces.None);
        foreach (List<int> c in rest)
            if (c.Count >= speck) foreach (int idx in c) labels[idx] = CsfSpaces.Subarachnoid;
        // the partial-volume rim: one voxel out into tissue that still holds some CSF
        var rim = new byte[n];
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    long idx = ((long)k * ny + j) * nx + i;
                    if (labels[idx] != CsfSpaces.None || flags[idx] == 0 || hu[idx] >= map.Brain(i, j, k) - 4.0) continue;
                    byte best = 0;
                    if (i > 0) best = Math.Max(best, labels[idx - 1]);
                    if (i < nx - 1) best = Math.Max(best, labels[idx + 1]);
                    if (j > 0) best = Math.Max(best, labels[idx - nx]);
                    if (j < ny - 1) best = Math.Max(best, labels[idx + nx]);
                    if (k > 0) best = Math.Max(best, labels[idx - (long)nx * ny]);
                    if (k < nz - 1) best = Math.Max(best, labels[idx + (long)nx * ny]);
                    rim[idx] = best;
                }
        });
        for (long idx = 0; idx < n; idx++) if (rim[idx] != 0) labels[idx] = rim[idx];
        return map;
    }

    /// <summary>Whether no bone (≥ 200 HU) or air (≤ −100 HU) lies within three voxels in-plane and one slice of voxel (i, j, k).</summary>
    private static bool ClearOfBoneAndAir(CtVoxelVolume head, short[] hu, int i, int j, int k)
    {
        for (int dk = -1; dk <= 1; dk++)
            for (int dj = -3; dj <= 3; dj++)
                for (int di = -3; di <= 3; di++)
                {
                    int a = i + di, b = j + dj, c = k + dk;
                    if ((uint)a >= (uint)head.Nx || (uint)b >= (uint)head.Ny || (uint)c >= (uint)head.Nz) return false;
                    short v = hu[((long)c * head.Ny + b) * head.Nx + a];
                    if (v >= 200 || v <= -100) return false;
                }
        return true;
    }

    /// <summary>The 6-connected pieces of voxels passing <paramref name="member"/> that contain a voxel passing <paramref name="seed"/>.</summary>
    private static List<List<int>> Components(byte[] flags, int nx, int ny, int nz, Func<int, bool> member, Func<int, bool> seed)
    {
        var seen = new bool[flags.Length];
        var result = new List<List<int>>();
        var stack = new Stack<int>();
        int plane = nx * ny;
        for (int s = 0; s < flags.Length; s++)
        {
            if (flags[s] == 0 || seen[s] || !seed(s) || !member(s)) continue;
            var comp = new List<int>();
            seen[s] = true;
            stack.Push(s);
            while (stack.Count > 0)
            {
                int idx = stack.Pop();
                comp.Add(idx);
                int i = idx % nx, j = idx / nx % ny, k = idx / plane;
                void Visit(int m)
                {
                    if (seen[m] || flags[m] == 0 || !member(m)) return;
                    seen[m] = true;
                    stack.Push(m);
                }
                if (i > 0) Visit(idx - 1);
                if (i < nx - 1) Visit(idx + 1);
                if (j > 0) Visit(idx - nx);
                if (j < ny - 1) Visit(idx + nx);
                if (k > 0) Visit(idx - plane);
                if (k < nz - 1) Visit(idx + plane);
            }
            result.Add(comp);
        }
        return result;
    }

    /// <summary>
    /// Paints one CSF-space bleed into <paramref name="hu"/> (no mass effect): blood replaces part of each CSF voxel's CSF (its CSF
    /// fraction from the partial-volume mix, so a sulcus's rim brightens less than its core). Subarachnoid (traumatic): the sulci within
    /// <see cref="ConvexityDepthMm"/> of the inner table on its side, fading out <see cref="SubarachnoidExtentDeg"/> from its centre.
    /// Subarachnoid, basal (aneurysmal pattern): the basal cisterns round the midbrain and both Sylvian fissures, the named side fuller.
    /// For both the thickness is the clot's layer: thin layers are diluted with CSF (blood fraction
    /// max(<see cref="SubarachnoidMinBloodFraction"/>, T / <see cref="SubarachnoidFullLayerMm"/>)). Intraventricular: whole blood
    /// layered in the ventricles up to a level <paramref name="bleed"/>'s thickness above their most dependent point (supine: the most
    /// posterior, −y), a fluid–blood level in the coronal plane (horizontal for the patient lying down). Adds the blood volume (mL) and,
    /// as the thickness, the layer depth reached (intraventricular) or the deepest sulcal blood below the table (subarachnoid).
    /// </summary>
    private static void PaintCsf(CtVoxelVolume head, short[] hu, IntracranialBleed bleed, Vec3 centre, float[] table, List<double> volumes, List<double> thick)
    {
        if (CsfBleedPaint(head, hu, bleed, centre, table) is not { } painted) { volumes.Add(0); thick.Add(0); return; }
        (float[] paint, float[] reference, double fraction) = painted;
        int nx = head.Nx, ny = head.Ny;
        double ml = 0, voxelMl = head.DxMm * head.DyMm * head.DzMm / 1000.0, sd = Texture(head, paint, bleed.Seed, out float[] tex), reach = 0;
        double yTop = double.NegativeInfinity, yBottom = double.PositiveInfinity;
        for (long idx = 0; idx < hu.Length; idx++)
        {
            float p = paint[idx];
            if (p <= 0) continue;
            double blood = bleed.BloodHu + (sd > 0 ? tex[idx] / sd * bleed.TextureSdHu : 0.0);
            hu[idx] = (short)Math.Round(hu[idx] + p * (blood - reference[idx]));
            ml += p * voxelMl;
            if (p < 0.5 * fraction) continue;
            int i = (int)(idx % nx), j = (int)(idx / nx % ny), k = (int)(idx / ((long)nx * ny));
            double x = head.OriginMm.X + i * head.DxMm - centre.X, y = head.OriginMm.Y + j * head.DyMm - centre.Y, z = head.OriginMm.Z + k * head.DzMm - centre.Z;
            if (bleed.Kind == BleedKind.Intraventricular) { yTop = Math.Max(yTop, y); yBottom = Math.Min(yBottom, y); continue; }
            double r = Math.Sqrt(x * x + y * y + z * z), el = Math.Asin(Math.Clamp(z / r, -1.0, 1.0)) * 180.0 / Math.PI;
            double rIn = TableAt(table, Math.Atan2(x, y), el);
            if (!double.IsNaN(rIn)) reach = Math.Max(reach, rIn - r);
        }
        volumes.Add(ml);
        thick.Add(bleed.Kind == BleedKind.Intraventricular ? (yTop >= yBottom ? yTop - yBottom + head.DyMm : 0) : reach);
    }

    /// <summary>
    /// Where <see cref="PaintCsf"/> puts a CSF-space bleed's blood: per voxel of <paramref name="head"/> (CT numbers <paramref name="hu"/>)
    /// the blood's share of the whole voxel (its CSF share × the bleed's weight there × its blood fraction), the CT number of the CSF it
    /// replaces, and the bleed's blood fraction; null for an intraventricular bleed in a head with no ventricles. The MR head takes its
    /// CSF bleeds from here too (D206).
    /// </summary>
    internal static (float[] Paint, float[] Reference, double Fraction)? CsfBleedPaint(CtVoxelVolume head, short[] hu, IntracranialBleed bleed, Vec3 centre, float[] table)
    {
        CsfMap map = CsfLabels(head, hu, centre, table);
        byte[] labels = map.Labels;
        int nx = head.Nx, ny = head.Ny, nz = head.Nz;
        double side = bleed.Side == BleedSide.Left ? 1.0 : -1.0;
        Vec3 dir = Direction(bleed);
        double extent = SubarachnoidExtentDeg * Math.PI / 180.0;
        double fraction = bleed.Kind == BleedKind.Intraventricular ? 1.0
            : Math.Clamp(bleed.ThicknessMm / SubarachnoidFullLayerMm, SubarachnoidMinBloodFraction, 1.0);
        double level = double.NaN;
        if (bleed.Kind == BleedKind.Intraventricular)
        {
            int minJ = int.MaxValue;
            for (long idx = 0; idx < labels.Length; idx++)
                if (labels[idx] == CsfSpaces.Ventricle) minJ = Math.Min(minJ, (int)(idx / nx % ny));
            if (minJ == int.MaxValue) return null;
            level = head.OriginMm.Y + minJ * head.DyMm - head.DyMm / 2 + bleed.ThicknessMm;
        }
        var paint = new float[hu.Length];
        var reference = new float[hu.Length];
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            double z = head.OriginMm.Z + k * head.DzMm - centre.Z;
            for (int j = 0; j < ny; j++)
            {
                double yAbs = head.OriginMm.Y + j * head.DyMm, y = yAbs - centre.Y;
                for (int i = 0; i < nx; i++)
                {
                    long idx = ((long)k * ny + j) * nx + i;
                    byte label = labels[idx];
                    if (label == CsfSpaces.None) continue;
                    double x = head.OriginMm.X + i * head.DxMm - centre.X, w;
                    switch (bleed.Kind)
                    {
                        case BleedKind.Intraventricular:
                            if (label != CsfSpaces.Ventricle) continue;
                            w = Math.Clamp((level - yAbs) / head.DyMm + 0.5, 0, 1);
                            break;
                        case BleedKind.Subarachnoid:
                        {
                            if (label != CsfSpaces.Subarachnoid || side * x < 1.0) continue;
                            double r = Math.Sqrt(x * x + y * y + z * z), alpha = Math.Acos(Math.Clamp((x * dir.X + y * dir.Y + z * dir.Z) / r, -1.0, 1.0));
                            double el = Math.Asin(Math.Clamp(z / r, -1.0, 1.0)) * 180.0 / Math.PI;
                            double rIn = TableAt(table, Math.Atan2(x, y), el);
                            if (double.IsNaN(rIn)) continue;
                            w = (1 - SmoothStep(0.6 * extent, extent, alpha)) * (1 - SmoothStep(0.6 * ConvexityDepthMm, ConvexityDepthMm, rIn - r));
                            break;
                        }
                        case BleedKind.SubarachnoidBasal:
                            if (label != CsfSpaces.Subarachnoid) continue;
                            w = BasalWeight(x * side, y, z);
                            break;
                        default:
                            continue;
                    }
                    if (w <= 0) continue;
                    double b = map.Brain(i, j, k), c = CsfMap.Reference(b);
                    double p = w * Math.Clamp((b - hu[idx]) / (b - c), 0, 1) * fraction;
                    if (p <= 0) continue;
                    paint[idx] = (float)p;
                    reference[idx] = (float)(c - Math.Clamp(b - NominalBrainHu, -5.0, 15.0)); // the blood keeps its contrast over the local brain
                }
            }
        });
        return (paint, reference, fraction);
    }

    /// <summary>
    /// Where an aneurysmal-pattern subarachnoid haemorrhage lies, 0–1, at (x towards the named side, y, z) from the head's centre (mm):
    /// the basal cisterns (suprasellar, ambient, prepontine: within ~30 mm of the midline, 15–55 mm below the centre) and the Sylvian
    /// fissures (25–60 mm lateral, from the cisterns forward and up), the other side's fissure half as full.
    /// </summary>
    private static double BasalWeight(double xs, double y, double z)
    {
        double ax = Math.Abs(xs);
        double cistern = (1 - SmoothStep(22.0, 32.0, ax)) * SmoothStep(-60.0, -50.0, z) * (1 - SmoothStep(-20.0, -10.0, z))
                         * SmoothStep(-45.0, -35.0, y) * (1 - SmoothStep(25.0, 35.0, y));
        double sylvian = SmoothStep(18.0, 26.0, ax) * (1 - SmoothStep(55.0, 65.0, ax)) * SmoothStep(-50.0, -40.0, z) * (1 - SmoothStep(0.0, 12.0, z))
                         * SmoothStep(-25.0, -15.0, y) * (1 - SmoothStep(35.0, 45.0, y)) * (xs > 0 ? 1.0 : 0.5);
        return Math.Max(cistern, sylvian);
    }

    /// <summary>
    /// Cuts <paramref name="fracture"/> into <paramref name="hu"/>: along a great circle through its centre on the vault (meandering by up
    /// to <see cref="FractureWobbleMm"/>), every bone voxel from just under the inner table out through the outer table within half the
    /// width of the line (blended over a voxel, tapering at the tips) is filled towards <see cref="FractureHu"/>. A depressed fragment
    /// (a hinged plate beside the line, as long as half the line and a third as wide) is sunk along the rays by up to the depression at
    /// the line, so its inner table steps in under the brain.
    /// </summary>
    private static void Fracture(CtVoxelVolume head, short[] hu, SkullFracture fracture, Vec3 centre, float[] table)
    {
        double sideSign = fracture.Side == BleedSide.Left ? 1.0 : -1.0;
        double az = fracture.AzimuthDeg * Math.PI / 180.0, el0 = fracture.ElevationDeg * Math.PI / 180.0;
        var d = new Vec3(sideSign * Math.Sin(az) * Math.Cos(el0), Math.Cos(az) * Math.Cos(el0), Math.Sin(el0));
        // tangent basis at d: "up" along the vault and "across" (front to back)
        Vec3 up = new Vec3(0, 0, 1) - d * d.Z;
        if (up.Length < 1e-3) up = new Vec3(0, 1, 0) - d * d.Y;
        up = up.Normalized();
        Vec3 across = d.Cross(up).Normalized();
        double o = fracture.OrientationDeg * Math.PI / 180.0;
        Vec3 t = (up * Math.Cos(o) + across * Math.Sin(o)).Normalized(), nrm = d.Cross(t).Normalized();
        double rRef = TableAt(table, Math.Atan2(d.X, d.Y), fracture.ElevationDeg);
        if (double.IsNaN(rRef)) rRef = 70.0;
        double half = fracture.LengthMm / 2, edge = Math.Max(head.DxMm, Math.Max(head.DyMm, head.DzMm));
        double fragLen = fracture.LengthMm / 4, fragWidth = fracture.LengthMm / 3, depress = fracture.DepressionMm;
        short[] src = depress > 0 ? (short[])hu.Clone() : hu;
        var source = depress > 0 ? new CtVoxelVolume(head.Key, head.Version, head.Nx, head.Ny, head.Nz, head.DxMm, head.DyMm, head.DzMm, head.OriginMm, head.SourceKv, src) : null;
        double reachDeg = (half + fragWidth + 10.0) / rRef;
        System.Threading.Tasks.Parallel.For(0, head.Nz, k =>
        {
            double z = head.OriginMm.Z + k * head.DzMm - centre.Z;
            for (int j = 0; j < head.Ny; j++)
            {
                double y = head.OriginMm.Y + j * head.DyMm - centre.Y;
                for (int i = 0; i < head.Nx; i++)
                {
                    double x = head.OriginMm.X + i * head.DxMm - centre.X, r = Math.Sqrt(x * x + y * y + z * z);
                    if (r < 30.0) continue;
                    var u = new Vec3(x / r, y / r, z / r);
                    double cd = u.Dot(d);
                    if (cd < Math.Cos(reachDeg)) continue;
                    double el = Math.Asin(Math.Clamp(u.Z, -1.0, 1.0)) * 180.0 / Math.PI;
                    double rIn = TableAt(table, Math.Atan2(x, y), el);
                    if (double.IsNaN(rIn) || r < rIn - depress - 2.0 || r > rIn + 20.0) continue;
                    long idx = ((long)k * head.Ny + j) * head.Nx + i;
                    double along = Math.Atan2(u.Dot(t), cd) * rRef; // mm along the line from its centre
                    double off = Math.Asin(Math.Clamp(u.Dot(nrm), -1.0, 1.0)) * r; // mm across the line, at this radius
                    double wobble = FractureWobbleMm * ValueNoise(along / 6.0, 0.5, 0.5, fracture.Seed);
                    double across0 = off - wobble;
                    double v = hu[idx];
                    // the depressed fragment: on the +normal side, |along| < fragLen, 0 < across < fragWidth; sunk by depress·(1 − across/fragWidth)
                    if (source is not null && across0 > 0 && across0 < fragWidth && Math.Abs(along) < fragLen)
                    {
                        double sink = depress * (1 - across0 / fragWidth) * (1 - Math.Pow(along / fragLen, 2));
                        if (sink > 0.05)
                        {
                            double rs = r + sink, moved = source.Sample(new Vec3(centre.X + u.X * rs, centre.Y + u.Y * rs, centre.Z + u.Z * rs));
                            if (moved >= 150.0) v = moved; // the plate's bone moves in, over the brain under it
                            else if (v >= 150.0) v = FractureHu; // where the plate was: clot and scalp fill in
                        }
                    }
                    double taper = Math.Abs(along) >= half ? 0 : Math.Sqrt(1 - Math.Pow(along / half, 4));
                    double w = fracture.WidthMm * taper / 2;
                    double f = w <= 0 ? 0 : Math.Clamp((w - Math.Abs(across0)) / edge + 0.5, 0, 1) * Math.Min(1, 2 * w / edge + 0.25);
                    if (f > 0 && v > FractureHu + 35.0 && r > rIn - 1.0 - (across0 > 0 ? depress : 0)) v += f * (FractureHu - v);
                    hu[idx] = (short)Math.Round(v);
                }
            }
        });
    }
}
