using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>The kinds of bleed <see cref="CtLesions"/> paints into a voxel head.</summary>
public enum BleedKind
{
    /// <summary>Acute subdural haematoma: a crescent over the convexity under the inner table, stopped by the falx.</summary>
    AcuteSubdural,

    /// <summary>Epidural haematoma: a lens against the inner table, thickest at its centre, short in extent.</summary>
    Epidural,

    /// <summary>Traumatic subarachnoid haemorrhage: blood in the convexity sulci near the impact (CtLesions.Csf.cs; thickness = the clot layer).</summary>
    Subarachnoid,

    /// <summary>Subarachnoid haemorrhage in the aneurysmal pattern: basal cisterns and Sylvian fissures, the named side fuller (CtLesions.Csf.cs).</summary>
    SubarachnoidBasal,

    /// <summary>Intraventricular haemorrhage: blood layered dependently in the ventricles (thickness = the layer's depth, mm; CtLesions.Csf.cs).</summary>
    Intraventricular,

    /// <summary>Intraparenchymal haemorrhage: a lobulated clot inside the brain with a low-density oedema rim (<see cref="IntracranialBleed.Intraparenchymal"/>).</summary>
    Intraparenchymal,

    /// <summary>Cortical contusion: patchy small haemorrhages in oedematous cortex at a coup or contrecoup site (<see cref="IntracranialBleed.Contusion"/>).</summary>
    Contusion,
}

/// <summary>The patient's side of a lesion (left is +x in the phantom frame: display right, head-first supine).</summary>
public enum BleedSide { Left, Right }

/// <summary>
/// One intracranial bleed for <see cref="CtLesions.Paint"/>: its kind and side, its greatest thickness under the inner table (mm), where
/// on the vault it is centred (azimuth from anterior towards the side, degrees: 0 frontal, 90 lateral, 180 occipital; elevation
/// above the axial plane through the head's centre, degrees), the blood's mean CT number (HU; acute blood) and the SD of its texture
/// at the voxel scale (HU), and the texture's seed.
/// </summary>
public sealed partial record IntracranialBleed(BleedKind Kind, BleedSide Side, double ThicknessMm, double AzimuthDeg = 90.0, double ElevationDeg = 25.0,
    double BloodHu = CtLesions.AcuteBloodHu, double TextureSdHu = CtLesions.BloodTextureSdHu, int Seed = 1)
{
    /// <summary>Half-width of the bleed's extent over the vault (angle from its centre where its thickness reaches zero), degrees.</summary>
    public double ExtentDeg => Kind == BleedKind.AcuteSubdural ? CtLesions.SubduralExtentDeg : CtLesions.EpiduralExtentDeg;
}

/// <summary>
/// What <see cref="CtLesions.Paint"/> did: the painted volume and each bleed's volume (mL) and measured greatest thickness (mm; for a
/// bleed inside the brain, the diameter of a sphere of its painted volume).
/// </summary>
public sealed record PaintedHead(CtVoxelVolume Volume, IReadOnlyList<double> VolumesMl, IReadOnlyList<double> MaxThicknessMm);

/// <summary>
/// Paints bleeds into a voxel head's CT numbers before it is simulated (pathology plan, goal 2), so the projector gives them real partial
/// volume, beam hardening, noise and blur. The inner table is found by rays from the head's centre (the vault is star-shaped from there):
/// a voxel is blood when it lies within the bleed's thickness profile below the inner table along its ray. Subdural: a wide crescent
/// (thickness T·√(1 − (α/A)⁴), A = <see cref="SubduralExtentDeg"/>), stopped at the falx (the midline plane) and above the tentorium;
/// epidural: a biconvex lens whose inner margin is a sphere (<see cref="EpiduralLensMm"/>: smooth and rounded, tapering to the table at
/// its rim; within A = <see cref="EpiduralExtentDeg"/>). Edges are blended over one voxel (partial volume); the blood carries a
/// correlated texture (value noise on a lattice of <see cref="TextureLatticeMm"/>). Appearance from CQ500's unanimous acute subdural and
/// epidural cases (BHX boxes): median 57–73 HU, interquartile range about 10 HU at 5 mm. Before the blood goes in, the brain is pushed
/// away from it (mass effect, <see cref="Displace"/>, D188): midline shift, a squeezed near ventricle, effaced sulci. Bleeds inside the
/// brain (intraparenchymal, contusion) are painted by <c>CtLesions.Parenchymal.cs</c> with their own oedema and push.
/// </summary>
public static partial class CtLesions
{
    /// <summary>Mean CT number of acute clotted blood, HU (CQ500 acute subdurals and epidurals: medians 57–73).</summary>
    public const double AcuteBloodHu = 65.0;

    /// <summary>SD of the blood's slow texture (clot heterogeneity), HU: with the simulated noise it gives CQ500's ~10 HU interquartile range at 5 mm; acute clot is near uniform at the millimetre scale.</summary>
    public const double BloodTextureSdHu = 4.0;

    /// <summary>Lattice spacing of the blood texture, mm.</summary>
    public const double TextureLatticeMm = 4.0;

    /// <summary>Half-widths of the bleeds' extent over the vault, degrees (the epidural's 27°, was 32° before its rounded lens, keeps D188's volume and shift per thickness).</summary>
    public const double SubduralExtentDeg = 70.0, EpiduralExtentDeg = 27.0;

    /// <summary>CT number above which a voxel is the skull's bone, HU.</summary>
    public const short BoneHu = 300;

    /// <summary>Thickest bone run that is not the skull (a calcified falx or pineal), mm: a ray needs more bone than this.</summary>
    public const double MinTableMm = 1.5;

    private const double RayStartMm = 35.0, RayEndMm = 120.0, RayStepMm = 0.25;
    private const int AzimuthSteps = 360, ElevationSteps = 121; // 1° grid, elevation −30° … +90°
    private const double ElevationMinDeg = -30.0;

    /// <summary>
    /// Paints <paramref name="bleeds"/> into a copy of <paramref name="head"/> (same key and version; its content hash changes); with
    /// <paramref name="massEffect"/> (the default) the brain is first pushed away from them (<see cref="Displace"/>). No bleeds: the head
    /// itself comes back.
    /// </summary>
    public static PaintedHead Paint(CtVoxelVolume head, IReadOnlyList<IntracranialBleed> bleeds, bool massEffect = true)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(bleeds);
        var volumes = new List<double>();
        var thick = new List<double>();
        if (bleeds.Count == 0) return new PaintedHead(head, volumes, thick);
        foreach (IntracranialBleed bleed in bleeds)
            if (!(bleed.ThicknessMm > 0)) throw new ArgumentOutOfRangeException(nameof(bleeds), bleed.ThicknessMm, "A bleed needs a positive thickness (mm).");
        Vec3 centre = HeadCentre(head);
        float[] table = InnerTable(head, centre);
        double voxelMl = head.DxMm * head.DyMm * head.DzMm / 1000.0, edge = Math.Max(head.DxMm, Math.Max(head.DyMm, head.DzMm));
        var underTable = bleeds.Where(b => IsUnderTable(b.Kind)).ToList(); // CSF kinds never push; parenchymal ones push radially below
        var hu = massEffect && underTable.Count > 0 ? Displace(head, underTable, centre, table, edge) : (short[])head.Hu.Clone();
        if (massEffect)
            foreach (IntracranialBleed bleed in bleeds)
                if (IsParenchymal(bleed.Kind)) PushFromParenchymal(head, hu, bleed, centre, table);
        foreach (IntracranialBleed bleed in bleeds)
        {
            if (IsCsfKind(bleed.Kind)) { PaintCsf(head, hu, bleed, centre, table, volumes, thick); continue; }
            Vec3 dir = Direction(bleed);
            double lensTable = TableUnder(bleed, table);
            float[] paint;
            if (IsParenchymal(bleed.Kind)) paint = PaintParenchymal(head, hu, bleed, centre, table, edge); // also lays down its oedema
            else
            {
                paint = new float[hu.Length]; // blood fraction per voxel
                System.Threading.Tasks.Parallel.For(0, head.Nz, k =>
                {
                    double z = head.OriginMm.Z + k * head.DzMm - centre.Z;
                    for (int j = 0; j < head.Ny; j++)
                    {
                        double y = head.OriginMm.Y + j * head.DyMm - centre.Y;
                        for (int i = 0; i < head.Nx; i++)
                        {
                            double f = Fraction(bleed, dir, head.OriginMm.X + i * head.DxMm - centre.X, y, z, table, edge, lensTable);
                            if (f <= 0) continue;
                            long idx = ((long)k * head.Ny + j) * head.Nx + i;
                            if (hu[idx] >= BoneHu) continue;
                            paint[idx] = (float)f;
                        }
                    }
                });
            }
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
            thick.Add(IsParenchymal(bleed.Kind) ? EquivalentDiameterMm(ml) : MeasureThickness(head, paint, centre, dir));
        }
        var painted = new CtVoxelVolume(head.Key, head.Version, head.Nx, head.Ny, head.Nz, head.DxMm, head.DyMm, head.DzMm, head.OriginMm, head.SourceKv, hu);
        return new PaintedHead(painted, volumes, thick);
    }

    /// <summary>Unit vector from the head's centre to the centre of <paramref name="bleed"/> on the vault (phantom frame).</summary>
    private static Vec3 Direction(IntracranialBleed bleed)
    {
        double side = bleed.Side == BleedSide.Left ? 1.0 : -1.0;
        double az = bleed.AzimuthDeg * Math.PI / 180.0, el = bleed.ElevationDeg * Math.PI / 180.0;
        return new Vec3(side * Math.Sin(az) * Math.Cos(el), Math.Cos(az) * Math.Cos(el), Math.Sin(el));
    }

    /// <summary>
    /// The blood fraction of <paramref name="bleed"/> at (x, y, z) from the head's centre (mm): within the bleed's thickness profile below
    /// the inner table along the ray from the centre, edges blended over <paramref name="edge"/> mm, on the bleed's side of the falx.
    /// </summary>
    private static double Fraction(IntracranialBleed bleed, Vec3 dir, double x, double y, double z, float[] table, double edge, double lensTable)
    {
        double side = bleed.Side == BleedSide.Left ? 1.0 : -1.0;
        if (side * x < 1.0) return 0; // the falx: the bleed stays on its side of the midline
        double r = Math.Sqrt(x * x + y * y + z * z);
        if (r < RayStartMm) return 0;
        double extent = bleed.ExtentDeg * Math.PI / 180.0;
        double alpha = Math.Acos(Math.Clamp((x * dir.X + y * dir.Y + z * dir.Z) / r, -1.0, 1.0));
        if (alpha >= extent) return 0;
        double elevation = Math.Asin(Math.Clamp(z / r, -1.0, 1.0)) * 180.0 / Math.PI;
        double rIn = TableAt(table, Math.Atan2(x, y), elevation);
        if (double.IsNaN(rIn) || r > rIn + edge) return 0;
        double t = Profile(bleed, alpha / extent, elevation, lensTable);
        if (t <= 0) return 0;
        return Math.Clamp((r - (rIn - t)) / edge + 0.5, 0, 1) * Math.Clamp((rIn - r) / edge + 0.5, 0, 1);
    }

    /// <summary>
    /// The bleed's thickness (mm) at fraction <paramref name="u"/> of its extent from its centre, at <paramref name="elevationDeg"/>, under a
    /// table <paramref name="tableMm"/> from the head's centre at the bleed's centre (the epidural lens). Internal: the MR head paints the same
    /// shape (<c>MrLesions.WithBleed</c>).
    /// </summary>
    internal static double Profile(IntracranialBleed bleed, double u, double elevationDeg, double tableMm)
    {
        if (u >= 1) return 0;
        double t = bleed.Kind == BleedKind.AcuteSubdural ? bleed.ThicknessMm * Math.Sqrt(1 - u * u * u * u)
            : EpiduralLensMm(bleed.ThicknessMm, u * EpiduralExtentDeg * Math.PI / 180.0, tableMm);
        return t * SmoothStep(-12.0, 2.0, elevationDeg); // above the tentorium and skull base
    }

    /// <summary>Inner-table radius (mm) used where the table under a bleed's centre is not found.</summary>
    public const double LensTableRadiusMm = 70.0;

    /// <summary>The inner-table radius (mm) under <paramref name="bleed"/>'s centre (<see cref="LensTableRadiusMm"/> where not found).</summary>
    private static double TableUnder(IntracranialBleed bleed, float[] table)
    {
        Vec3 d = Direction(bleed);
        double r = TableAt(table, Math.Atan2(d.X, d.Y), Math.Asin(Math.Clamp(d.Z, -1, 1)) * 180.0 / Math.PI);
        return double.IsNaN(r) ? LensTableRadiusMm : r;
    }

    /// <summary>
    /// Thickness (mm, along the ray from the head's centre) of an epidural lens of greatest thickness <paramref name="thicknessMm"/> at
    /// angle <paramref name="alphaRad"/> from its centre, under a table <paramref name="tableMm"/> from the head's centre: the outer margin
    /// is the inner table, the inner margin a sphere through the point T deep on the axis whose radius gives a flat lens of half-length
    /// L = R·A the circular profile (L² + T²)/(2T). The inner margin is smooth and rounded (no apex, D197) and meets the table at an acute
    /// angle; a thin lens is shorter than <see cref="EpiduralExtentDeg"/>, a thick one fills it.
    /// </summary>
    public static double EpiduralLensMm(double thicknessMm, double alphaRad, double tableMm = LensTableRadiusMm)
    {
        double r0 = tableMm, t = Math.Min(thicknessMm, 0.8 * r0), half = r0 * EpiduralExtentDeg * Math.PI / 180.0;
        double rc = (half * half + t * t) / (2 * t), d = r0 - t + rc, s = Math.Sin(alphaRad);
        double disc = rc * rc - d * d * s * s;
        if (disc <= 0) return 0;
        return Math.Max(0, r0 - (d * Math.Cos(alphaRad) - Math.Sqrt(disc)));
    }

    /// <summary>
    /// Shape of the push across the head: at depth fraction s from the bleed's table to the far one the brain moves 1 − s^n of the
    /// push (n this): the near hemisphere moves nearly whole, the far one takes up the shift (CQ500: shift ≈ 0.7 × thickness).
    /// </summary>
    public const double ShiftExponent = 3.0;

    /// <summary>
    /// The deep brain's push as a multiple of the smoothed push at the table: calibrated so the septum shifts about 0.7 × the
    /// thickness on the real head, as in CQ500's subdurals with midline shift (the brain under a bleed also swells).
    /// </summary>
    public const double ShiftGain = 1.15;

    /// <summary>Depth over which the brain under a bleed takes up the bleed's thickness, mm (plus the thickness itself).</summary>
    public const double CompressionDepthMm = 10.0;

    /// <summary>Smoothing of the push between rows (the brain moves as a whole), SD in mm.</summary>
    public const double PushSmoothingMm = 8.0;

    /// <summary>CT number that compressed sulcal CSF is pulled towards (cortex), HU.</summary>
    public const double ParenchymaHu = 33.0;

    /// <summary>
    /// Mass effect (D188): the HU of <paramref name="head"/> with its intracranial contents pushed away from <paramref name="bleeds"/>,
    /// row by row along x (left–right) between the inner tables (<paramref name="table"/>, the surface the blood is painted under), so the
    /// falx, septum and ventricles shift to the other side. Each bleed pushes the brain at its inner table by its thickness there times
    /// the table normal's left–right part (a bleed over the vertex pushes little sideways), never past the blood painted along the row;
    /// that push fades into the brain over <see cref="CompressionDepthMm"/> + thickness (the compressed cortex) and, smoothed between rows
    /// (<see cref="PushSmoothingMm"/>), carries across the head as <see cref="ShiftGain"/> × (1 − s^<see cref="ShiftExponent"/>) (s the
    /// depth fraction to the far table: the midline shift), less high over the convexity where the falx is held by the sagittal sinus
    /// and none in the posterior fossa. The compression is shared out with CSF on the pushed half giving way first
    /// (<see cref="CsfCompliance"/>: sulci and the near ventricle are squeezed), and CSF left in compressed cortex within ~2 cm of the
    /// pushed surface is pulled towards <see cref="ParenchymaHu"/> (sulcal effacement). Resampled by inverting the monotone row map
    /// (linear interpolation); bone, the table's partial-volume rim, scalp and air never move. Deterministic; a few hundred ms on the
    /// real head. The row maps are <see cref="DisplacementMaps"/> (the MR head is pushed through the same maps, D204).
    /// </summary>
    internal static short[] Displace(CtVoxelVolume head, IReadOnlyList<IntracranialBleed> bleeds, Vec3 centre, float[] table, double edge)
    {
        var hu = (short[])head.Hu.Clone();
        if (DisplacementMaps(head, bleeds, centre, table, edge) is not { } maps) return hu;
        int ny = head.Ny, nz = head.Nz;
        int[] walls = maps.Walls;
        byte[] sides = maps.Sides;
        float[]?[] smoothShift = maps.Shift, smoothGap = maps.Gap;
        // 3. Resample each row through its smoothed (monotone) map; sulcal effacement where the cortex is compressed.
        System.Threading.Tasks.Parallel.For(0, nz, () => new RowBuffers(head.Nx), (k, _, buf) =>
        {
            double dx = head.DxMm;
            for (int j = 0; j < ny; j++)
            {
                int r = k * ny + j, lo = walls[2 * r], hi = walls[2 * r + 1];
                float[]? d = smoothShift[r], g = smoothGap[r];
                if (lo < 0 || d is null || g is null) continue;
                long row = ((long)k * ny + j) * head.Nx;
                int n = hi - lo + 1;
                Array.Copy(head.Hu, row + lo, buf.Src, 0, n);
                double[] s = buf.Phi;
                for (int t = 0; t < n; t++)
                {
                    s[t] = Math.Clamp(t + d[t], 0, n - 1);
                    if (t > 0 && s[t] < s[t - 1]) s[t] = s[t - 1];
                }
                bool left = (sides[r] & 1) != 0, right = (sides[r] & 2) != 0;
                for (int t = 0; t < n; t++)
                {
                    int p = Math.Min((int)s[t], n - 2);
                    double f = s[t] - p, v = n > 1 ? (1 - f) * buf.Src[p] + f * buf.Src[p + 1] : buf.Src[0];
                    double squeeze = Squeeze(s, n, t, g[t]);
                    // sulcal effacement: CSF left in compressed cortex (within ~2 cm of the pushed surface) is pulled towards cortex
                    if (v > -50 && v < 20) v += Effacement(squeeze, s[t], n, dx, left, right) * (ParenchymaHu - v);
                    v = (1 - g[t]) * v + g[t] * ParenchymaHu;
                    hu[row + lo + t] = (short)Math.Round(v);
                }
            }
            return buf;
        }, _ => { });
        return hu;
    }

    /// <summary>
    /// <see cref="Displace"/>'s row maps for <paramref name="head"/>: per row along x (index k·Ny + j) the moving brain segment
    /// <see cref="RowDisplacement.Walls"/> [2r] … [2r + 1] (−1 where the row does not move), the smoothed backward map
    /// <see cref="RowDisplacement.Shift"/> (source − output position, voxels, from the segment's start) and the gap the brain left under
    /// the bleed <see cref="RowDisplacement.Gap"/> (0–1), null for untouched rows; <see cref="RowDisplacement.Sides"/> 1 pushed from the
    /// left table, 2 from the right. Null when the head's centre is off the grid.
    /// </summary>
    internal static RowDisplacement? DisplacementMaps(CtVoxelVolume head, IReadOnlyList<IntracranialBleed> bleeds, Vec3 centre, float[] table, double edge)
    {
        int nx = head.Nx, ny = head.Ny, nz = head.Nz;
        int ic = (int)Math.Round((centre.X - head.OriginMm.X) / head.DxMm);
        if (ic < 1 || ic >= nx - 1) return null;
        var walls = new int[2 * ny * nz];
        var push = new float[2 * ny * nz]; // [0]: from the +x (left) table, [1]: from the −x (right) table
        Array.Fill(walls, -1);
        Vec3[] dirs = bleeds.Select(Direction).ToArray();
        double[] lensTables = bleeds.Select(b => TableUnder(b, table)).ToArray();
        System.Threading.Tasks.Parallel.For(0, nz, k =>
        {
            double z = head.OriginMm.Z + k * head.DzMm - centre.Z;
            for (int j = 0; j < ny; j++)
            {
                long row = ((long)k * ny + j) * nx;
                if (head.Hu[row + ic] >= BoneHu || head.Hu[row + ic] < -100) continue;
                double y = head.OriginMm.Y + j * head.DyMm - centre.Y;
                int lo = TableWall(head, table, row, ic, -1, y, z, centre), hi = TableWall(head, table, row, ic, +1, y, z, centre);
                if (lo < 0 || hi < 0 || (hi - lo) * head.DxMm < 40.0) continue;
                bool air = false;
                for (int i = lo; i <= hi && !air; i++) air = head.Hu[row + i] < -200;
                if (air) continue;
                int r = k * ny + j;
                for (int s = 0; s < 2; s++)
                {
                    int step = s == 0 ? -1 : +1, wall = s == 0 ? hi : lo; // walking inwards from the wall
                    double x = head.OriginMm.X + wall * head.DxMm - centre.X, rr = Math.Sqrt(x * x + y * y + z * z);
                    if (rr < 1) continue;
                    double elevation = Math.Asin(Math.Clamp(z / rr, -1.0, 1.0)) * 180.0 / Math.PI, sum = 0;
                    for (int b = 0; b < bleeds.Count; b++)
                    {
                        if ((bleeds[b].Side == BleedSide.Left) != (s == 0)) continue;
                        double alpha = Math.Acos(Math.Clamp((x * dirs[b].X + y * dirs[b].Y + z * dirs[b].Z) / rr, -1.0, 1.0));
                        sum += Profile(bleeds[b], alpha / (bleeds[b].ExtentDeg * Math.PI / 180.0), elevation, lensTables[b]);
                    }
                    if (sum <= 0) continue;
                    // the blood actually painted along this row (its chord): the brain is never pushed past the blood's inner surface
                    double chord = 0;
                    bool started = false;
                    for (int i = wall; i >= 0 && i < nx && Math.Abs(i - wall) * head.DxMm < 60.0; i += step)
                    {
                        double xi = head.OriginMm.X + i * head.DxMm - centre.X, f = 0;
                        for (int b = 0; b < bleeds.Count; b++)
                            if ((bleeds[b].Side == BleedSide.Left) == (s == 0)) f = Math.Max(f, Fraction(bleeds[b], dirs[b], xi, y, z, table, edge, lensTables[b]));
                        if (f > 0) started = true;
                        else if (started) break;
                        chord += f * head.DxMm;
                    }
                    push[2 * r + s] = (float)Math.Min(sum * Math.Abs(x) / rr, chord);
                }
                // the moving segment leaves out the table's partial-volume rim (any dense voxel within RimMm of it), which stays with the skull
                int rim = (int)Math.Ceiling(RimMm / head.DxMm), newHi = hi, newLo = lo;
                for (int d = 0; d <= rim; d++)
                {
                    if (head.Hu[row + hi - d] >= RimHu) newHi = hi - d - 1;
                    if (head.Hu[row + lo + d] >= RimHu) newLo = lo + d + 1;
                }
                // the rim left behind is already under the blood: push the brain only the rest of the way
                push[2 * r] = (float)Math.Max(0, push[2 * r] - (hi - newHi) * head.DxMm);
                push[2 * r + 1] = (float)Math.Max(0, push[2 * r + 1] - (newLo - lo) * head.DxMm);
                (lo, hi) = (newLo, newHi);
                walls[2 * r] = lo;
                walls[2 * r + 1] = hi;
            }
        });
        float[] smooth = SmoothRows(push, ny, nz, PushSmoothingMm / head.DyMm, PushSmoothingMm / head.DzMm);
        // 1. Each row's backward map: the source position (voxels from the row's inner wall) of every output voxel, and whether it lies
        //    in the gap the brain left under the bleed.
        var shift = new float[ny * nz][];
        var gap = new float[ny * nz][];
        var sides = new byte[ny * nz]; // 1: pushed from the left table, 2: from the right
        System.Threading.Tasks.Parallel.For(0, nz, () => new RowBuffers(nx), (k, _, buf) =>
        {
            double z = head.OriginMm.Z + k * head.DzMm - centre.Z;
            double hold = (1.0 - 0.7 * SmoothStep(20.0, 60.0, z)) * SmoothStep(-25.0, -5.0, z); // falx held at the vertex; posterior fossa fixed
            double dx = head.DxMm;
            for (int j = 0; j < ny; j++)
            {
                int r = k * ny + j, lo = walls[2 * r], hi = walls[2 * r + 1];
                if (lo < 0) continue;
                double pl = push[2 * r], pr = push[2 * r + 1], sl = smooth[2 * r] * hold, sr = smooth[2 * r + 1] * hold;
                bool left = pl + sl > 0, right = pr + sr > 0;
                sides[r] = (byte)((left ? 1 : 0) | (right ? 2 : 0));
                if (pl + pr + sl + sr < 0.05) continue;
                long row = ((long)k * ny + j) * nx;
                int n = hi - lo + 1;
                Array.Copy(head.Hu, row + lo, buf.Src, 0, n);
                if (left) RowPush(buf, n, dx, pl, sl, fromHigh: true, buf.ULeft);
                if (right) RowPush(buf, n, dx, pr, sr, fromHigh: false, buf.URight);
                double[] phi = buf.Phi;
                for (int m = 0; m < n; m++)
                {
                    phi[m] = m + ((right ? buf.URight[m] : 0) - (left ? buf.ULeft[n - 1 - m] : 0)) / dx;
                    if (m > 0 && phi[m] < phi[m - 1] + 0.05) phi[m] = phi[m - 1] + 0.05;
                }
                var d = new float[n];
                var g = new float[n];
                int p = 0;
                for (int t = 0; t < n; t++)
                {
                    double src;
                    if (t < phi[0] || t > phi[n - 1]) { src = t < phi[0] ? 0 : n - 1; g[t] = 1; } // under the bleed: painted over
                    else
                    {
                        while (phi[p + 1] < t) p++;
                        src = p + (t - phi[p]) / (phi[p + 1] - phi[p]);
                    }
                    d[t] = (float)(src - t);
                }
                shift[r] = d;
                gap[r] = g;
            }
            return buf;
        }, _ => { });
        // 2. The maps smoothed over neighbouring rows and slices (rows are pushed one by one; the brain moves as a whole), each
        //    neighbour weighted where its own brain segment covers the voxel.
        (float[]?[] smoothShift, float[]?[] smoothGap) = SmoothMaps(shift, gap, walls, ny, nz, DisplaceSmoothingMm / head.DyMm, DisplaceSmoothingMm / head.DzMm);
        return new RowDisplacement(walls, smoothShift, smoothGap, sides);
    }

    /// <summary>
    /// SD (mm) of the smoothing of <see cref="Displace"/>'s row maps across neighbouring rows and slices: rows pushed one by one carry
    /// their own sulci and rim, which left row-direction streaks in the pushed brain (D197).
    /// </summary>
    public const double DisplaceSmoothingMm = 2.0;

    /// <summary>
    /// Gaussian smoothing (SDs in rows along y and z) of the per-row maps (<paramref name="shift"/>, <paramref name="gap"/>; indexed from
    /// each row's inner wall, null for an unmoved row) over neighbouring rows, in absolute x: a neighbour counts where its own brain
    /// segment (<paramref name="walls"/>) covers the voxel, an unmoved neighbour with zeros. Rows with no moved row within the kernel
    /// stay null (untouched).
    /// </summary>
    private static (float[]?[] Shift, float[]?[] Gap) SmoothMaps(float[]?[] shift, float[]?[] gap, int[] walls, int ny, int nz, double sdJ, double sdK)
    {
        static double[] Kernel(double sd)
        {
            int h = Math.Max(1, (int)Math.Ceiling(3 * sd));
            var w = new double[2 * h + 1];
            for (int i = -h; i <= h; i++) w[i + h] = Math.Exp(-0.5 * i * i / (sd * sd));
            return w;
        }
        // one separable pass along rows (step 1: j) or slices (step ny: k)
        static (float[]?[], float[]?[]) Pass(float[]?[] a, float[]?[] b, int[] walls, int ny, int nz, double[] kern, bool alongK)
        {
            int h = kern.Length / 2, count = ny * nz;
            var outA = new float[count][];
            var outB = new float[count][];
            System.Threading.Tasks.Parallel.For(0, count, r =>
            {
                int lo = walls[2 * r], hi = walls[2 * r + 1];
                if (lo < 0) return;
                int j = r % ny, k = r / ny, pos = alongK ? k : j, len = alongK ? nz : ny, stride = alongK ? ny : 1;
                bool any = false;
                for (int dd = -h; dd <= h && !any; dd++)
                    if ((uint)(pos + dd) < (uint)len && a[r + dd * stride] is not null) any = true;
                if (!any) return;
                int n = hi - lo + 1;
                var sa = new float[n];
                var sb = new float[n];
                for (int t = 0; t < n; t++)
                {
                    int i = lo + t;
                    double na = 0, nb = 0, den = 0;
                    for (int dd = -h; dd <= h; dd++)
                    {
                        if ((uint)(pos + dd) >= (uint)len) continue;
                        int q = r + dd * stride, qlo = walls[2 * q], qhi = walls[2 * q + 1];
                        if (qlo < 0 || i < qlo || i > qhi) continue;
                        double w = kern[dd + h];
                        den += w;
                        if (a[q] is { } qa) { na += w * qa[i - qlo]; nb += w * b[q]![i - qlo]; }
                    }
                    if (den > 0) { sa[t] = (float)(na / den); sb[t] = (float)(nb / den); }
                }
                outA[r] = sa;
                outB[r] = sb;
            });
            return (outA, outB);
        }
        (float[]?[] sj, float[]?[] gj) = Pass(shift, gap, walls, ny, nz, Kernel(sdJ), alongK: false);
        return Pass(sj, gj, walls, ny, nz, Kernel(sdK), alongK: true);
    }

    /// <summary>Per-thread row buffers for <see cref="Displace"/>.</summary>
    private sealed class RowBuffers(int nx)
    {
        public readonly double[] Phi = new double[nx], ULeft = new double[nx], URight = new double[nx], Strain = new double[nx], Weight = new double[nx];
        public readonly bool[] Capped = new bool[nx];
        public readonly short[] Src = new short[nx];
    }

    /// <summary>How much more CSF gives way than brain under a push (the near hemisphere's sulci and ventricle empty first).</summary>
    public const double CsfCompliance = 3.0;

    /// <summary>The most a voxel can be compressed (it keeps this fraction's complement of its width).</summary>
    private const double MaxStrain = 0.85;

    /// <summary>
    /// The push (mm, towards the far table) along one row at each depth (voxels from the pushed wall, into <paramref name="u"/>): the
    /// <see cref="Push"/> profile's total compression, redistributed so CSF on the pushed half takes <see cref="CsfCompliance"/> times
    /// its share (sulci and the near ventricle are squeezed before brain), each voxel at most <see cref="MaxStrain"/>.
    /// </summary>
    private static void RowPush(RowBuffers buf, int n, double dx, double atTable, double smoothed, bool fromHigh, double[] u)
    {
        double width = (n - 1) * dx, positive = 0, weighted = 0;
        double[] strain = buf.Strain, weight = buf.Weight;
        for (int m = 0; m < n - 1; m++)
        {
            double e = (Push(atTable, smoothed, m * dx, width) - Push(atTable, smoothed, (m + 1) * dx, width)) / dx;
            strain[m] = e;
            if (e <= 0) { weight[m] = 0; continue; }
            double hu = 0.5 * (buf.Src[fromHigh ? n - 1 - m : m] + buf.Src[fromHigh ? n - 2 - m : m + 1]);
            double csf = m < n / 2 && hu > -50 ? Math.Clamp((25.0 - hu) / 20.0, 0, 1) : 0;
            weight[m] = e * (1 + (CsfCompliance - 1) * csf);
            positive += e;
            weighted += weight[m];
            buf.Capped[m] = false;
        }
        if (weighted > 0)
        {
            double scale = positive / weighted;
            for (int m = 0; m < n - 1; m++) if (weight[m] > 0) strain[m] = weight[m] * scale;
            for (int it = 0; it < 4; it++)
            {
                double excess = 0, free = 0;
                for (int m = 0; m < n - 1; m++)
                {
                    if (weight[m] <= 0 || buf.Capped[m]) continue;
                    if (strain[m] > MaxStrain) { excess += strain[m] - MaxStrain; strain[m] = MaxStrain; buf.Capped[m] = true; }
                    else free += weight[m];
                }
                if (excess <= 0 || free <= 0) break;
                for (int m = 0; m < n - 1; m++) if (weight[m] > 0 && !buf.Capped[m]) strain[m] += excess * weight[m] / free;
            }
        }
        u[0] = Push(atTable, smoothed, 0, width);
        for (int m = 0; m < n - 1; m++) u[m + 1] = u[m] - strain[m] * dx;
    }

    /// <summary>The push (mm) at <paramref name="depthMm"/> into the brain from a table pushed by <paramref name="atTable"/> (row's own) with smoothed push <paramref name="smoothed"/>.</summary>
    private static double Push(double atTable, double smoothed, double depthMm, double widthMm)
    {
        if (atTable <= 0 && smoothed <= 0) return 0;
        double near = CompressionDepthMm + CompressionPerMm * atTable;
        double e = Math.Exp(-depthMm / near);
        double ramp = 1 - Math.Exp(-depthMm / Math.Max(near, ShiftRampFraction * widthMm));
        return atTable * e + ShiftGain * smoothed * (1 - Math.Pow(Math.Clamp(depthMm / widthMm, 0, 1), ShiftExponent)) * ramp;
    }

    /// <summary>
    /// Depth over which the deep push builds up, as a fraction of the row's width (at least the compression depth): built up over the
    /// compression depth alone, a deep push above the table's stretched the brain under the bleed along the row (streaks, D197).
    /// </summary>
    public const double ShiftRampFraction = 0.3;

    /// <summary>
    /// Millimetres of compression depth per millimetre of push at the table: the brain under a thick bleed gives way over a deeper
    /// layer (D188 used 1; the cortex of a 25 mm epidural was squeezed to a third and its texture combed into streaks).
    /// </summary>
    public const double CompressionPerMm = 2.0;

    /// <summary>
    /// The last voxel inside the inner table (the radius <see cref="InnerTable"/> found, the same surface the blood is painted under)
    /// walking along the row from <paramref name="start"/> in <paramref name="step"/>; −1 where the table is unknown or not reached.
    /// </summary>
    private static int TableWall(CtVoxelVolume head, float[] table, long row, int start, int step, double y, double z, Vec3 centre)
    {
        for (int i = start; i >= 0 && i < head.Nx; i += step)
        {
            double x = head.OriginMm.X + i * head.DxMm - centre.X, r = Math.Sqrt(x * x + y * y + z * z);
            if (head.Hu[row + i] < -200) return -1; // air inside: not a closed skull along this row
            if (r < RayStartMm) continue;
            double rIn = TableAt(table, Math.Atan2(x, y), Math.Asin(Math.Clamp(z / r, -1.0, 1.0)) * 180.0 / Math.PI);
            if (double.IsNaN(rIn)) return -1;
            if (r >= rIn || (head.Hu[row + i] >= BoneHu && Math.Abs(x) > 3.0)) return i == start ? -1 : i - step; // bone never moves
        }
        return -1;
    }

    /// <summary>CT number above which a voxel next to the inner table is its partial-volume rim (stays put), HU.</summary>
    private const short RimHu = 90;

    /// <summary>Depth below the inner table searched for its partial-volume rim, mm.</summary>
    private const double RimMm = 3.0;

    /// <summary>Separable Gaussian smoothing of the two interleaved push maps over rows (j, k), SDs in rows.</summary>
    private static float[] SmoothRows(float[] push, int ny, int nz, double sdJ, double sdK)
    {
        static double[] Kernel(double sd)
        {
            int h = Math.Max(1, (int)Math.Ceiling(3 * sd));
            var w = new double[2 * h + 1];
            for (int i = -h; i <= h; i++) w[i + h] = Math.Exp(-0.5 * i * i / (sd * sd));
            return w;
        }
        double[] kj = Kernel(sdJ), kk = Kernel(sdK);
        int hj = kj.Length / 2, hk = kk.Length / 2;
        var a = new float[push.Length];
        var b = new float[push.Length];
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int s = 0; s < 2; s++)
                {
                    double sum = 0, wsum = 0;
                    for (int d = -hj; d <= hj; d++)
                        if ((uint)(j + d) < (uint)ny) { sum += kj[d + hj] * push[2 * (k * ny + j + d) + s]; wsum += kj[d + hj]; }
                    a[2 * (k * ny + j) + s] = (float)(sum / wsum);
                }
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int s = 0; s < 2; s++)
                {
                    double sum = 0, wsum = 0;
                    for (int d = -hk; d <= hk; d++)
                        if ((uint)(k + d) < (uint)nz) { sum += kk[d + hk] * a[2 * ((k + d) * ny + j) + s]; wsum += kk[d + hk]; }
                    b[2 * (k * ny + j) + s] = (float)(sum / wsum);
                }
        return b;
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

    /// <summary>Value noise at (x, y, z) in lattice units (iid lattice values of SD 1, trilinear between them: SD about 0.54); deterministic. Internal: <see cref="BodyLesions"/> textures with it too.</summary>
    internal static double ValueNoise(double x, double y, double z, int seed)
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
