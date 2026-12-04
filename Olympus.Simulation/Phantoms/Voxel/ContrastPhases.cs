using System.Runtime.CompilerServices;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>
/// Contrast as a modelled quantity on a labelled voxel body (D217). <see cref="Decompose"/> splits every voxel's CT number into tissue and
/// iodine: in a voxel of an enhancing class (<see cref="Rows"/>) the iodine's share of the CT number is HU − unenhanced HU, clamped to 0 and
/// to the class's own 99.5th percentile, and its concentration c = that share / (k · <see cref="ContrastEnhancementRow.IodineReading"/>)
/// mg/mL, with k = HU per mg/mL at the source kV under the voxel anchors' spectrum (<see cref="VoxelIodine.HuPerMgPerMl"/>) and the reading
/// the fraction of k the simulated body actually reads (its iodine hardens the beam); a voxel's partial volume with unenhanced tissue
/// therefore carries proportionally less iodine. The rest of the CT number is tissue, projected as water and bone as before. <see cref="At"/>
/// scales each class's iodine to a phase (none, the table's arterial or delayed scale, or as acquired for portal venous) and returns the
/// volume's CT numbers on the reference beam (tissue + k·c: what <see cref="Physics.Ct.VoxelProjector"/> reads them as) and the iodine
/// itself; simulated at the source kV, the portal-venous phantom gives back the source's own CT numbers.
/// <para><b>Approximations.</b> Labels are 1.5 mm and nearest-neighbour: every enhancing class is grown by one label voxel into unlabelled
/// space, so a vessel's partial-volume edge (fat + blood) is decomposed with the vessel's unenhanced value (fat-side voxels read below it
/// and carry no iodine, so edges stay soft and vessels can come out up to half a voxel narrower at a brighter phase). Noise in an enhanced
/// organ is iodine (its unenhanced image is flat apart from voxels darker than the unenhanced value). Kidney cortex and medulla, arciform
/// spleen, hepatic arterial vs portal branches, excretion into the collecting system and muscle enhancement are not modelled.</para>
/// Deterministic; the last results are cached per (volume, labels, phase, anchor hardening).
/// </summary>
public static partial class ContrastPhases
{
    /// <summary>The method and its version: bump it whenever a decomposition or phase changes.</summary>
    public const string KeyText = "contrast-phases@1";

    private const byte None = 0;
    private const int HistMin = -1024, HistMax = 4000;
    private const double CapPercentile = 0.995, MaxScale = 3.0, MinAbsoluteEnhancementHu = 20.0;

    /// <summary>The source's iodine (mg/mL per voxel), decomposed from its CT numbers and labels; k from <paramref name="anchorHardeningWaterMm"/>.</summary>
    public static IodineMap Decompose(CtVoxelVolume volume, BodyLabels labels, double anchorHardeningWaterMm) =>
        Build(volume, labels, ContrastPhase.PortalVenous, anchorHardeningWaterMm).Iodine;

    /// <summary>
    /// <paramref name="volume"/> (a portal-venous source, e.g. RATIC 12358's body) at <paramref name="phase"/>, with
    /// <paramref name="anchorHardeningWaterMm"/> the water path of the anchors it will be simulated with (175 mm for the body, D208). Every
    /// phase is a new volume (even portal venous: its iodine's CT numbers are restated on the reference beam). Paint injuries into the
    /// source first: their CT numbers are then decomposed with the organ they sit in.
    /// </summary>
    public static ContrastPhantom At(CtVoxelVolume volume, BodyLabels labels, ContrastPhase phase, double anchorHardeningWaterMm) =>
        At(volume, [], labels, phase, anchorHardeningWaterMm);

    /// <summary>
    /// <paramref name="painted"/> (a portal-venous source with injuries painted in) at <paramref name="phase"/> (D219): as
    /// <see cref="At(CtVoxelVolume, BodyLabels, ContrastPhase, double)"/>, so painted blood decomposes with the organ it sits in (blood is
    /// below every organ's unenhanced CT number, so it carries no iodine but a partial-volume edge keeps the organ's share), except the
    /// contrast blush (<see cref="PaintedBody.Blush"/>), whose iodine is the extravasated contrast's rather than the organ's: none at the
    /// non-contrast phase (blood, <see cref="BodyLesions.HaematomaHu"/>), as painted at the arterial and portal-venous phases, and pooled at
    /// the delayed phase (<see cref="DelayedPoolShare"/> of it over the blush grown by <see cref="BodyLesions.BlushPoolGrowth"/>).
    /// </summary>
    public static ContrastPhantom At(PaintedBody painted, BodyLabels labels, ContrastPhase phase, double anchorHardeningWaterMm)
    {
        ArgumentNullException.ThrowIfNull(painted);
        return At(painted.Volume, painted.Blush, labels, phase, anchorHardeningWaterMm);
    }

    private static ContrastPhantom At(CtVoxelVolume volume, IReadOnlyList<BlushVoxel> blush, BodyLabels labels, ContrastPhase phase,
        double anchorHardeningWaterMm)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(labels);
        string key = FormattableString.Invariant($"{volume.KeyAtVersion}:{volume.ContentHash}|{LabelsHash(labels)}|{phase}|{anchorHardeningWaterMm:R}|{KeyText}")
            + (blush.Count == 0 ? "" : "|blush:" + BlushHash(blush));
        lock (Recent)
        {
            foreach ((string k, ContrastPhantom p) in Recent)
                if (k == key) return p;
        }
        ContrastPhantom result = Build(volume, labels, phase, anchorHardeningWaterMm, blush);
        lock (Recent)
        {
            Recent.Insert(0, (key, result));
            while (Recent.Count > CachedPhantoms) Recent.RemoveAt(Recent.Count - 1);
        }
        return result;
    }

    /// <summary>How many phase phantoms stay cached (each holds a volume's worth of CT numbers and iodine).</summary>
    public const int CachedPhantoms = 2;

    private static readonly List<(string Key, ContrastPhantom Phantom)> Recent = [];
    private static readonly ConditionalWeakTable<BodyLabels, string> LabelHashes = new();

    private static string LabelsHash(BodyLabels labels) => LabelHashes.GetValue(labels, l =>
    {
        using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        sha.AppendData(System.Text.Encoding.UTF8.GetBytes(FormattableString.Invariant($"{l.Nx},{l.Ny},{l.Nz};{l.DxMm:R},{l.DyMm:R},{l.DzMm:R};")));
        foreach (var c in l.Classes.OrderBy(c => c.Key)) sha.AppendData(System.Text.Encoding.UTF8.GetBytes(FormattableString.Invariant($"{c.Key}={c.Value};")));
        sha.AppendData(l.Ids);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    });

    /// <summary>The scale of each row's iodine at <paramref name="phase"/> (index = row id − 1; the last entry is <see cref="OtherVessels"/>).</summary>
    public static double[] Scales(ContrastPhase phase, IReadOnlyList<double> sourceEnhancementHu)
    {
        ArgumentNullException.ThrowIfNull(sourceEnhancementHu);
        var s = new double[Rows.Count + 1];
        for (int r = 0; r < Rows.Count; r++)
        {
            ContrastEnhancementRow row = Rows[r];
            double target = phase == ContrastPhase.Arterial ? row.Arterial : row.Delayed;
            s[r] = phase switch
            {
                ContrastPhase.NonContrast => 0.0,
                ContrastPhase.PortalVenous => 1.0,
                _ when !row.Absolute => target,
                _ => sourceEnhancementHu[r] >= MinAbsoluteEnhancementHu ? Math.Min(MaxScale, target / sourceEnhancementHu[r]) : 1.0,
            };
        }
        for (int r = 0; r < Rows.Count; r++)
            if (Rows[r].ScaleAs is { } other) s[r] = s[Rows.IndexOf(x => x.Name == other)];
        s[Rows.Count] = phase switch
        {
            ContrastPhase.NonContrast => 0.0,
            ContrastPhase.PortalVenous => 1.0,
            _ => (s[Rows.IndexOf(r => r.Name == "arteries")] + s[Rows.IndexOf(r => r.Name == "portal venous system")]) / 2.0,
        };
        return s;
    }

    private static int IndexOf(this IReadOnlyList<ContrastEnhancementRow> rows, Func<ContrastEnhancementRow, bool> match)
    {
        for (int i = 0; i < rows.Count; i++) if (match(rows[i])) return i;
        throw new InvalidOperationException("The phase table lacks a row.");
    }

    /// <summary>Per enhancing row: its median source CT number and its enhancement over unenhanced (HU), measured on the labels' core voxels.</summary>
    public static IReadOnlyList<(string Row, double MedianHu, double EnhancementHu)> SourceEnhancement(CtVoxelVolume volume, BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(labels);
        (byte[] core, _) = RowGrids(labels);
        (double[] median, _) = Percentiles(volume, labels, core);
        return [.. Rows.Select((r, i) => (r.Name, median[i], median[i] - r.UnenhancedHu))];
    }

    private static ContrastPhantom Build(CtVoxelVolume volume, BodyLabels labels, ContrastPhase phase, double anchorHardeningWaterMm,
        IReadOnlyList<BlushVoxel>? blush = null)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(labels);
        double k = VoxelIodine.HuPerMgPerMl(volume.SourceKv, anchorHardeningWaterMm);
        (byte[] core, byte[] grown) = RowGrids(labels);
        byte[]? dark = DarkVessels(volume, labels);   // D231: vessels with no source iodine (none in a portal-venous source)
        (double[] median, double[] cap) = Percentiles(volume, labels, core, dark);
        int n = Rows.Count;
        var refHu = new double[n + 1];
        var capHu = new double[n + 1];
        var reading = new double[n + 1];
        for (int r = 0; r < n; r++)
        {
            refHu[r] = Rows[r].UnenhancedHu;
            capHu[r] = Math.Max(0.0, cap[r] - refHu[r]);
            reading[r] = Rows[r].IodineReading;
        }
        int arteries = Rows.IndexOf(r => r.Name == "arteries");
        refHu[n] = OtherVessels.UnenhancedHu;
        capHu[n] = capHu[arteries];
        reading[n] = OtherVessels.IodineReading;
        double[] scale = Scales(phase, [.. median.Select((m, r) => m - refHu[r])]);
        var darkTarget = new double[n];
        for (int r = 0; r < n; r++) darkTarget[r] = DarkTargetHu(Rows[r], phase, median[r] - refHu[r]);
        bool keep = phase == ContrastPhase.PortalVenous && reading.All(f => f == 1.0) && (blush is null || blush.Count == 0) && dark is null;

        int[] ia = AxisMap(volume.Nx, volume.DxMm, labels.DxMm), jb = AxisMap(volume.Ny, volume.DyMm, labels.DyMm), kc = AxisMap(volume.Nz, volume.DzMm, labels.DzMm);
        short[] src = volume.Hu;
        short[] hu = keep ? src : new short[src.Length];
        var steps = new ushort[src.Length];
        Parallel.For(0, volume.Nz, kz =>
        {
            for (int j = 0; j < volume.Ny; j++)
            {
                long o = ((long)kz * volume.Ny + j) * volume.Nx;
                for (int i = 0; i < volume.Nx; i++)
                {
                    short h = src[o + i];
                    byte row = Row(grown, labels, ia[i], jb[j], kc[kz]);
                    double c = 0.0;
                    if (dark is not null && Row(dark, labels, ia[i], jb[j], kc[kz]) != None && Row(core, labels, ia[i], jb[j], kc[kz]) is var own and not None)
                    {
                        // D231: a vessel the source shows without iodine: its CT number is all tissue, and the phase's enhancement is added
                        // over the share of the voxel that is blood
                        int r = own - 1;
                        c = BloodShare(h, refHu[r]) * darkTarget[r] / (k * reading[r]);
                        hu[o + i] = (short)Math.Clamp(Math.Round(h + k * c), short.MinValue, short.MaxValue);
                    }
                    else if (row != None)
                    {
                        int r = row - 1;
                        // the source's iodine, in HU as the simulated body reads it, and as mg/mL
                        double iodineHu = Math.Clamp(h - refHu[r], 0.0, capHu[r]);
                        if (r == n) iodineHu *= Ramp(h);
                        c = iodineHu / (k * reading[r]);
                        if (!keep)
                        {
                            double cs = c * scale[r];
                            hu[o + i] = (short)Math.Clamp(Math.Round(h - iodineHu + k * cs), short.MinValue, short.MaxValue);
                            c = cs;
                        }
                    }
                    else if (!keep) hu[o + i] = h;
                    steps[o + i] = (ushort)Math.Clamp(Math.Round(c / IodineMap.StepMgPerMl), 0, ushort.MaxValue);
                }
            }
        });
        if (blush is { Count: > 0 })
        {
            // D219: a blush voxel is the part under the blush (decomposed with its own row, as above) plus the blush: blood
            // (HaematomaHu) and the extravasated contrast's iodine, which follows the phase, not the organ (BlushScales).
            (double coreScale, double poolScale) = BlushScales(phase);
            double blushReading = Rows[Rows.IndexOf(r => r.Name == "liver")].IodineReading;
            long plane = (long)volume.Nx * volume.Ny;
            foreach (BlushVoxel b in blush)
            {
                if (b.Index < 0 || b.Index >= src.LongLength || src[b.Index] != b.PaintedHu) continue;   // painted over later: decomposed as it is
                int kz = (int)(b.Index / plane), j = (int)(b.Index % plane / volume.Nx), i = (int)(b.Index % volume.Nx);
                byte row = Row(grown, labels, ia[i], jb[j], kc[kz]);
                double under = b.UnderHu, tissue = under, c = 0.0;
                if (row != None)
                {
                    int r = row - 1;
                    double iodineHu = Math.Clamp(under - refHu[r], 0.0, capHu[r]);
                    if (r == n) iodineHu *= Ramp(under);
                    tissue = under - iodineHu;
                    c = iodineHu / (k * reading[r]) * scale[r];
                }
                double f = b.Core, g = Math.Max(0.0, b.Pooled - b.Core);
                double blushIodine = Math.Max(0.0, b.BlushHu - BodyLesions.HaematomaHu) / (k * blushReading);
                tissue = (1 - f) * tissue + f * BodyLesions.HaematomaHu;
                c = (1 - f) * c + (f * coreScale + g * poolScale) * blushIodine;
                hu[b.Index] = (short)Math.Clamp(Math.Round(tissue + k * c), short.MinValue, short.MaxValue);
                steps[b.Index] = (ushort)Math.Clamp(Math.Round(c / IodineMap.StepMgPerMl), 0, ushort.MaxValue);
            }
        }
        var phased = keep ? volume : new CtVoxelVolume(volume.Key, volume.Version, volume.Nx, volume.Ny, volume.Nz, volume.DxMm, volume.DyMm,
            volume.DzMm, volume.OriginMm, volume.SourceKv, hu);
        return new ContrastPhantom(phase, phased, new IodineMap(volume.Nx, volume.Ny, volume.Nz, k, steps));
    }

    private static double Ramp(double hu)
    {
        double t = Math.Clamp((hu - OtherVesselsFromHu) / (OtherVesselsFullHu - OtherVesselsFromHu), 0.0, 1.0);
        return t * t * (3 - 2 * t);
    }

    private static byte Row(byte[] grid, BodyLabels labels, int a, int b, int c) =>
        (uint)a < (uint)labels.Nx && (uint)b < (uint)labels.Ny && (uint)c < (uint)labels.Nz ? grid[((long)c * labels.Ny + b) * labels.Nx + a] : None;

    /// <summary>Body index → label index along one axis (nearest label voxel centre, as <see cref="BodyLabels.AtBodyVoxel"/>).</summary>
    private static int[] AxisMap(int n, double bodyMm, double labelMm) => [.. Enumerable.Range(0, n).Select(i => (int)Math.Round(i * bodyMm / labelMm))];

    /// <summary>
    /// Row ids (1-based; 0 none) per label voxel: the core (each class's own voxels) and the grown grid (enhancing rows grown one label voxel
    /// into unlabelled space, then remaining unlabelled voxels away from bone as <see cref="OtherVessels"/>).
    /// </summary>
    private static (byte[] Core, byte[] Grown) RowGrids(BodyLabels labels)
    {
        var rowOfClass = new byte[256];
        var bone = new bool[256];
        foreach ((int id, string name) in labels.Classes)
        {
            if (id is < 1 or > 255) continue;
            for (int r = 0; r < Rows.Count; r++)
                if (Rows[r].Classes.Any(c => c.EndsWith('*') ? name.StartsWith(c[..^1], StringComparison.OrdinalIgnoreCase)
                        : name.Equals(c, StringComparison.OrdinalIgnoreCase)))
                    rowOfClass[id] = (byte)(r + 1);
            bone[id] = BoneClasses.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        }
        int nx = labels.Nx, ny = labels.Ny, nz = labels.Nz;
        byte[] ids = labels.Ids;
        var core = new byte[ids.Length];
        for (long i = 0; i < ids.LongLength; i++) core[i] = rowOfClass[ids[i]];
        var grown = (byte[])core.Clone();
        byte other = (byte)(Rows.Count + 1);
        Parallel.For(0, nz, c =>
        {
            for (int b = 0; b < ny; b++)
                for (int a = 0; a < nx; a++)
                {
                    long o = ((long)c * ny + b) * nx + a;
                    if (ids[o] != 0) continue;   // labelled: its own row (or none)
                    byte best = None;
                    bool nearBone = false;
                    for (int dc = -BoneMarginLabelVoxels; dc <= BoneMarginLabelVoxels && !nearBone; dc++)
                        for (int db = -BoneMarginLabelVoxels; db <= BoneMarginLabelVoxels && !nearBone; db++)
                            for (int da = -BoneMarginLabelVoxels; da <= BoneMarginLabelVoxels; da++)
                            {
                                int x = a + da, y = b + db, z = c + dc;
                                if ((uint)x >= (uint)nx || (uint)y >= (uint)ny || (uint)z >= (uint)nz) continue;
                                long q = ((long)z * ny + y) * nx + x;
                                if (bone[ids[q]]) { nearBone = true; break; }
                                if (Math.Abs(da) <= 1 && Math.Abs(db) <= 1 && Math.Abs(dc) <= 1 && core[q] != None && (best == None || core[q] < best))
                                    best = core[q];
                            }
                    grown[o] = best != None ? best : nearBone ? None : other;
                }
        });
        return (core, grown);
    }

    /// <summary>Fewest interior voxels a row needs before its statistics come from the interior rather than the whole class.</summary>
    private const long MinInteriorVoxels = 1000;

    /// <summary>
    /// Per row: the median and the <see cref="CapPercentile"/> CT number (exact, from a 1 HU histogram) of the class's interior voxels (label
    /// voxels whose six neighbours are the same row, so partial-volume edges do not pull a vessel's median down), or of all its voxels when
    /// the interior is smaller than <see cref="MinInteriorVoxels"/>.
    /// </summary>
    private static (double[] Median, double[] Cap) Percentiles(CtVoxelVolume volume, BodyLabels labels, byte[] core, byte[]? dark = null)
    {
        if (dark is not null)   // D231: the rows' own enhancement is measured without their dark (no-iodine) vessels
        {
            core = (byte[])core.Clone();
            for (long o = 0; o < core.LongLength; o++) if (dark[o] != None) core[o] = None;
        }
        int n = Rows.Count, bins = HistMax - HistMin + 1;
        byte[] interior = Interior(core, labels);
        int[] ia = AxisMap(volume.Nx, volume.DxMm, labels.DxMm), jb = AxisMap(volume.Ny, volume.DyMm, labels.DyMm), kc = AxisMap(volume.Nz, volume.DzMm, labels.DzMm);
        var total = new long[2 * n * bins];   // [0, n·bins): interior; then the whole class
        Parallel.For(0, volume.Nz, () => new long[2 * n * bins], (kz, _, h) =>
        {
            for (int j = 0; j < volume.Ny; j++)
            {
                long o = ((long)kz * volume.Ny + j) * volume.Nx;
                for (int i = 0; i < volume.Nx; i++)
                {
                    byte row = Row(core, labels, ia[i], jb[j], kc[kz]);
                    if (row == None) continue;
                    int bin = Math.Clamp(volume.Hu[o + i] - HistMin, 0, bins - 1);
                    h[(n + row - 1) * bins + bin]++;
                    if (Row(interior, labels, ia[i], jb[j], kc[kz]) != None) h[(row - 1) * bins + bin]++;
                }
            }
            return h;
        }, h => { lock (total) for (int i = 0; i < total.Length; i++) total[i] += h[i]; });
        var median = new double[n];
        var cap = new double[n];
        for (int r = 0; r < n; r++)
        {
            long inner = 0, all = 0;
            for (int b = 0; b < bins; b++) { inner += total[r * bins + b]; all += total[(n + r) * bins + b]; }
            (int offset, long count) = inner >= MinInteriorVoxels ? (r * bins, inner) : ((n + r) * bins, all);
            median[r] = count == 0 ? Rows[r].UnenhancedHu : Quantile(total, offset, bins, count, 0.5);
            cap[r] = count == 0 ? Rows[r].UnenhancedHu : Quantile(total, offset, bins, count, CapPercentile);
        }
        return (median, cap);
    }

    /// <summary>The core row grid with every voxel whose six neighbours are not all its own row cleared.</summary>
    private static byte[] Interior(byte[] core, BodyLabels labels)
    {
        int nx = labels.Nx, ny = labels.Ny, nz = labels.Nz;
        var inner = new byte[core.Length];
        Parallel.For(0, nz, c =>
        {
            for (int b = 0; b < ny; b++)
                for (int a = 0; a < nx; a++)
                {
                    long o = ((long)c * ny + b) * nx + a;
                    byte r = core[o];
                    if (r == None) continue;
                    if (Row(core, labels, a - 1, b, c) == r && Row(core, labels, a + 1, b, c) == r && Row(core, labels, a, b - 1, c) == r
                        && Row(core, labels, a, b + 1, c) == r && Row(core, labels, a, b, c - 1) == r && Row(core, labels, a, b, c + 1) == r)
                        inner[o] = r;
                }
        });
        return inner;
    }

    private static double Quantile(long[] hist, int offset, int bins, long count, double q)
    {
        long target = (long)Math.Ceiling(q * count), seen = 0;
        for (int b = 0; b < bins; b++)
        {
            seen += hist[offset + b];
            if (seen >= target) return b + HistMin;
        }
        return HistMax;
    }
}
