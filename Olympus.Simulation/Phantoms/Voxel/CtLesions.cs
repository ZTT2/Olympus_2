using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>The kinds of bleed <see cref="CtLesions"/> paints into a voxel head.</summary>
public enum BleedKind
{
    /// <summary>Acute subdural haematoma: a crescent over the convexity under the inner table, stopped by the falx.</summary>
    AcuteSubdural,

    /// <summary>Epidural haematoma: a lens against the inner table, thickest at its centre, short in extent.</summary>
    Epidural,
}

/// <summary>The patient's side of a lesion (left is +x in the phantom frame: display right, head-first supine).</summary>
public enum BleedSide { Left, Right }

/// <summary>
/// One intracranial bleed for <see cref="CtLesions.Paint"/>: its kind and side, its greatest thickness under the inner table (mm), where
/// on the vault it is centred (azimuth from anterior towards the side, degrees: 0 frontal, 90 lateral, 180 occipital; elevation
/// above the axial plane through the head's centre, degrees), the blood's mean CT number (HU; acute blood) and the SD of its texture
/// at the voxel scale (HU), and the texture's seed.
/// </summary>
public sealed record IntracranialBleed(BleedKind Kind, BleedSide Side, double ThicknessMm, double AzimuthDeg = 90.0, double ElevationDeg = 25.0,
    double BloodHu = CtLesions.AcuteBloodHu, double TextureSdHu = CtLesions.BloodTextureSdHu, int Seed = 1)
{
    /// <summary>Half-width of the bleed's extent over the vault (angle from its centre where its thickness reaches zero), degrees.</summary>
    public double ExtentDeg => Kind == BleedKind.AcuteSubdural ? CtLesions.SubduralExtentDeg : CtLesions.EpiduralExtentDeg;
}

/// <summary>What <see cref="CtLesions.Paint"/> did: the painted volume and each bleed's volume (mL) and measured greatest thickness (mm).</summary>
public sealed record PaintedHead(CtVoxelVolume Volume, IReadOnlyList<double> VolumesMl, IReadOnlyList<double> MaxThicknessMm);

/// <summary>
/// Paints bleeds into a voxel head's CT numbers before it is simulated (pathology plan, goal 2), so the projector gives them real partial
/// volume, beam hardening, noise and blur. The inner table is found by rays from the head's centre (the vault is star-shaped from there):
/// a voxel is blood when it lies within the bleed's thickness profile below the inner table along its ray. Subdural: a wide crescent
/// (thickness T·√(1 − (α/A)⁴), A = <see cref="SubduralExtentDeg"/>), stopped at the falx (the midline plane) and above the tentorium;
/// epidural: a lens (T·(1 − (α/A)²), A = <see cref="EpiduralExtentDeg"/>). Edges are blended over one voxel (partial volume); the blood
/// carries a correlated texture (value noise on a lattice of <see cref="TextureLatticeMm"/>). Appearance from CQ500's unanimous acute
/// subdural and epidural cases (BHX boxes): median 57–73 HU, interquartile range about 10 HU at 5 mm. No mass effect yet.
/// </summary>
public static class CtLesions
{
    /// <summary>Mean CT number of acute clotted blood, HU (CQ500 acute subdurals and epidurals: medians 57–73).</summary>
    public const double AcuteBloodHu = 65.0;

    /// <summary>SD of the blood's slow texture (clot heterogeneity), HU: with the simulated noise it gives CQ500's ~10 HU interquartile range at 5 mm; acute clot is near uniform at the millimetre scale.</summary>
    public const double BloodTextureSdHu = 4.0;

    /// <summary>Lattice spacing of the blood texture, mm.</summary>
    public const double TextureLatticeMm = 4.0;

    public const double SubduralExtentDeg = 70.0, EpiduralExtentDeg = 32.0;

    /// <summary>CT number above which a voxel is the skull's bone, HU.</summary>
    public const short BoneHu = 300;

    /// <summary>Thickest bone run that is not the skull (a calcified falx or pineal), mm: a ray needs more bone than this.</summary>
    public const double MinTableMm = 1.5;

    private const double RayStartMm = 35.0, RayEndMm = 120.0, RayStepMm = 0.25;
    private const int AzimuthSteps = 360, ElevationSteps = 121; // 1° grid, elevation −30° … +90°
    private const double ElevationMinDeg = -30.0;

    /// <summary>Paints <paramref name="bleeds"/> into a copy of <paramref name="head"/> (same key and version; its content hash changes).</summary>
    public static PaintedHead Paint(CtVoxelVolume head, IReadOnlyList<IntracranialBleed> bleeds)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(bleeds);
        var hu = (short[])head.Hu.Clone();
        var volumes = new List<double>();
        var thick = new List<double>();
        if (bleeds.Count == 0) return new PaintedHead(head, volumes, thick);
        Vec3 centre = HeadCentre(head);
        float[] table = InnerTable(head, centre);
        double voxelMl = head.DxMm * head.DyMm * head.DzMm / 1000.0, edge = Math.Max(head.DxMm, Math.Max(head.DyMm, head.DzMm));
        foreach (IntracranialBleed bleed in bleeds)
        {
            if (!(bleed.ThicknessMm > 0)) throw new ArgumentOutOfRangeException(nameof(bleeds), bleed.ThicknessMm, "A bleed needs a positive thickness (mm).");
            double side = bleed.Side == BleedSide.Left ? 1.0 : -1.0;
            double az = bleed.AzimuthDeg * Math.PI / 180.0, el = bleed.ElevationDeg * Math.PI / 180.0;
            var dir = new Vec3(side * Math.Sin(az) * Math.Cos(el), Math.Cos(az) * Math.Cos(el), Math.Sin(el));
            double extent = bleed.ExtentDeg * Math.PI / 180.0, t0 = bleed.ThicknessMm;
            var paint = new float[hu.Length]; // blood fraction per voxel
            System.Threading.Tasks.Parallel.For(0, head.Nz, k =>
            {
                double z = head.OriginMm.Z + k * head.DzMm - centre.Z;
                for (int j = 0; j < head.Ny; j++)
                {
                    double y = head.OriginMm.Y + j * head.DyMm - centre.Y;
                    for (int i = 0; i < head.Nx; i++)
                    {
                        double x = head.OriginMm.X + i * head.DxMm - centre.X;
                        if (side * x < 1.0) continue; // the falx: the bleed stays on its side of the midline
                        double r = Math.Sqrt(x * x + y * y + z * z);
                        if (r < RayStartMm) continue;
                        double cosA = (x * dir.X + y * dir.Y + z * dir.Z) / r;
                        double alpha = Math.Acos(Math.Clamp(cosA, -1.0, 1.0));
                        if (alpha >= extent) continue;
                        double elevation = Math.Asin(Math.Clamp(z / r, -1.0, 1.0)) * 180.0 / Math.PI;
                        double rIn = TableAt(table, Math.Atan2(x, y), elevation);
                        if (double.IsNaN(rIn) || r > rIn + edge) continue;
                        double u = alpha / extent;
                        double t = bleed.Kind == BleedKind.AcuteSubdural ? t0 * Math.Sqrt(1 - u * u * u * u) : t0 * (1 - u * u);
                        t *= SmoothStep(-12.0, 2.0, elevation); // above the tentorium and skull base
                        if (t <= 0) continue;
                        double inner = Math.Clamp((r - (rIn - t)) / edge + 0.5, 0, 1), outer = Math.Clamp((rIn - r) / edge + 0.5, 0, 1);
                        long idx = ((long)k * head.Ny + j) * head.Nx + i;
                        if (hu[idx] >= BoneHu) continue;
                        paint[idx] = (float)(inner * outer);
                    }
                }
            });
            // Blend in the blood with its texture; measure the volume and the greatest radial thickness actually painted.
            double ml = 0, sd = Texture(head, paint, bleed.Seed, out float[] tex);
            for (long idx = 0; idx < hu.Length; idx++)
            {
                float f = paint[idx];
                if (f <= 0) continue;
                double blood = bleed.BloodHu + (sd > 0 ? tex[idx] / sd * bleed.TextureSdHu : 0.0);
                hu[idx] = (short)Math.Round((1 - f) * hu[idx] + f * blood);
                ml += f * voxelMl;
            }
            volumes.Add(ml);
            thick.Add(MeasureThickness(head, paint, centre, dir));
        }
        var painted = new CtVoxelVolume(head.Key, head.Version, head.Nx, head.Ny, head.Nz, head.DxMm, head.DyMm, head.DzMm, head.OriginMm, head.SourceKv, hu);
        return new PaintedHead(painted, volumes, thick);
    }

    /// <summary>The head's centre: x and y from the skull ring 65 mm below the top of the skull, z there.</summary>
    internal static Vec3 HeadCentre(CtVoxelVolume head)
    {
        int top = -1;
        for (int k = head.Nz - 1; k >= 0 && top < 0; k--)
        {
            int count = 0;
            for (long idx = (long)k * head.Nx * head.Ny, end = idx + (long)head.Nx * head.Ny; idx < end; idx++)
                if (head.Hu[idx] >= BoneHu && ++count > 200) { top = k; break; }
        }
        if (top < 0) throw new InvalidOperationException("The volume has no skull.");
        int kc = Math.Max(0, top - (int)Math.Round(65.0 / head.DzMm));
        double sx = 0, sy = 0;
        long n = 0;
        for (int j = 0; j < head.Ny; j++)
            for (int i = 0; i < head.Nx; i++)
                if (head.At(i, j, kc) >= BoneHu) { sx += i; sy += j; n++; }
        if (n == 0) throw new InvalidOperationException("No skull ring at the head's centre.");
        return new Vec3(head.OriginMm.X + sx / n * head.DxMm, head.OriginMm.Y + sy / n * head.DyMm, head.OriginMm.Z + kc * head.DzMm);
    }

    /// <summary>The inner-table radius from <paramref name="centre"/> per 1° of azimuth (atan2(x, y)) and elevation; NaN where none is found.</summary>
    internal static float[] InnerTable(CtVoxelVolume head, Vec3 centre)
    {
        var table = new float[AzimuthSteps * ElevationSteps];
        int need = (int)Math.Ceiling(MinTableMm / RayStepMm);
        System.Threading.Tasks.Parallel.For(0, ElevationSteps, e =>
        {
            double el = (ElevationMinDeg + e) * Math.PI / 180.0;
            for (int a = 0; a < AzimuthSteps; a++)
            {
                double az = a * Math.PI / 180.0;
                var d = new Vec3(Math.Sin(az) * Math.Cos(el), Math.Cos(az) * Math.Cos(el), Math.Sin(el));
                float found = float.NaN;
                int run = 0;
                for (double r = RayStartMm; r < RayEndMm; r += RayStepMm)
                {
                    if (head.Sample(new Vec3(centre.X + r * d.X, centre.Y + r * d.Y, centre.Z + r * d.Z)) >= BoneHu)
                    {
                        if (++run >= need) { found = (float)(r - (run - 1) * RayStepMm); break; }
                    }
                    else run = 0;
                }
                table[e * AzimuthSteps + a] = found;
            }
        });
        return table;
    }

    /// <summary>The inner-table radius at azimuth <paramref name="azRad"/> (atan2(x, y)) and elevation (degrees), bilinear; NaN outside or unknown.</summary>
    private static double TableAt(float[] table, double azRad, double elevationDeg)
    {
        double a = azRad * 180.0 / Math.PI;
        if (a < 0) a += 360.0;
        double e = elevationDeg - ElevationMinDeg;
        if (e < 0 || e > ElevationSteps - 1) return double.NaN;
        int a0 = (int)Math.Floor(a) % AzimuthSteps, a1 = (a0 + 1) % AzimuthSteps, e0 = Math.Min((int)Math.Floor(e), ElevationSteps - 2);
        double fa = a - Math.Floor(a), fe = e - e0;
        double v00 = table[e0 * AzimuthSteps + a0], v01 = table[e0 * AzimuthSteps + a1], v10 = table[(e0 + 1) * AzimuthSteps + a0], v11 = table[(e0 + 1) * AzimuthSteps + a1];
        return (1 - fe) * ((1 - fa) * v00 + fa * v01) + fe * ((1 - fa) * v10 + fa * v11);
    }

    /// <summary>
    /// Value noise (iid lattice values, trilinear between them) at every painted voxel; returns its SD over the painted voxels (for
    /// scaling) and the noise in <paramref name="texture"/> (zero elsewhere). Deterministic for <paramref name="seed"/>.
    /// </summary>
    private static double Texture(CtVoxelVolume head, float[] paint, int seed, out float[] texture)
    {
        var tex = new float[paint.Length];
        double s = 0, s2 = 0;
        long n = 0;
        object gate = new();
        System.Threading.Tasks.Parallel.For(0, head.Nz, () => (S: 0.0, S2: 0.0, N: 0L), (k, _, acc) =>
        {
            double zl = k * head.DzMm / TextureLatticeMm;
            for (int j = 0; j < head.Ny; j++)
            {
                double yl = j * head.DyMm / TextureLatticeMm;
                for (int i = 0; i < head.Nx; i++)
                {
                    long idx = ((long)k * head.Ny + j) * head.Nx + i;
                    if (paint[idx] <= 0) continue;
                    double v = ValueNoise(i * head.DxMm / TextureLatticeMm, yl, zl, seed);
                    tex[idx] = (float)v;
                    acc.S += v;
                    acc.S2 += v * v;
                    acc.N++;
                }
            }
            return acc;
        }, acc => { lock (gate) { s += acc.S; s2 += acc.S2; n += acc.N; } });
        texture = tex;
        if (n < 2) return 0.0;
        double mean = s / n;
        for (long idx = 0; idx < tex.Length; idx++) if (paint[idx] > 0) tex[idx] -= (float)mean;
        return Math.Sqrt(Math.Max(0.0, s2 / n - mean * mean));
    }

    private static double ValueNoise(double x, double y, double z, int seed)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y), z0 = (int)Math.Floor(z);
        double fx = x - x0, fy = y - y0, fz = z - z0, sum = 0;
        for (int dz = 0; dz < 2; dz++)
            for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                    sum += (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy) * (dz == 0 ? 1 - fz : fz) * Lattice(x0 + dx, y0 + dy, z0 + dz, seed);
        return sum;
    }

    /// <summary>A standard-normal-ish value per lattice point (sum of three uniform hashes, centred), deterministic.</summary>
    private static double Lattice(int x, int y, int z, int seed)
    {
        uint h = (uint)seed * 0x9E3779B1u ^ (uint)x * 0x85EBCA77u ^ (uint)y * 0xC2B2AE3Du ^ (uint)z * 0x27D4EB2Fu;
        double sum = 0;
        for (int r = 0; r < 3; r++)
        {
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            sum += h / 4294967296.0;
        }
        return (sum - 1.5) * 2.0; // SD 1
    }

    /// <summary>The greatest radial depth of the painted region along rays near the bleed's centre direction, mm.</summary>
    private static double MeasureThickness(CtVoxelVolume head, float[] paint, Vec3 centre, Vec3 dir)
    {
        double best = 0;
        for (int a = -10; a <= 10; a += 2)
            for (int e = -10; e <= 10; e += 2)
            {
                var d = Rotate(dir, a * Math.PI / 180.0, e * Math.PI / 180.0);
                double depth = 0;
                for (double r = RayStartMm; r < RayEndMm; r += RayStepMm)
                {
                    var p = new Vec3(centre.X + r * d.X, centre.Y + r * d.Y, centre.Z + r * d.Z);
                    int i = (int)Math.Round((p.X - head.OriginMm.X) / head.DxMm), j = (int)Math.Round((p.Y - head.OriginMm.Y) / head.DyMm),
                        k = (int)Math.Round((p.Z - head.OriginMm.Z) / head.DzMm);
                    if ((uint)i >= (uint)head.Nx || (uint)j >= (uint)head.Ny || (uint)k >= (uint)head.Nz) break;
                    if (paint[((long)k * head.Ny + j) * head.Nx + i] >= 0.5f) depth += RayStepMm;
                }
                best = Math.Max(best, depth);
            }
        return best;
    }

    private static Vec3 Rotate(Vec3 d, double daz, double del)
    {
        double az = Math.Atan2(d.X, d.Y) + daz, el = Math.Asin(Math.Clamp(d.Z, -1, 1)) + del;
        return new Vec3(Math.Sin(az) * Math.Cos(el), Math.Cos(az) * Math.Cos(el), Math.Sin(el));
    }

    private static double SmoothStep(double a, double b, double x)
    {
        double t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
